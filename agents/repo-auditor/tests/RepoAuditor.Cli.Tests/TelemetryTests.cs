using System.Text.Json;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Scoring;
using Xunit;

namespace RepoAuditor.Cli.Tests;

public sealed class TelemetryTests(AuditedFixture audit) : IClassFixture<AuditedFixture>
{
    private static readonly string[] ResourceKeys =
    [
        "service.name", "service.version", "run.id", "run.mode", "run.partial", "checklist.version",
        "repository.type", "code.execution", "model", "os.description",
    ];

    private static AuditResults Hostile(string? model = "model@example.com")
    {
        var checks = Fixtures.Checklist.Checks
            .Select(c => new CheckReport(
                c.Id, c.Kind, c.Priority, CheckResult.Fail, "reason with me@example.com", [new Evidence("src/Secret.cs:3", "password=hunter2 owner@example.com")]))
            .ToList();
        var score = Scorer.Score(Fixtures.Checklist, checks.ToDictionary(c => c.Id, c => c.Result));
        return new AuditResults(
            1, 1, "https://user:ghp_SECRET@github.com/owner/name", "owner/name", "secret-branch", new string('a', 40), "app", "no-llm", false,
            true, score.Incomplete, score, checks, ["a note about C:\\Users\\Alex\\secret"], [], new Dictionary<string, string>(), "test",
            DateTimeOffset.UnixEpoch, 12.5, ["COD-1: failed on C:\\Users\\Alex\\x with me@example.com"], TokenUsage.None, model,
            "11111111-2222-3333-4444-555555555555");
    }

    private static JsonElement Metric(JsonDocument document, string name) =>
        document.RootElement.GetProperty("resourceMetrics")[0].GetProperty("scopeMetrics")[0].GetProperty("metrics").EnumerateArray()
            .Single(m => m.GetProperty("name").GetString() == name);

    [Fact]
    public void An_audit_leaves_the_telemetry_of_the_run_next_to_its_results()
    {
        Assert.True(audit.Exists(Telemetry.FileName));
        using var results = JsonDocument.Parse(audit.Read("results.json"));
        using var telemetry = JsonDocument.Parse(audit.Read(Telemetry.FileName));
        var resource = telemetry.RootElement.GetProperty("resourceMetrics")[0].GetProperty("resource").GetProperty("attributes");

        string Value(string key) => resource.EnumerateArray().Single(a => a.GetProperty("key").GetString() == key).GetProperty("value").GetProperty("stringValue").GetString()!;
        Assert.True(Guid.TryParse(results.RootElement.GetProperty("runId").GetString(), out _));
        Assert.Equal(results.RootElement.GetProperty("runId").GetString(), Value("run.id"));
        Assert.Equal("app", Value("repository.type"));
        Assert.Equal("no-llm", Value("run.mode"));
        Assert.Equal("none", Value("code.execution"));
        Assert.Equal("none", Value("model"));
        Assert.Contains("Telemetry:", audit.Output);
    }

    [Fact]
    public void It_has_the_shape_of_OTLP_JSON_and_one_result_for_each_check()
    {
        using var telemetry = JsonDocument.Parse(Telemetry.Write(Hostile(), "container"));
        var scope = telemetry.RootElement.GetProperty("resourceMetrics")[0].GetProperty("scopeMetrics")[0];
        Assert.Equal("repo-auditor", scope.GetProperty("scope").GetProperty("name").GetString());

        // OTLP JSON writes 64-bit integers and times as strings.
        var duration = Metric(telemetry, "repo_auditor.run.duration").GetProperty("gauge").GetProperty("dataPoints")[0];
        Assert.Equal(12.5, duration.GetProperty("asDouble").GetDouble());
        Assert.Equal(JsonValueKind.String, duration.GetProperty("timeUnixNano").ValueKind);
        var errors = Metric(telemetry, "repo_auditor.run.errors").GetProperty("gauge").GetProperty("dataPoints")[0];
        Assert.Equal("1", errors.GetProperty("asInt").GetString());

        var points = Metric(telemetry, "repo_auditor.check.result").GetProperty("gauge").GetProperty("dataPoints").EnumerateArray().ToList();
        Assert.Equal(Fixtures.Checklist.Checks.Select(c => c.Id).Order(), points.Select(p => Attribute(p, "check.id")).Order());
        Assert.All(points, p => Assert.Equal("fail", Attribute(p, "check.result")));
    }

    [Fact]
    public void It_holds_no_code_secret_email_path_or_name_of_the_repository()
    {
        var text = Telemetry.Write(Hostile(), "host");

        foreach (var forbidden in new[]
        {
            "ghp_SECRET", "hunter2", "example.com", "owner/name", "github.com", "secret-branch", "Secret.cs", "C:\\\\Users", "Alex", new string('a', 40),
            "reason with", "a note about",
        })
        {
            Assert.DoesNotContain(forbidden, text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Only_named_attributes_are_written()
    {
        using var telemetry = JsonDocument.Parse(Telemetry.Write(Hostile("a-model"), "container"));
        var resource = telemetry.RootElement.GetProperty("resourceMetrics")[0].GetProperty("resource").GetProperty("attributes");
        Assert.Equal(ResourceKeys.Order(), resource.EnumerateArray().Select(a => a.GetProperty("key").GetString()!).Order());

        var scope = telemetry.RootElement.GetProperty("resourceMetrics")[0].GetProperty("scopeMetrics")[0].GetProperty("metrics");
        var keys = scope.EnumerateArray()
            .SelectMany(m => m.GetProperty("gauge").GetProperty("dataPoints").EnumerateArray())
            .SelectMany(p => p.GetProperty("attributes").EnumerateArray())
            .Select(a => a.GetProperty("key").GetString()!)
            .Distinct()
            .Order();
        Assert.Equal(["check.id", "check.result"], keys);
    }

    [Theory]
    [InlineData(null, "none")]
    [InlineData("claude-sonnet-5-5", "claude-sonnet-5-5")]
    [InlineData("GPT-6 (Codex)", "GPT-6 (Codex)")]
    [InlineData("me@example.com", "unknown")]
    [InlineData("a model\nwith a line break", "unknown")]
    [InlineData("https://example.com/x?token=abc", "unknown")]
    public void The_name_of_the_model_is_a_name_and_nothing_else(string? model, string expected) =>
        Assert.Equal(expected, Telemetry.Model(model));

    [Fact]
    public void The_telemetry_does_not_change_when_the_run_is_the_same_apart_from_the_identifier()
    {
        var first = Telemetry.Write(Hostile(), "none");
        var second = Telemetry.Write(Hostile() with { RunId = "99999999-2222-3333-4444-555555555555" }, "none");
        Assert.Equal(first.Replace("11111111", "99999999"), second);
    }

    private static string Attribute(JsonElement point, string key) =>
        point.GetProperty("attributes").EnumerateArray().Single(a => a.GetProperty("key").GetString() == key).GetProperty("value").GetProperty("stringValue").GetString()!;
}
