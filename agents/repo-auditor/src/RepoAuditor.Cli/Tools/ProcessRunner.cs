using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace RepoAuditor.Cli.Tools;

public sealed record ProcessResult(int ExitCode, string Output, string Error);

public sealed class ToolUnavailableException(string message) : Exception(message);

/// <summary>The only way to start a process. Tests replace it.</summary>
public interface IProcessRunner
{
    ProcessResult Run(string tool, IReadOnlyList<string> arguments, string? workingDirectory = null);
}

public sealed class ProcessRunner(TimeSpan limit, IReadOnlyDictionary<string, string>? environment = null) : IProcessRunner
{
    /// <summary>No process may take longer: a check that needs one that does is not verified.</summary>
    public static readonly TimeSpan DefaultLimit = TimeSpan.FromMinutes(30);

    public ProcessRunner()
        : this(DefaultLimit)
    {
    }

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

        // Runs never wait for a person, tool messages are read in English and no build server stays behind.
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GCM_INTERACTIVE"] = "never";
        start.Environment["GH_PROMPT_DISABLED"] = "1";
        start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        start.Environment["UseSharedCompilation"] = "false";

        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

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
            var clock = Stopwatch.StartNew();
            if (!process.WaitForExit(limit))
            {
                process.Kill(entireProcessTree: true);
                throw TooSlow(tool);
            }

            // A process that it left behind can keep the output open after it ends.
            var left = limit - clock.Elapsed;
            if (!Task.WhenAll(output, error).Wait(left > TimeSpan.Zero ? left : TimeSpan.Zero))
            {
                throw TooSlow(tool);
            }

            return new ProcessResult(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
        }
    }

    private ToolUnavailableException TooSlow(string tool) =>
        new(string.Create(CultureInfo.InvariantCulture, $"'{tool}' did not finish within {limit.TotalMinutes:0.##} minutes."));
}
