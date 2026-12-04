using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli;

public static class Application
{
    public const int Completed = 0;
    public const int UsageError = 2;
    public const int Incomplete = 3;

    public static int Run(IReadOnlyList<string> arguments, IProcessRunner processes, TextWriter output, TextWriter error)
    {
        if (arguments.Contains("--help") || arguments.Contains("-h"))
        {
            output.WriteLine(AuditOptions.Usage);
            return Completed;
        }

        try
        {
            var checklist = ChecklistLoader.LoadEmbedded();
            var options = AuditOptions.Parse(arguments, checklist.RepositoryTypes.Select(t => t.Id));
            var runner = new AuditRunner(checklist, CheckRegistry.ScriptChecks, processes);
            var audit = runner.Run(options);
            var folder = runner.Write(options, audit);

            var results = audit.Results;
            var incomplete = results.Incomplete ? ", INCOMPLETE: secret scan not verified" : "";
            output.WriteLine($"Score: {results.Score.Total}/100 (partial: no model){incomplete}");
            output.WriteLine($"P0 failures: {results.Checks.Count(c => c is { Priority: "P0", Result: CheckResult.Fail })}");
            output.WriteLine($"Report: {Path.Combine(folder, "report.md")}");
            output.WriteLine($"Results: {Path.Combine(folder, "results.json")}");
            output.WriteLine($"Issue drafts: {Path.Combine(folder, "issues")} ({audit.Issues.Count - 1} issues, nothing created on GitHub)");
            return results.Incomplete ? Incomplete : Completed;
        }
        catch (Exception exception) when (exception is UsageException or CloneException or ChecklistException or ToolUnavailableException
            or IOException or UnauthorizedAccessException)
        {
            // Messages from tools can repeat a URL that holds a password.
            error.WriteLine($"Error: {Redactor.Clean(exception.Message)}");
            if (exception is UsageException)
            {
                error.WriteLine("Run 'repo-auditor --help' for usage.");
            }

            return UsageError;
        }
    }
}
