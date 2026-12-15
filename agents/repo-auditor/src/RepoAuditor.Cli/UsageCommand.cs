using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Reporting;

namespace RepoAuditor.Cli;

/// <summary>
/// <c>repo-auditor usage</c>: adds the tokens that the host tool measured to a run that already exists
/// ([ADR 0012](../../../docs/adr/0012-local-telemetry-and-usage.md)). It changes the tokens of results.json, the
/// consumption of the report and the metrics of the telemetry, and nothing else.
/// </summary>
public static partial class UsageCommand
{
    public const string Usage = """
        repo-auditor usage <output folder> --source <file> [--session <id>]

          <output folder>   The folder of an audit that already ran.
          --source <file>   What the host tool measured: a usage.json, the output of
                            'claude -p --output-format json', or an OTLP metrics export of Claude Code.
          --session <id>    The session of this audit, when the source holds more than one.

        Only the numbers are read, with the model and the session. Nothing else of the source is stored or printed.
        With --no-llm there are no tokens, and the command refuses.
        """;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter error)
    {
        try
        {
            string? folder = null, source = null, session = null;
            for (var i = 1; i < arguments.Count; i++)
            {
                string Value() => i + 1 < arguments.Count && !arguments[i + 1].StartsWith('-')
                    ? arguments[++i]
                    : throw new UsageException($"{arguments[i]} needs a value.");
                switch (arguments[i])
                {
                    case "--source": source = Value(); break;
                    case "--session": session = Value(); break;
                    case var other when other.StartsWith('-'): throw new UsageException($"Unknown option {other}.");
                    default: folder = folder is null ? arguments[i] : throw new UsageException("Only one output folder is accepted."); break;
                }
            }

            if (folder is null || source is null)
            {
                throw new UsageException("usage needs an output folder and --source.");
            }

            var measured = Apply(folder, UsageSource.Read(source, session));
            output.WriteLine(measured.Estimate
                ? $"Estimated tokens: about {measured.Total} (kept apart, not measured)"
                : $"Tokens: {measured.Total} (input {measured.Input}, output {measured.Output}, cache read {measured.CacheRead}, cache creation {measured.CacheCreation})");
            output.WriteLine($"Source: {measured.Kind}; attribution: {measured.Attribution}");
            if (measured.CostUsd is { } cost)
            {
                output.WriteLine($"Cost: about ${cost.ToString("0.00", CultureInfo.InvariantCulture)}, indicative: under a subscription it is not an invoice");
            }

            return Application.Completed;
        }
        catch (Exception exception) when (exception is UsageException or IOException or UnauthorizedAccessException or JsonException)
        {
            error.WriteLine($"Error: {Redactor.Clean(exception is JsonException ? "A file of the run is not valid JSON." : exception.Message)}");
            if (exception is UsageException)
            {
                error.WriteLine("Run 'repo-auditor usage --help' for usage.");
            }

            return Application.UsageError;
        }
    }

    private static MeasuredUsage Apply(string folder, MeasuredUsage measured)
    {
        var resultsFile = Path.Combine(folder, "results.json");
        var telemetryFile = Path.Combine(folder, Telemetry.FileName);
        var reportFile = Path.Combine(folder, "report.md");
        if (!File.Exists(resultsFile) || !File.Exists(telemetryFile))
        {
            throw new UsageException("The folder is not the output of an audit: results.json or the telemetry is missing.");
        }

        var results = JsonNode.Parse(File.ReadAllText(resultsFile))?.AsObject() ?? throw new UsageException("results.json is empty.");
        if ((string?)results["mode"] == AuditOptions.NoModelMode)
        {
            throw new UsageException("A run with --no-llm has no model, so it has no tokens.");
        }

        var telemetry = JsonNode.Parse(File.ReadAllText(telemetryFile))?.AsObject() ?? throw new UsageException("The telemetry is empty.");
        var scope = telemetry["resourceMetrics"]?[0]?["scopeMetrics"]?[0]?.AsObject() ?? throw new UsageException("The telemetry has no metrics.");
        var metrics = scope["metrics"]?.AsArray() ?? throw new UsageException("The telemetry has no metrics.");
        var resource = telemetry["resourceMetrics"]![0]!["resource"]!["attributes"]!.AsArray();
        var template = metrics[0]?["gauge"]?["dataPoints"]?[0] ?? throw new UsageException("The telemetry has no data points.");
        var start = (string)template["startTimeUnixNano"]!;
        var end = (string)template["timeUnixNano"]!;

        // Running it again replaces what an earlier run wrote, so the figures are never added twice.
        foreach (var old in metrics.Where(m => ((string?)m?["name"])?.StartsWith("repo_auditor.tokens", StringComparison.Ordinal) == true
            || (string?)m?["name"] == "repo_auditor.cost").ToList())
        {
            metrics.Remove(old);
        }

        foreach (var old in resource.Where(a => ((string?)a?["key"])?.StartsWith("tokens.", StringComparison.Ordinal) == true).ToList())
        {
            resource.Remove(old);
        }

        resource.Add(StringAttribute("tokens.source", measured.Kind));
        resource.Add(StringAttribute("tokens.attribution", measured.Attribution));

        JsonObject Point(string value, bool real, params (string Key, string Value)[] attributes) => new()
        {
            ["attributes"] = new JsonArray(attributes.Select(a => (JsonNode)StringAttribute(a.Key, a.Value)).ToArray()),
            ["startTimeUnixNano"] = start,
            ["timeUnixNano"] = end,
            [real ? "asDouble" : "asInt"] = real ? double.Parse(value, CultureInfo.InvariantCulture) : value,
        };

        JsonObject Gauge(string name, string unit, string description, IEnumerable<JsonObject> points) => new()
        {
            ["name"] = name,
            ["unit"] = unit,
            ["description"] = description,
            ["gauge"] = new JsonObject { ["dataPoints"] = new JsonArray(points.Select(p => (JsonNode)p).ToArray()) },
        };

        var tokens = measured.Models.SelectMany(m => new[]
        {
            ("input", m.Input, m.Model), ("output", m.Output, m.Model), ("cacheRead", m.CacheRead, m.Model), ("cacheCreation", m.CacheCreation, m.Model),
        }).Select(t => Point(t.Item2.ToString(CultureInfo.InvariantCulture), false, ("token.type", t.Item1), ("model", t.Item3)));
        metrics.Add(measured.Estimate
            ? Gauge("repo_auditor.tokens.estimated", "{token}", "Estimate from the size of the evidence. Not measured, and not comparable with measured tokens", tokens)
            : Gauge("repo_auditor.tokens", "{token}", "Tokens that the host tool measured for this run", tokens));
        if (measured.CostUsd is { } cost)
        {
            metrics.Add(Gauge(
                "repo_auditor.cost", "USD", "Indicative cost: under a subscription it is not an invoice",
                [Point(cost.ToString("R", CultureInfo.InvariantCulture), true)]));
        }

        if (!measured.Estimate)
        {
            results["tokens"] = new JsonObject
            {
                ["input"] = measured.Input,
                ["output"] = measured.Output,
                ["cacheRead"] = measured.CacheRead,
                ["cacheCreation"] = measured.CacheCreation,
                ["total"] = measured.Total,
            };
        }

        File.WriteAllText(resultsFile, results.ToJsonString(Options) + "\n");
        File.WriteAllText(telemetryFile, telemetry.ToJsonString(Options) + "\n");
        if (File.Exists(reportFile))
        {
            File.WriteAllText(reportFile, ConsumptionLine().Replace(File.ReadAllText(reportFile), _ => Line(measured), 1));
        }

        return measured;
    }

    private static string Line(MeasuredUsage measured)
    {
        if (measured.Estimate)
        {
            return $"- Model tokens: not measured. Estimate from the size of the evidence: about {measured.Total}, not comparable with measured tokens.";
        }

        var line = $"- Model tokens: {measured.Total} (input {measured.Input}, output {measured.Output}, cache read {measured.CacheRead}, cache creation {measured.CacheCreation}); attribution: {measured.Attribution}.";
        return measured.CostUsd is { } cost
            ? $"{line} Cost: about ${cost.ToString("0.00", CultureInfo.InvariantCulture)}, indicative: under a subscription it is not an invoice."
            : line;
    }

    private static JsonObject StringAttribute(string key, string value) => new()
    {
        ["key"] = key,
        ["value"] = new JsonObject { ["stringValue"] = value },
    };

    [GeneratedRegex(@"^- Model tokens:.*$", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ConsumptionLine();
}
