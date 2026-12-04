using System.Text.Json;
using System.Text.RegularExpressions;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Checks;

/// <summary>CI-2: the latest completed push run of each workflow on the default branch is green.</summary>
public sealed class DefaultBranchRunsCheck(AuditContext context) : ICheck
{
    public string Id => "CI-2";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var branch = context.GitHub.Get("").GetProperty("default_branch").GetString()!;
        var green = definition.List("greenConclusions");
        var passed = new List<Evidence>();
        var failed = new List<Evidence>();

        var workflows = context.GitHub.Get("actions/workflows?per_page=100").GetProperty("workflows");
        foreach (var workflow in workflows.EnumerateArray())
        {
            var path = workflow.GetProperty("path").GetString()!;
            // Workflows that were deleted keep their old runs.
            if (!repository.Contains(path) || workflow.GetProperty("state").GetString() != "active")
            {
                continue;
            }

            var id = workflow.GetProperty("id").GetInt64();
            var runs = context.GitHub
                .Get($"actions/workflows/{id}/runs?branch={Uri.EscapeDataString(branch)}&event=push&status=completed&per_page=1")
                .GetProperty("workflow_runs");
            if (runs.GetArrayLength() == 0)
            {
                continue;
            }

            var run = runs[0];
            var conclusion = run.GetProperty("conclusion").GetString() ?? "unknown";
            var commit = AuthorAddressCheck.Short(run.GetProperty("head_sha").GetString()!);
            var evidence = new Evidence(path, $"run {run.GetProperty("id").GetInt64()} on {branch} at {commit}: {conclusion}");
            (green.Contains(conclusion) ? passed : failed).Add(evidence);
        }

        if (failed.Count > 0)
        {
            return CheckOutcome.Fail(failed);
        }

        return passed.Count > 0
            ? CheckOutcome.Pass(passed)
            : CheckOutcome.NotVerified($"No workflow has a completed push run on {branch}.");
    }
}

/// <summary>DOC-5: license, description and topics.</summary>
public sealed class RepositoryMetadataCheck(AuditContext context) : ICheck
{
    public string Id => "DOC-5";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var metadata = context.GitHub.Get("");
        var license = metadata.GetProperty("license").ValueKind == JsonValueKind.Object
            || repository.Matching(definition.List("licenseFiles")).Any();
        var description = metadata.GetProperty("description").ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(metadata.GetProperty("description").GetString());
        var topics = metadata.GetProperty("topics").GetArrayLength();

        var location = $"github.com/{context.GitHub.Repository}";
        var missing = new List<Evidence>();
        if (!license)
        {
            missing.Add(new Evidence(location, "no license"));
        }

        if (!description)
        {
            missing.Add(new Evidence(location, "no description"));
        }

        if (topics == 0)
        {
            missing.Add(new Evidence(location, "no topics"));
        }

        return missing.Count > 0
            ? CheckOutcome.Fail(missing)
            : CheckOutcome.Pass(new Evidence(location, $"license, description and {topics} topics"));
    }
}

/// <summary>GIT-2: a semantic version tag with release notes or an annotated tag message.</summary>
public sealed partial class VersionedReleaseCheck(AuditContext context) : ICheck
{
    public string Id => "GIT-2";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        context.RequireFullHistory();
        var tags = context.Git.Tags(context.Mirror).Where(t => VersionPattern().IsMatch(t.Name)).ToList();
        var annotated = tags.FirstOrDefault(t => t.Annotated && t.Message.Length > 0);
        if (annotated is not null)
        {
            return CheckOutcome.Pass(new Evidence($"tag {annotated.Name}", "annotated tag with a message"));
        }

        if (tags.Count == 0)
        {
            return CheckOutcome.Fail(new Evidence("tags", "no tag follows semantic versioning"));
        }

        foreach (var release in context.GitHub.Get("releases?per_page=100").EnumerateArray())
        {
            var name = release.GetProperty("tag_name").GetString();
            var notes = release.GetProperty("body").ValueKind == JsonValueKind.String ? release.GetProperty("body").GetString() : null;
            if (!release.GetProperty("draft").GetBoolean() && tags.Any(t => t.Name == name) && !string.IsNullOrWhiteSpace(notes))
            {
                return CheckOutcome.Pass(new Evidence($"release {name}", "release with notes"));
            }
        }

        return CheckOutcome.Fail(new Evidence("tags", $"{tags.Count} version tags, none with release notes or a message"));
    }

    [GeneratedRegex(@"^v?\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?(\+[0-9A-Za-z.-]+)?$")]
    private static partial Regex VersionPattern();
}
