using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace RepoAuditor.Cli.Tools;

public sealed record ProcessResult(int ExitCode, string Output, string Error);

public sealed class ToolUnavailableException(string message) : Exception(message);

/// <summary>The only way to start a process. Tests replace it.</summary>
public interface IProcessRunner
{
    ProcessResult Run(string tool, IReadOnlyList<string> arguments, string? workingDirectory = null);
}

public sealed class ProcessRunner : IProcessRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    public ProcessResult Run(string tool, IReadOnlyList<string> arguments, string? workingDirectory = null)
    {
        var start = new ProcessStartInfo(tool)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = workingDirectory ?? "",
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        // Runs never wait for a person.
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GCM_INTERACTIVE"] = "never";

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new ToolUnavailableException($"'{tool}' could not be started.");
        }
        catch (Win32Exception exception)
        {
            throw new ToolUnavailableException($"'{tool}' is not available: {exception.Message}");
        }

        using (process)
        {
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(Timeout))
            {
                process.Kill(entireProcessTree: true);
                throw new ToolUnavailableException($"'{tool}' did not finish within {Timeout.TotalMinutes} minutes.");
            }

            return new ProcessResult(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
        }
    }
}
