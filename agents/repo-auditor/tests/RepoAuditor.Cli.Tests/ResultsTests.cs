using System.Text.Json;
using System.Text.Json.Nodes;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

/// <summary>A whole audit of a fixture repository, without a hosting service.</summary>
public sealed class AuditedFixture : IDisposable
{
    private readonly TempFolder _output = new();

    public AuditedFixture()
    {
        using var repository = new FixtureRepository();
        repository.Write("README.md", "# Sample\n\n## Architecture\n\nSee [missing](docs/missing.md).\n");
        Commit = repository.Commit("feat: add the readme");
        repository.Write("DECISIONS.md", "Not committed, so a clean clone does not have it.");

        var output = new StringWriter();
        var error = new StringWriter();
        Code = Application.Run(
            ["audit", repository.Path, "--type", "app", "--no-llm", "--output", _output.Path],
            new ProcessRunner(),
            output,
            error);
        Output = output.ToString();
        Error = error.ToString();
    }

    public string Commit { get; }

    public int Code { get; }

    public string Output { get; }

    public string Error { get; }

    public string Read(string file) => File.ReadAllText(Path.Combine(_output.Path, file));

    public bool Exists(string file) => File.Exists(Path.Combine(_output.Path, file));

    public void Dispose() => _output.Dispose();
}

public class ResultsTests(AuditedFixture audit) : IClassFixture<AuditedFixture>
{
    private static readonly string SchemaFile = Path.Combine(AppContext.BaseDirectory, "results.schema.json");

    [Fact]
    public void The_audit_ran() => Assert.True(audit.Code is Application.Completed or Application.Incomplete, audit.Error);

    [Fact]
    public void The_report_and_the_output_show_the_maximum_reachable_in_this_mode()
    {
        Assert.Contains("The maximum reachable in this mode (no model, no code execution) is 35/100.", audit.Read("report.md"));
        Assert.Contains("(partial: no model; maximum in this mode: 35/100)", audit.Output);
    }

    [Fact]
    public void Results_match_the_schema_in_names_types_and_values() => Assert.Empty(Validate(audit.Read("results.json")));

    [Theory]
    [InlineData("commit", "\"abc\"")]
    [InlineData("type", "\"web\"")]
    [InlineData("partial", "\"true\"")]
    [InlineData("durationSeconds", "-1")]
    [InlineData("startedAtUtc", "\"yesterday\"")]
    [InlineData("schemaVersion", "2")]
    [InlineData("errors", "[1]")]
    [InlineData("score.total", "101")]
    [InlineData("score.total", "1.5")]
    [InlineData("tokens.total", "-7")]
    [InlineData("tokens.input", "\"7\"")]
    [InlineData("checks.0.result", "\"passed\"")]
    [InlineData("checks.0.priority", "\"P3\"")]
    [InlineData("checks.0.evidence.0.detail", "null")]
    [InlineData("checks.0.extra", "1")]
    public void The_schema_rejects_wrong_values(string path, string replacement)
    {
        var root = JsonNode.Parse(audit.Read("results.json"))!;
        var segments = path.Split('.');
        var node = root;
        foreach (var segment in segments[..^1])
        {
            node = int.TryParse(segment, out var index) ? node[index]! : node[segment]!;
        }

        node[segments[^1]] = JsonNode.Parse(replacement);

        Assert.NotEmpty(Validate(root.ToJsonString()));
    }

    [Fact]
    public void Results_hold_the_expected_values()
    {
        using var results = JsonDocument.Parse(audit.Read("results.json"));
        var root = results.RootElement;

        Assert.Equal("main", root.GetProperty("branch").GetString());
        Assert.Equal(audit.Commit, root.GetProperty("commit").GetString());
        Assert.Equal("app", root.GetProperty("type").GetString());
        Assert.Equal("no-llm", root.GetProperty("mode").GetString());
        Assert.False(root.GetProperty("allowCodeExecution").GetBoolean());
        Assert.True(root.GetProperty("partial").GetBoolean());
        Assert.Equal(0, root.GetProperty("errors").GetArrayLength());
        Assert.Equal(36, root.GetProperty("checks").GetArrayLength());
        Assert.Equal("pass", Result(root, "ARQ-1"));
        Assert.Equal("fail", Result(root, "DEC-1"));
        Assert.Equal("fail", Result(root, "DOC-2"));
        // No configuration was passed, so there are no allowed addresses to compare with.
        Assert.Equal("not_verified", Result(root, "SEC-2"));
        Assert.Equal("pass", Result(root, "GIT-1"));
        Assert.Equal("not_verified", Result(root, "ARQ-3"));
        Assert.Equal("not_verified", Result(root, "COD-1"));
        Assert.Equal("not_verified", Result(root, "CI-2"));

        var score = root.GetProperty("score");
        var architecture = score.GetProperty("criteria").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "ARQ");
        Assert.Equal(1, architecture.GetProperty("passed").GetInt32());
        Assert.Equal(3, architecture.GetProperty("applicable").GetInt32());
        Assert.Equal(5m, architecture.GetProperty("score").GetDecimal());
        var sum = score.GetProperty("criteria").EnumerateArray().Sum(c => c.GetProperty("score").GetDecimal());
        Assert.InRange(score.GetProperty("raw").GetDecimal(), sum - 0.1m, sum + 0.1m);
    }

    [Fact]
    public void The_report_says_the_score_is_partial()
    {
        var report = audit.Read("report.md");

        Assert.Contains("partial", report);
        foreach (var section in new[] { "## Summary", "## Score per criterion", "## Findings", "## Not verified", "## Observations", "## Consumption" })
        {
            Assert.Contains(section, report);
        }
    }

    [Fact]
    public void Issue_drafts_are_written() => Assert.True(audit.Exists(Path.Combine("issues", "milestone.md")));

    private static IReadOnlyList<string> Validate(string json)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(SchemaFile));
        using var value = JsonDocument.Parse(json);
        return SchemaValidator.Validate(schema.RootElement, value.RootElement);
    }

    private static string? Result(JsonElement root, string id) =>
        root.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == id).GetProperty("result").GetString();
}
