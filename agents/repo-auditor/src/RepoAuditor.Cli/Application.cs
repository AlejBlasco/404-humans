using System.Text.RegularExpressions;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli;

public static partial class Application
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
            var results = new AuditRunner(checklist, CheckRegistry.ScriptChecks(), processes).Run(options);
            var path = AuditRunner.Write(options, results);

            var incomplete = results.Incomplete ? ", INCOMPLETE: secret scan not verified" : "";
            output.WriteLine($"Score: {results.Score.Total}/100 (partial: no model){incomplete}");
            output.WriteLine($"P0 failures: {results.Checks.Count(c => c is { Priority: "P0", Result: CheckResult.Fail })}");
            output.WriteLine($"Results: {path}");
            return results.Incomplete ? Incomplete : Completed;
        }
        catch (Exception exception) when (exception is UsageException or CloneException or ChecklistException or ToolUnavailableException
            or IOException or UnauthorizedAccessException)
        {
            // Messages from tools can repeat a URL that holds a password.
            error.WriteLine($"Error: {CredentialsPattern().Replace(exception.Message, "://")}");
            if (exception is UsageException)
            {
                error.WriteLine("Run 'repo-auditor --help' for usage.");
            }

            return UsageError;
        }
    }

    [GeneratedRegex(@"://[^/\s'""]+@")]
    private static partial Regex CredentialsPattern();
}
