using System.Text.Json;
using System.Text.RegularExpressions;

namespace RepoAuditor.Cli.Tools;

/// <summary>A possible secret. The value is never kept.</summary>
public sealed record SecretFinding(string Fingerprint, string Rule, string File, int Line, string Commit);

public sealed record SecretScan(string Scanner, IReadOnlyList<SecretFinding> Findings);

/// <summary>
/// Runs gitleaks over every ref of a bare mirror, so that no setting of the audited repository applies:
/// the configuration and the ignore file come from the auditor, and inline allow comments are ignored.
/// </summary>
public sealed partial class GitleaksClient(IProcessRunner runner)
{
    private const int FindingsExitCode = 10;

    public SecretScan Scan(string mirror, string workspace, string containerImage)
    {
        var settings = Directory.CreateDirectory(Path.Combine(workspace, "secret-scan")).FullName;
        File.WriteAllText(Path.Combine(settings, "gitleaks.toml"), "[extend]\nuseDefault = true\n");

        var (scanner, result) = Available("gitleaks", ["version"])
            ? ("gitleaks", runner.Run("gitleaks", Arguments(mirror, settings)))
            : RunContainer(mirror, settings, containerImage);

        if (result.ExitCode is not (0 or FindingsExitCode))
        {
            throw new ToolUnavailableException($"The secret scan failed with exit code {result.ExitCode}: {LastLine(result.Error)}");
        }

        // A scan that read no history must never count as clean.
        var scanned = ScannedPattern().Match(result.Error);
        if (!scanned.Success || scanned.Groups["count"].Value == "0" || result.Error.Contains(" ERR ", StringComparison.Ordinal))
        {
            throw new ToolUnavailableException($"The secret scan did not read the history: {LastLine(result.Error)}");
        }

        return new SecretScan(scanner, Parse(result.Output));
    }

    private (string, ProcessResult) RunContainer(string mirror, string settings, string image)
    {
        if (!Available("docker", ["version", "--format", "{{.Server.Version}}"]))
        {
            throw new ToolUnavailableException("Neither gitleaks nor a running Docker is available.");
        }

        var name = $"repo-auditor-{Guid.NewGuid():N}";
        List<string> arguments =
        [
            "run", "--rm", "--name", name, "--network", "none",
            "-v", $"{mirror}:/repo:ro",
            "-v", $"{settings}:/settings:ro",
            // The mounted clone belongs to another user inside the container.
            "-e", "GIT_CONFIG_COUNT=1", "-e", "GIT_CONFIG_KEY_0=safe.directory", "-e", "GIT_CONFIG_VALUE_0=*",
            image,
            .. Arguments("/repo", "/settings"),
        ];
        try
        {
            return ($"container {image}", runner.Run("docker", arguments));
        }
        catch (ToolUnavailableException exception)
        {
            // Stopping the docker command does not stop the container.
            if (Remove(name))
            {
                throw;
            }

            throw new ToolUnavailableException($"{exception.Message} The container {name} may still be running.");
        }
    }

    private bool Remove(string container)
    {
        try
        {
            return runner.Run("docker", ["rm", "--force", container]).ExitCode == 0;
        }
        catch (ToolUnavailableException)
        {
            // The caller reports it next to why the scan did not finish.
            return false;
        }
    }

    private static string[] Arguments(string repository, string settings) =>
    [
        "git", repository,
        "--config", $"{settings}/gitleaks.toml",
        "--gitleaks-ignore-path", settings,
        "--ignore-gitleaks-allow",
        "--redact",
        "--no-banner",
        "--no-color",
        "--exit-code", FindingsExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "--report-format", "json",
        "--report-path", "-",
    ];

    private bool Available(string tool, string[] arguments)
    {
        try
        {
            return runner.Run(tool, arguments).ExitCode == 0;
        }
        catch (ToolUnavailableException)
        {
            return false;
        }
    }

    private static List<SecretFinding> Parse(string report)
    {
        try
        {
            using var document = JsonDocument.Parse(report);
            return document.RootElement.EnumerateArray()
                .Select(f => new SecretFinding(
                    f.GetProperty("Fingerprint").GetString()!,
                    f.GetProperty("RuleID").GetString()!,
                    f.GetProperty("File").GetString()!,
                    f.GetProperty("StartLine").GetInt32(),
                    f.GetProperty("Commit").GetString()!))
                .ToList();
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // The report is not repeated: it describes secrets.
            throw new ToolUnavailableException("The secret scan report cannot be read.");
        }
    }

    private static string LastLine(string text) => text.Trim().Split('\n')[^1].Trim();

    [GeneratedRegex(@"(?<count>\d+) commits scanned")]
    private static partial Regex ScannedPattern();
}
