using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Scoring;

namespace RepoAuditor.Cli.Reporting;

public sealed record CheckReport(
    string Id,
    string Kind,
    string Priority,
    CheckResult Result,
    string? Reason,
    IReadOnlyList<Evidence> Evidence,
    [property: JsonIgnore] bool ScriptDidNotRun = false);

public sealed record AppliedExclusion(string Fingerprint, string Reason);

public sealed record TokenUsage(long Input, long Output, long CacheRead, long CacheCreation, long Total)
{
    public static TokenUsage None { get; } = new(0, 0, 0, 0, 0);
}

public sealed record AuditResults(
    int SchemaVersion,
    int ChecklistVersion,
    string Repository,
    string? GitHubRepository,
    string Branch,
    string Commit,
    string Type,
    string Mode,
    bool AllowCodeExecution,
    bool Partial,
    bool Incomplete,
    ScoreCard Score,
    IReadOnlyList<CheckReport> Checks,
    IReadOnlyList<string> Observations,
    IReadOnlyList<AppliedExclusion> Exclusions,
    IReadOnlyDictionary<string, string> Tools,
    string OperatingSystem,
    DateTimeOffset StartedAtUtc,
    double DurationSeconds,
    IReadOnlyList<string> Errors,
    TokenUsage Tokens,
    string? Model = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RunId = null)
{
    public const int CurrentSchemaVersion = 1;


    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    public int ReachableScore(ChecklistDefinition checklist) =>
        Scorer.Reachable(checklist, Checks.ToDictionary(c => c.Id, c => c.Result), AllowCodeExecution);

    public string ToJson() => JsonSerializer.Serialize(this, Options) + "\n";
}
