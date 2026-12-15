using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using RepoAuditor.Cli.Checks;

namespace RepoAuditor.Cli.Reporting;

/// <summary>
/// The telemetry of one run, as a local file in OTLP JSON ([ADR 0012](../../../../docs/adr/0012-local-telemetry-and-usage.md)).
/// Nothing in it comes from the audited repository except the type, and nothing is sent anywhere: the tool has no
/// exporter. Every attribute is written by name from a fixed list, so that a new field of the results is never
/// carried over by accident.
/// </summary>
public static partial class Telemetry
{
    public const string FileName = "telemetry.otlp.json";

    public const string Meter = "repo-auditor";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, NewLine = "\n" };

    public static string Version =>
        (typeof(Telemetry).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown").Split('+')[0];

    /// <param name="results">The results of the run.</param>
    /// <param name="codeExecution">How the audited code ran: none, container or host.</param>
    public static string Write(AuditResults results, string codeExecution)
    {
        var end = ToNanoseconds(results.StartedAtUtc.AddSeconds(results.DurationSeconds));
        var start = ToNanoseconds(results.StartedAtUtc);

        object Point(object value, params (string Key, string Value)[] attributes) => new Dictionary<string, object>
        {
            ["attributes"] = attributes.Select(a => Attribute(a.Key, a.Value)).ToList(),
            ["startTimeUnixNano"] = start,
            ["timeUnixNano"] = end,
            [value is double ? "asDouble" : "asInt"] = value is long l ? l.ToString(CultureInfo.InvariantCulture) : value,
        };

        object Gauge(string name, string unit, string description, params object[] points) => new Dictionary<string, object>
        {
            ["name"] = name,
            ["unit"] = unit,
            ["description"] = description,
            ["gauge"] = new Dictionary<string, object> { ["dataPoints"] = points },
        };

        var metrics = new List<object>
        {
            Gauge("repo_auditor.run.duration", "s", "Duration of the run", Point(results.DurationSeconds)),
            Gauge("repo_auditor.run.errors", "{error}", "Errors of checks that failed to run", Point((long)results.Errors.Count)),
            Gauge("repo_auditor.run.score", "{point}", "Score of the run, out of 100", Point((long)results.Score.Total)),
            Gauge(
                "repo_auditor.check.result",
                "1",
                "One point for each check, with its result",
                results.Checks.Select(c => Point(1L, ("check.id", c.Id), ("check.result", Snake(c.Result)))).ToArray()),
        };

        var resource = new List<object>
        {
            Attribute("service.name", "repo-auditor"),
            Attribute("service.version", Version),
            Attribute("run.id", results.RunId ?? ""),
            Attribute("run.mode", results.Mode),
            Attribute("run.partial", results.Partial),
            Attribute("checklist.version", (long)results.ChecklistVersion),
            Attribute("repository.type", results.Type),
            Attribute("code.execution", codeExecution),
            Attribute("model", Model(results.Model)),
            Attribute("os.description", results.OperatingSystem),
        };

        var document = new Dictionary<string, object>
        {
            ["resourceMetrics"] = new[]
            {
                new Dictionary<string, object>
                {
                    ["resource"] = new Dictionary<string, object> { ["attributes"] = resource },
                    ["scopeMetrics"] = new[]
                    {
                        new Dictionary<string, object>
                        {
                            ["scope"] = new Dictionary<string, object> { ["name"] = Meter, ["version"] = Version },
                            ["metrics"] = metrics,
                        },
                    },
                },
            },
        };
        return JsonSerializer.Serialize(document, Options) + "\n";
    }

    /// <summary>
    /// The name of a model is written by the model that answered, so it is cut to a short name of letters,
    /// digits and a few signs. Anything else is not a name.
    /// </summary>
    public static string Model(string? model) =>
        string.IsNullOrWhiteSpace(model) ? "none" : ModelName().IsMatch(model.Trim()) ? model.Trim() : "unknown";

    private static Dictionary<string, object> Attribute(string key, object value) => new()
    {
        ["key"] = key,
        ["value"] = value switch
        {
            bool b => new Dictionary<string, object> { ["boolValue"] = b },
            long l => new Dictionary<string, object> { ["intValue"] = l.ToString(CultureInfo.InvariantCulture) },
            _ => new Dictionary<string, object> { ["stringValue"] = value.ToString() ?? "" },
        },
    };

    private static string ToNanoseconds(DateTimeOffset time) =>
        ((time.UtcTicks - DateTime.UnixEpoch.Ticks) * 100).ToString(CultureInfo.InvariantCulture);

    private static string Snake(CheckResult result) => result switch
    {
        CheckResult.Pass => "pass",
        CheckResult.Fail => "fail",
        CheckResult.NotVerified => "not_verified",
        _ => "not_applicable",
    };

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._()/:+-]{0,63}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ModelName();
}
