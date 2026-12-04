using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Scoring;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli;

public sealed record Audit(AuditResults Results, IReadOnlyList<Draft> Issues);

public sealed partial class AuditRunner(
    ChecklistDefinition checklist,
    Func<AuditContext, IReadOnlyList<ICheck>> checks,
    IProcessRunner processes,
    ProgressReporter? reporter = null)
{
    private const string DefaultOutput = "repo-auditor-output";

    private readonly ProgressReporter _progress = reporter ?? ProgressReporter.Silent();

    public Audit Run(AuditOptions options)
    {
        var started = DateTimeOffset.UtcNow;
        var clock = Stopwatch.StartNew();

        if (options.Repository.StartsWith('-'))
        {
            throw new UsageException("The repository cannot start with '-'.");
        }

        var local = LocalPath(options.Repository);
        RequireOutside(local, options.Output ?? DefaultOutput, "The output folder");
        RequireOutside(local, options.ConfigurationFile, "The configuration file");
        var configuration = options.ConfigurationFile is null ? new AuditorConfiguration() : AuditorConfiguration.Load(options.ConfigurationFile);

        var workspace = Directory.CreateTempSubdirectory("repo-auditor-").FullName;
        try
        {
            // Cloning, the checks that a script runs and the report. The others take no time.
            _progress.Plan(checklist.Checks.Count(d => IsScripted(d, options.Type)) + 2);
            _progress.Step("cloning the repository");
            var git = new GitClient(processes);
            var mirror = Path.Combine(workspace, "mirror.git");
            git.Mirror(local ?? options.Repository, mirror);
            var clone = Path.Combine(workspace, "clone");
            git.Clone(mirror, options.Branch, clone);
            var snapshot = new RepositorySnapshot(clone, git.TrackedFiles(clone));
            var identity = GitHubRepository.FromUrl(local is null ? options.Repository : git.OriginUrl(local));

            Func<IReadOnlyList<string>, BuildSession>? build = options.AllowCodeExecution
                ? signals => NewBuild(git, mirror, options.Branch, Path.Combine(workspace, "audited-code"), snapshot, signals)
                : null;
            var context = new AuditContext(
                checklist.Execution, configuration, snapshot, clone, mirror, workspace, git, new GitHubClient(processes, identity), processes, build);
            if (identity is not null)
            {
                context.Observations.Add($"GitHub data refers to {identity}.");
            }

            var errors = new List<string>();
            var available = checks(context);
            var reports = checklist.Checks.Select(d => Evaluate(d, available, snapshot, options.Type, errors)).ToList();
            var score = Scorer.Score(checklist, reports.ToDictionary(r => r.Id, r => r.Result));
            _progress.Step("preparing the report");

            var results = new AuditResults(
                AuditResults.CurrentSchemaVersion,
                checklist.Version,
                Redactor.Clean(WithoutCredentials(options.Repository)),
                identity?.ToString(),
                git.Branch(clone),
                git.HeadCommit(clone),
                options.Type,
                "no-llm",
                options.AllowCodeExecution,
                Partial: true,
                score.Incomplete,
                score,
                reports,
                context.Observations.Select(Redactor.Clean).ToList(),
                context.AppliedExclusions.Select(e => e with { Reason = Redactor.Clean(e.Reason) }).ToList(),
                ToolVersions.Read(processes),
                RuntimeInformation.OSDescription,
                started,
                Math.Round(clock.Elapsed.TotalSeconds, 1),
                errors.Select(Redactor.Clean).ToList(),
                TokenUsage.None);

            var issues = IssueProposal.Create(checklist, results, evidence => Changes(git, clone, snapshot, evidence));
            return new Audit(results, issues);
        }
        finally
        {
            Delete(workspace, _progress);
        }
    }

    /// <summary>Writes results.json, report.md and the issue drafts, and returns the folder.</summary>
    public string Write(AuditOptions options, Audit audit)
    {
        var local = LocalPath(options.Repository);
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(local ?? options.Repository.TrimEnd('/')));
        name = name.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        var commit = audit.Results.Commit[..Math.Min(7, audit.Results.Commit.Length)];
        var folder = Path.GetFullPath(options.Output ?? Path.Combine(DefaultOutput, $"{name}-{commit}"));
        RequireOutside(local, folder, "The output folder");

        var issues = Directory.CreateDirectory(Path.Combine(folder, "issues")).FullName;
        // Drafts of an earlier run into the same folder would look like part of this one.
        foreach (var old in Directory.GetFiles(issues, "*.md").Where(f => DraftPattern().IsMatch(Path.GetFileName(f))))
        {
            File.Delete(old);
        }

        File.WriteAllText(Path.Combine(folder, "results.json"), audit.Results.ToJson());
        File.WriteAllText(Path.Combine(folder, "report.md"), ReportWriter.Write(checklist, audit.Results));
        foreach (var draft in audit.Issues)
        {
            File.WriteAllText(Path.Combine(issues, draft.File), draft.Content);
        }

        return folder;
    }

    private BuildSession NewBuild(
        GitClient git, string mirror, string? branch, string folder, RepositorySnapshot snapshot, IReadOnlyList<string> signals)
    {
        _progress.Detail("cloning a copy to build");
        git.Clone(mirror, branch, folder);

        // Solutions at the root, else any solution, else every project.
        var solutions = snapshot.Matching(checklist.Execution.SolutionFiles).ToList();
        var targets = solutions.Where(s => !s.Contains('/')).ToList();
        if (targets.Count == 0)
        {
            targets = solutions.Count > 0 ? solutions : snapshot.Matching(checklist.Execution.ProjectFiles).ToList();
        }

        var testRuns = checklist.Checks.SelectMany(c => c.Thresholds).Where(t => t.Key == "runs").Select(t => t.Value).DefaultIfEmpty(1).Max();
        return new BuildSession(processes, folder, targets, signals, _progress.Detail, testRuns);
    }

    private int? Changes(GitClient git, string clone, RepositorySnapshot snapshot, IReadOnlyList<Evidence> evidence)
    {
        var files = evidence.Select(e => LinePattern().Replace(e.Location, "")).Where(snapshot.Contains).Distinct().Take(50).ToList();
        return files.Count == 0 ? null : git.CommitsTouching(clone, files, checklist.Issues.FrequencyWindowDays);
    }

    private CheckReport Evaluate(
        CheckDefinition definition, IReadOnlyList<ICheck> available, RepositorySnapshot snapshot, string type, List<string> errors)
    {
        var outcome = Outcome(definition, available, snapshot, type, errors);
        return new CheckReport(
            definition.Id,
            definition.Kind,
            definition.Priority,
            outcome.Result,
            outcome.Reason is null ? null : Redactor.Clean(outcome.Reason),
            outcome.Evidence.Select(e => e with { Detail = Redactor.Clean(e.Detail) }).ToList());
    }

    private CheckOutcome Outcome(
        CheckDefinition definition, IReadOnlyList<ICheck> available, RepositorySnapshot snapshot, string type, List<string> errors)
    {
        if (!Applies(definition, type))
        {
            return CheckOutcome.NotApplicable();
        }

        if (definition.Kind == CheckDefinition.Model)
        {
            return CheckOutcome.NotVerified("Needs a model.");
        }

        var check = available.SingleOrDefault(c => c.Id == definition.Id);
        if (check is null)
        {
            return CheckOutcome.NotVerified("Not implemented yet.");
        }

        _progress.Step($"check {definition.Id}");
        try
        {
            var outcome = check.Run(snapshot, definition, type);

            // Without a model, a mixed check can only fail or stay unverified (ADR 0001).
            return definition.Kind == CheckDefinition.Mixed && outcome.Result == CheckResult.Pass
                ? CheckOutcome.NotVerified("The script part found no failure. The rest needs a model.", [.. outcome.Evidence])
                : outcome;
        }
        catch (ToolUnavailableException exception)
        {
            return CheckOutcome.NotVerified(exception.Message);
        }
        catch (Exception exception)
        {
            // One broken check must not hide the others, and must not fail silently.
            errors.Add($"{definition.Id}: {exception.GetType().Name}: {exception.Message}");
            return CheckOutcome.NotVerified("The check failed to run. See errors.");
        }
    }

    private bool Applies(CheckDefinition definition, string type) =>
        !checklist.RepositoryTypes.Single(t => t.Id == type).NotApplicable.Contains(definition.Id);

    private bool IsScripted(CheckDefinition definition, string type) =>
        Applies(definition, type) && definition.Kind != CheckDefinition.Model;

    private static string? LocalPath(string repository) => Directory.Exists(repository) ? Path.GetFullPath(repository) : null;

    private static void RequireOutside(string? repository, string? path, string what)
    {
        if (repository is null || path is null)
        {
            return;
        }

        var relative = Path.GetRelativePath(repository, Path.GetFullPath(path));
        var outside = Path.IsPathRooted(relative)
            || relative == ".."
            || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        if (!outside)
        {
            throw new UsageException($"{what} must be outside the audited repository.");
        }
    }

    private static string WithoutCredentials(string repository) =>
        Uri.TryCreate(repository, UriKind.Absolute, out var uri) && uri.UserInfo.Length > 0
            ? new UriBuilder(uri) { UserName = "", Password = "" }.Uri.ToString()
            : repository;

    private static void Delete(string folder, ProgressReporter progress)
    {
        try
        {
            // Git marks its object files read-only, which stops a plain delete on Windows.
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(folder, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            progress.End();
            Console.Error.WriteLine($"Warning: the temporary folder could not be deleted: {folder} ({exception.Message})");
        }
    }

    [GeneratedRegex(@":\d+$")]
    private static partial Regex LinePattern();

    [GeneratedRegex(@"^(?:milestone|\d\d-[A-Z]+-\d+)\.md$")]
    private static partial Regex DraftPattern();
}
