using System.Diagnostics;
using System.Runtime.InteropServices;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Scoring;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli;

public sealed class AuditRunner(ChecklistDefinition checklist, IReadOnlyList<ICheck> checks, IProcessRunner processes)
{
    private const string DefaultOutput = "repo-auditor-output";

    public AuditResults Run(AuditOptions options)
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
        if (options.ConfigurationFile is not null)
        {
            // Validated now so that a mistake stops the run. The secret scan will use it.
            AuditorConfiguration.Load(options.ConfigurationFile);
        }

        var workspace = Directory.CreateTempSubdirectory("repo-auditor-").FullName;
        try
        {
            var clone = Path.Combine(workspace, "clone");
            var git = new GitClient(processes);
            git.Clone(local ?? options.Repository, options.Branch, clone);
            var snapshot = new RepositorySnapshot(clone, git.TrackedFiles(clone));

            var errors = new List<string>();
            var reports = checklist.Checks.Select(d => Evaluate(d, snapshot, options.Type, errors)).ToList();
            var score = Scorer.Score(checklist, reports.ToDictionary(r => r.Id, r => r.Result));

            return new AuditResults(
                AuditResults.CurrentSchemaVersion,
                checklist.Version,
                WithoutCredentials(options.Repository),
                git.Branch(clone),
                git.HeadCommit(clone),
                options.Type,
                "no-llm",
                options.AllowCodeExecution,
                Partial: true,
                score.Incomplete,
                score,
                reports,
                ToolVersions.Read(processes),
                RuntimeInformation.OSDescription,
                started,
                Math.Round(clock.Elapsed.TotalSeconds, 1),
                errors,
                TokenUsage.None);
        }
        finally
        {
            Delete(workspace);
        }
    }

    /// <summary>Writes results.json and returns its path.</summary>
    public static string Write(AuditOptions options, AuditResults results)
    {
        var local = LocalPath(options.Repository);
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(local ?? options.Repository.TrimEnd('/')));
        name = name.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        var folder = Path.GetFullPath(options.Output ?? Path.Combine(DefaultOutput, $"{name}-{results.Commit[..7]}"));
        RequireOutside(local, folder, "The output folder");

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "results.json");
        File.WriteAllText(path, results.ToJson());
        return path;
    }

    private CheckReport Evaluate(CheckDefinition definition, RepositorySnapshot snapshot, string type, List<string> errors)
    {
        var outcome = Outcome(definition, snapshot, type, errors);
        return new CheckReport(definition.Id, definition.Kind, definition.Priority, outcome.Result, outcome.Reason, outcome.Evidence);
    }

    private CheckOutcome Outcome(CheckDefinition definition, RepositorySnapshot snapshot, string type, List<string> errors)
    {
        if (checklist.RepositoryTypes.Single(t => t.Id == type).NotApplicable.Contains(definition.Id))
        {
            return CheckOutcome.NotApplicable();
        }

        if (definition.Kind == CheckDefinition.Model)
        {
            return CheckOutcome.NotVerified("Needs a model.");
        }

        var check = checks.SingleOrDefault(c => c.Id == definition.Id);
        if (check is null)
        {
            return CheckOutcome.NotVerified("Not implemented yet.");
        }

        try
        {
            var outcome = check.Run(snapshot, definition, type);

            // Without a model, a mixed check can only fail or stay unverified (ADR 0001).
            return definition.Kind == CheckDefinition.Mixed && outcome.Result == CheckResult.Pass
                ? CheckOutcome.NotVerified("The script part found no failure. The rest needs a model.", outcome.Evidence)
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

    private static void Delete(string folder)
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
            Console.Error.WriteLine($"Warning: the temporary folder could not be deleted: {folder} ({exception.Message})");
        }
    }
}
