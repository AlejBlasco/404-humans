using System.Text.RegularExpressions;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Reporting;

namespace RepoAuditor.Cli.Checks;

/// <summary>SEC-2: authors and committers of every ref use allowed addresses.</summary>
public sealed class AuthorAddressCheck(AuditContext context) : ICheck
{
    public string Id => "SEC-2";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        context.RequireFullHistory();
        var configured = context.Configuration.AllowedEmails.Where(e => !string.IsNullOrWhiteSpace(e)).ToList();
        if (configured.Count == 0)
        {
            // Without the list, the owner's own address cannot be told apart from one that leaked.
            return CheckOutcome.NotVerified(
                "No allowed addresses are configured. List them under allowedEmails in a configuration file outside the audited repository, and pass it with --config.");
        }

        var allowed = definition.List("allowedAddresses").Concat(configured).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var suffixes = definition.List("allowedSuffixes");
        var bots = definition.List("botMarkers");

        bool Allowed(string email) =>
            allowed.Contains(email)
            || suffixes.Any(s => email.EndsWith(s, StringComparison.OrdinalIgnoreCase))
            || bots.Any(b => email.Contains(b, StringComparison.OrdinalIgnoreCase));

        var commits = context.Git.Addresses(context.Mirror);
        var found = commits
            .SelectMany(c => new[] { (c.Commit, Email: c.Author), (c.Commit, Email: c.Committer) })
            .Where(c => !Allowed(c.Email))
            .GroupBy(c => c.Email, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Email: g.Key, Commits: g.Select(c => c.Commit).Distinct().ToList()))
            .OrderByDescending(g => g.Commits.Count)
            .Select(g => new Evidence(
                $"commit {Short(g.Commits[0])}",
                $"address {Redactor.MaskEmail(g.Email)} is not allowed, in {g.Commits.Count} commits"))
            .ToList();

        return found.Count > 0
            ? CheckOutcome.Fail(found)
            : CheckOutcome.Pass(new Evidence("all refs", $"authors and committers of {commits.Count} commits are allowed"));
    }

    internal static string Short(string commit) => commit.Length > 7 ? commit[..7] : commit;
}

/// <summary>GIT-1: the recent non-merge commits follow Conventional Commits.</summary>
public sealed partial class ConventionalCommitsCheck(AuditContext context) : ICheck
{
    public string Id => "GIT-1";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        context.RequireFullHistory();
        var commits = context.Git.RecentCommits(context.Clone, definition.Thresholds["commitWindow"]);
        var wrong = commits
            .Where(c => !SubjectPattern().IsMatch(c.Subject))
            .Select(c => new Evidence($"commit {AuthorAddressCheck.Short(c.Commit)}", "the subject does not follow Conventional Commits"))
            .ToList();

        if (commits.Count == 0)
        {
            return CheckOutcome.NotVerified("There are no commits to check.");
        }

        return wrong.Count > 0
            ? CheckOutcome.Fail(wrong)
            : CheckOutcome.Pass(new Evidence("branch history", $"the last {commits.Count} non-merge commits comply"));
    }

    [GeneratedRegex(@"^[a-z]+(\([^()]+\))?!?: \S")]
    private static partial Regex SubjectPattern();
}

/// <summary>GIT-3: recent commits go through pull requests or reference issues.</summary>
public sealed partial class LinkedChangesCheck(AuditContext context) : ICheck
{
    public string Id => "GIT-3";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        context.RequireFullHistory();
        var commits = context.Git.RecentCommits(context.Clone, definition.Thresholds["commitWindow"]);
        if (commits.Count == 0)
        {
            return CheckOutcome.NotVerified("There are no commits to check.");
        }

        var unlinked = commits
            .Where(c => !ReferencePattern().IsMatch($"{c.Subject}\n{c.Body}"))
            .Where(c => context.GitHub.Get($"commits/{c.Commit}/pulls").GetArrayLength() == 0)
            .Select(c => new Evidence($"commit {AuthorAddressCheck.Short(c.Commit)}", "no pull request and no issue reference"))
            .ToList();

        return unlinked.Count > 0
            ? CheckOutcome.Fail(unlinked)
            : CheckOutcome.Pass(new Evidence("branch history", $"the last {commits.Count} non-merge commits are linked"));
    }

    [GeneratedRegex(@"(?<![\w&])#\d+\b|/(?:issues|pull)/\d+")]
    private static partial Regex ReferencePattern();
}
