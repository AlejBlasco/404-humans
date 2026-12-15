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

    /// <param name="interactive">Whether a person is watching the terminal. Only then is progress written to the error stream.</param>
    public static int Run(
        IReadOnlyList<string> arguments, IProcessRunner processes, TextWriter output, TextWriter error, bool interactive = false)
    {
        if (arguments.Count > 0 && arguments[0] == "compare")
        {
            if (arguments.Contains("--help") || arguments.Contains("-h"))
            {
                output.WriteLine(CompareCommand.Usage);
                return Completed;
            }

            return CompareCommand.Run(arguments, output, error);
        }

        if (arguments.Count > 0 && arguments[0] == "usage")
        {
            if (arguments.Contains("--help") || arguments.Contains("-h"))
            {
                output.WriteLine(UsageCommand.Usage);
                return Completed;
            }

            return UsageCommand.Run(arguments, output, error);
        }

        if (arguments.Contains("--help") || arguments.Contains("-h"))
        {
            output.WriteLine(AuditOptions.Usage);
            return Completed;
        }

        try
        {
            var checklist = ChecklistLoader.LoadEmbedded();
            var options = AuditOptions.Parse(arguments, checklist.RepositoryTypes.Select(t => t.Id));
            Audit audit;
            string folder;
            // Disposed before anything else is written, so that no message shares a line with the progress.
            using (var progress = new ProgressReporter(interactive && !options.Quiet ? error : null))
            {
                var runner = new AuditRunner(checklist, CheckRegistry.ScriptChecks, processes, progress);
                audit = runner.Run(options);
                folder = runner.Write(options, audit);
            }

            var results = audit.Results;
            var incomplete = results.Incomplete ? ", INCOMPLETE: secret scan not verified" : "";
            var state = results.Mode switch
            {
                "model" when !results.Partial => $"model: {results.Model}",
                "model" => $"partial: some model checks not verified; model: {results.Model}",
                "bundle" => $"partial: waiting for the answers of a model; maximum without it: {results.ReachableScore(checklist)}/100",
                _ => $"partial: no model; maximum in this mode: {results.ReachableScore(checklist)}/100",
            };
            output.WriteLine($"Score: {results.Score.Total}/100 ({state}){incomplete}");
            output.WriteLine($"P0 failures: {results.Checks.Count(c => c is { Priority: "P0", Result: CheckResult.Fail })}");
            output.WriteLine($"Report: {Path.Combine(folder, "report.md")}");
            output.WriteLine($"Results: {Path.Combine(folder, "results.json")}");
            output.WriteLine($"Telemetry: {Path.Combine(folder, Telemetry.FileName)} (local file, nothing is sent)");
            if (audit.Bundle is not null)
            {
                output.WriteLine($"Evidence for the model: {Path.Combine(folder, "bundle.json")}");
                output.WriteLine($"Next: write answers.json (see answers.schema.json) and run the same audit with --answers <file>.");
            }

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
