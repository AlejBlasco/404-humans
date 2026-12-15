using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Reporting;

namespace RepoAuditor.Cli;

/// <summary>
/// <c>repo-auditor compare</c>: tokens per audit of two runs, with the output tokens apart, so that versions can be
/// compared ([ADR 0012](../../../docs/adr/0012-local-telemetry-and-usage.md)). It prints numbers and nothing else of the runs.
/// </summary>
public static partial class CompareCommand
{
    /// <summary>A rise of output tokens above this share needs a review, as in the evals.</summary>
    public const double AllowedRise = 0.10;

    public const string Usage = """
        repo-auditor compare <earlier output folder> <later output folder>

        Compares two audits that ran, for example of two versions of the tool or of the checklist: tokens per audit
        with the output tokens apart, duration and score. A rise of output tokens of more than 10% is flagged
        for review. Tokens come from 'repo-auditor usage'; a run without them says 'not available'.
        Different models or tools are not a ranking: the figures are not comparable between them.
        """;

    private sealed record Measure(
        string Version, int ChecklistVersion, string Model, string TokenModels, string Mode, long Input, long Output, long CacheRead, long CacheCreation, long Total,
        double Duration, int Score);

    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error)
    {
        try
        {
            var folders = arguments.Skip(1).ToList();
            if (folders.Count != 2 || folders.Any(f => f.StartsWith('-')))
            {
                throw new UsageException("compare needs two output folders: the earlier and the later.");
            }

            var (before, after) = (Load(folders[0]), Load(folders[1]));
            output.WriteLine("| | Earlier | Later | Change |");
            output.WriteLine("|---|---|---|---|");
            output.WriteLine($"| Tool version | {before.Version} | {after.Version} | |");
            output.WriteLine($"| Checklist version | {before.ChecklistVersion} | {after.ChecklistVersion} | |");
            output.WriteLine($"| Mode | {before.Mode} | {after.Mode} | |");
            output.WriteLine($"| Model | {before.Model} | {after.Model} | |");
            output.WriteLine($"| Model of the tokens | {before.TokenModels} | {after.TokenModels} | |");
            output.WriteLine($"| Score | {before.Score} | {after.Score} | {Change(before.Score, after.Score)} |");
            output.WriteLine($"| Duration (s) | {before.Duration.ToString("0.#", CultureInfo.InvariantCulture)} | {after.Duration.ToString("0.#", CultureInfo.InvariantCulture)} | {Change(before.Duration, after.Duration)} |");

            if (before.Total == 0 || after.Total == 0)
            {
                output.WriteLine();
                output.WriteLine($"Tokens: not available for {(before.Total == 0 ? (after.Total == 0 ? "either run" : "the earlier run") : "the later run")}. Add them with 'repo-auditor usage'.");
                return Application.Completed;
            }

            output.WriteLine($"| Output tokens | {before.Output} | {after.Output} | {Change(before.Output, after.Output)} |");
            output.WriteLine($"| Input tokens | {before.Input} | {after.Input} | {Change(before.Input, after.Input)} |");
            output.WriteLine($"| Cache read tokens | {before.CacheRead} | {after.CacheRead} | {Change(before.CacheRead, after.CacheRead)} |");
            output.WriteLine($"| Cache creation tokens | {before.CacheCreation} | {after.CacheCreation} | {Change(before.CacheCreation, after.CacheCreation)} |");
            output.WriteLine($"| Total tokens | {before.Total} | {after.Total} | {Change(before.Total, after.Total)} |");
            output.WriteLine();
            if (before.TokenModels != after.TokenModels)
            {
                output.WriteLine("The models differ, so the figures are not comparable: they are not a ranking.");
            }

            if (before.Output > 0 && after.Output > before.Output * (1 + AllowedRise))
            {
                output.WriteLine($"Output tokens rose by more than {(AllowedRise * 100).ToString("0", CultureInfo.InvariantCulture)}%: review it and record the review with the results.");
            }

            return Application.Completed;
        }
        catch (Exception exception) when (exception is UsageException or IOException or UnauthorizedAccessException or JsonException)
        {
            error.WriteLine($"Error: {Redactor.Clean(exception is JsonException ? "A file of the run is not valid JSON." : exception.Message)}");
            if (exception is UsageException)
            {
                error.WriteLine("Run 'repo-auditor compare --help' for usage.");
            }

            return Application.UsageError;
        }
    }

    private static Measure Load(string folder)
    {
        var resultsFile = Path.Combine(folder, "results.json");
        if (!File.Exists(resultsFile))
        {
            throw new UsageException("A folder is not the output of an audit: results.json is missing.");
        }

        using var results = JsonDocument.Parse(File.ReadAllText(resultsFile));
        var root = results.RootElement;
        var tokens = root.GetProperty("tokens");
        long Tokens(string name) => tokens.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? Math.Max(0, number) : 0;
        var model = root.TryGetProperty("model", out var name) && name.ValueKind == JsonValueKind.String ? Telemetry.Model(name.GetString()) : "none";
        return new Measure(
            Version(Path.Combine(folder, Telemetry.FileName)),
            root.GetProperty("checklistVersion").GetInt32(),
            model,
            TokenModels(Path.Combine(folder, Telemetry.FileName)),
            root.GetProperty("mode").GetString() is { } mode && Plain().IsMatch(mode) ? mode : "unknown",
            Tokens("input"), Tokens("output"), Tokens("cacheRead"), Tokens("cacheCreation"), Tokens("total"),
            root.GetProperty("durationSeconds").GetDouble(),
            root.GetProperty("score").GetProperty("total").GetInt32());
    }

    /// <summary>The version of the tool that wrote the run, from its telemetry. Only a version-like text is shown.</summary>
    private static string Version(string telemetryFile)
    {
        if (!File.Exists(telemetryFile))
        {
            return "unknown";
        }

        using var document = JsonDocument.Parse(File.ReadAllText(telemetryFile));
        var attributes = document.RootElement.GetProperty("resourceMetrics")[0].GetProperty("resource").GetProperty("attributes");
        foreach (var attribute in attributes.EnumerateArray().Where(a => a.GetProperty("key").GetString() == "service.version"))
        {
            var version = attribute.GetProperty("value").GetProperty("stringValue").GetString();
            return version is not null && Plain().IsMatch(version) ? version : "unknown";
        }

        return "unknown";
    }

    /// <summary>The models of the measured tokens, from the telemetry. Each one goes through the same rule as when it was written.</summary>
    private static string TokenModels(string telemetryFile)
    {
        if (!File.Exists(telemetryFile))
        {
            return "none";
        }

        using var document = JsonDocument.Parse(File.ReadAllText(telemetryFile));
        var metrics = document.RootElement.GetProperty("resourceMetrics")[0].GetProperty("scopeMetrics")[0].GetProperty("metrics").EnumerateArray();
        var models = metrics.Where(m => m.GetProperty("name").GetString() == "repo_auditor.tokens")
            .SelectMany(m => m.GetProperty("gauge").GetProperty("dataPoints").EnumerateArray())
            .SelectMany(p => p.GetProperty("attributes").EnumerateArray().Where(a => a.GetProperty("key").GetString() == "model"))
            .Select(a => Telemetry.Model(a.GetProperty("value").GetProperty("stringValue").GetString()))
            .Distinct().Order().ToList();
        return models.Count == 0 ? "none" : string.Join(", ", models);
    }

    private static string Change(double before, double after) =>
        before > 0 ? $"{((after - before) / before * 100).ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture)}%" : after > 0 ? "n/a" : "0";

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9.+-]{0,39}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Plain();
}
