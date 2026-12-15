using System.Text.Json;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Tools;
using Xunit;

namespace RepoAuditor.Cli.Tests;

/// <summary>The command that adds the tokens of the host tool to a run ([ADR 0012](../../../../docs/adr/0012-local-telemetry-and-usage.md)).</summary>
public sealed class UsageTests : IDisposable
{
    private const string Session = "11111111-aaaa-bbbb-cccc-000000000001";
    private const string OtherSession = "22222222-aaaa-bbbb-cccc-000000000002";

    private static readonly string[] Personal =
    [
        "person@example.com", "user-id-7788", "account-uuid-9900", "org-id-5566", "vscode-terminal", "SECRET-ANSWER-TEXT", "C:\\Users\\Mallory",
    ];

    private readonly TempFolder _run = new();
    private readonly TempFolder _source = new();
    private readonly string _mode;

    public UsageTests() : this("bundle")
    {
    }

    private UsageTests(string mode)
    {
        _mode = mode;
        using var repository = new FixtureRepository();
        repository.Write("README.md", "# Sample\n\n## Architecture\n\nText.\n");
        repository.Commit("feat: add the readme");
        var code = Application.Run(
            ["audit", repository.Path, "--type", "app", mode == "no-llm" ? "--no-llm" : "--quiet", "--output", _run.Path],
            new ProcessRunner(),
            new StringWriter(),
            new StringWriter());
        Assert.True(code is Application.Completed or Application.Incomplete);
    }

    public void Dispose()
    {
        _run.Dispose();
        _source.Dispose();
    }

    private string Source(string name, string content)
    {
        var file = Path.Combine(_source.Path, name);
        File.WriteAllText(file, content);
        return file;
    }

    private (int Code, string Output, string Error) Usage(params string[] arguments)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = Application.Run(["usage", _run.Path, .. arguments], new ProcessRunner(), output, error);
        return (code, output.ToString(), error.ToString());
    }

    private string Read(string file) => File.ReadAllText(Path.Combine(_run.Path, file));

    private static string OtlpExport(params (string Session, string Type, string Model, long Value, long Time)[] points)
    {
        static string Attributes(string session, string type, string model) =>
            """
            [
              {"key":"user.email","value":{"stringValue":"person@example.com"}},
              {"key":"user.id","value":{"stringValue":"user-id-7788"}},
              {"key":"user.account_uuid","value":{"stringValue":"account-uuid-9900"}},
              {"key":"organization.id","value":{"stringValue":"org-id-5566"}},
              {"key":"terminal.type","value":{"stringValue":"vscode-terminal"}},
              {"key":"session.id","value":{"stringValue":"@SESSION"}},
              {"key":"type","value":{"stringValue":"@TYPE"}},
              {"key":"model","value":{"stringValue":"@MODEL"}}
            ]
            """.Replace("@SESSION", session).Replace("@TYPE", type).Replace("@MODEL", model);

        var tokens = string.Join(",", points.Select(p =>
            "{\"attributes\":" + Attributes(p.Session, p.Type, p.Model) + ",\"timeUnixNano\":\"" + p.Time + "\",\"asInt\":\"" + p.Value + "\"}"));
        var cost = "{\"attributes\":" + Attributes(Session, "", "claude-test") + ",\"timeUnixNano\":\"5\",\"asDouble\":0.25}";
        return """
            {"resourceMetrics":[{"resource":{"attributes":[{"key":"host.name","value":{"stringValue":"C:\\Users\\Mallory"}}]},
            "scopeMetrics":[{"metrics":[
              {"name":"claude_code.token.usage","sum":{"aggregationTemporality":2,"dataPoints":[@TOKENS]}},
              {"name":"claude_code.cost.usage","sum":{"aggregationTemporality":2,"dataPoints":[@COST]}},
              {"name":"claude_code.session.count","sum":{"dataPoints":[{"asInt":"1"}]}}
            ]}]}]}
            """.Replace("@TOKENS", tokens).Replace("@COST", cost);
    }

    private const string PrintOutput = """
        {
          "type": "result", "subtype": "success", "is_error": false,
          "result": "SECRET-ANSWER-TEXT person@example.com",
          "session_id": "11111111-aaaa-bbbb-cccc-000000000001",
          "total_cost_usd": 0.1813,
          "cwd": "C:\\Users\\Mallory",
          "usage": {"input_tokens": 14, "output_tokens": 3444, "cache_read_input_tokens": 202276, "cache_creation_input_tokens": 31656},
          "modelUsage": {"claude-test-1": {"inputTokens": 14, "outputTokens": 3444, "cacheReadInputTokens": 202276, "cacheCreationInputTokens": 31656, "costUSD": 0.1813}}
        }
        """;

    [Fact]
    public void The_output_of_claude_print_sets_the_tokens_the_report_and_the_telemetry()
    {
        var (code, output, error) = Usage("--source", Source("print.json", PrintOutput));

        Assert.Equal(Application.Completed, code);
        Assert.Equal("", error);
        using var results = JsonDocument.Parse(Read("results.json"));
        var tokens = results.RootElement.GetProperty("tokens");
        Assert.Equal(14, tokens.GetProperty("input").GetInt64());
        Assert.Equal(3444, tokens.GetProperty("output").GetInt64());
        Assert.Equal(202276, tokens.GetProperty("cacheRead").GetInt64());
        Assert.Equal(31656, tokens.GetProperty("cacheCreation").GetInt64());
        Assert.Equal(14 + 3444 + 202276 + 31656, tokens.GetProperty("total").GetInt64());
        Assert.Empty(Schema(Read("results.json")));
        Assert.Contains("- Model tokens: 237390 (input 14, output 3444", Read("report.md"));
        Assert.Contains("indicative: under a subscription it is not an invoice", Read("report.md"));

        using var telemetry = JsonDocument.Parse(Read(Telemetry.FileName));
        var points = Metric(telemetry, "repo_auditor.tokens").GetProperty("gauge").GetProperty("dataPoints").EnumerateArray().ToList();
        Assert.Equal(4, points.Count);
        var output3444 = points.Single(p => Attribute(p, "token.type") == "output");
        Assert.Equal("3444", output3444.GetProperty("asInt").GetString());
        Assert.Equal("claude-test-1", Attribute(output3444, "model"));
        var cost = Metric(telemetry, "repo_auditor.cost");
        Assert.Contains("Indicative", cost.GetProperty("description").GetString());
        Assert.Contains("Tokens: 237390", output);
    }

    [Fact]
    public void Only_the_figures_are_kept_and_nothing_else_of_the_source_reaches_a_file_or_the_output()
    {
        var export = OtlpExport(
            (Session, "input", "claude-test", 100, 1), (Session, "input", "claude-test", 150, 9),
            (Session, "output", "claude-test", 40, 9), (OtherSession, "output", "claude-test", 99999, 9));
        var (code, output, error) = Usage("--source", Source("export.json", export), "--session", Session);
        var (_, printOutput, printError) = Usage("--source", Source("print.json", PrintOutput));

        Assert.Equal(Application.Completed, code);
        using var results = JsonDocument.Parse(Read("results.json"));
        Assert.Equal(237390, results.RootElement.GetProperty("tokens").GetProperty("total").GetInt64());

        // The export of the first call was replaced by the second. Check the privacy of both calls.
        foreach (var text in new[] { output, error, printOutput, printError, Read("results.json"), Read(Telemetry.FileName), Read("report.md") })
        {
            foreach (var forbidden in Personal)
            {
                Assert.DoesNotContain(forbidden, text, StringComparison.OrdinalIgnoreCase);
            }

            Assert.DoesNotContain(Session, text);
            Assert.DoesNotContain(OtherSession, text);
        }
    }

    [Fact]
    public void An_OTLP_export_is_filtered_by_session_and_the_last_cumulative_point_counts()
    {
        var export = OtlpExport(
            (Session, "input", "claude-test", 100, 1), (Session, "input", "claude-test", 150, 9),
            (Session, "output", "claude-test", 40, 9), (Session, "cacheRead", "claude-test", 7, 9), (OtherSession, "output", "claude-test", 99999, 9));

        var (code, output, _) = Usage("--source", Source("export.json", export), "--session", Session);

        Assert.Equal(Application.Completed, code);
        using var results = JsonDocument.Parse(Read("results.json"));
        var tokens = results.RootElement.GetProperty("tokens");
        Assert.Equal(150, tokens.GetProperty("input").GetInt64());
        Assert.Equal(40, tokens.GetProperty("output").GetInt64());
        Assert.Equal(7, tokens.GetProperty("cacheRead").GetInt64());
        Assert.Equal(197, tokens.GetProperty("total").GetInt64());
        Assert.Contains("Cost: about $0.25", output);
    }

    [Fact]
    public void An_export_with_several_sessions_needs_the_one_of_this_audit_and_changes_nothing_without_it()
    {
        var before = Read("results.json");
        var export = OtlpExport((Session, "input", "claude-test", 1, 1), (OtherSession, "input", "claude-test", 2, 1));

        var (code, output, error) = Usage("--source", Source("export.json", export));

        Assert.Equal(Application.UsageError, code);
        Assert.Contains("2 sessions", error);
        Assert.DoesNotContain(Session, error + output);
        Assert.Equal(before, Read("results.json"));

        var (missing, _, missingError) = Usage("--source", Source("export2.json", export), "--session", "33333333-nothing");
        Assert.Equal(Application.UsageError, missing);
        Assert.Contains("no token usage for that session", missingError);
        Assert.Equal(before, Read("results.json"));
    }

    [Fact]
    public void Running_it_again_replaces_the_figures_and_never_adds_them_twice()
    {
        var source = Source("print.json", PrintOutput);
        Usage("--source", source);
        var first = (Read("results.json"), Read(Telemetry.FileName), Read("report.md"));

        Usage("--source", source);

        Assert.Equal(first, (Read("results.json"), Read(Telemetry.FileName), Read("report.md")));
    }

    [Fact]
    public void It_changes_nothing_of_the_results_but_the_tokens()
    {
        using var before = JsonDocument.Parse(Read("results.json"));
        Usage("--source", Source("print.json", PrintOutput));
        using var after = JsonDocument.Parse(Read("results.json"));

        var changed = before.RootElement.EnumerateObject()
            .Where(p => p.Value.GetRawText() != after.RootElement.GetProperty(p.Name).GetRawText())
            .Select(p => p.Name);
        Assert.Equal(["tokens"], changed);
        Assert.Equal(before.RootElement.EnumerateObject().Count(), after.RootElement.EnumerateObject().Count());
    }

    [Fact]
    public void An_estimate_is_kept_apart_and_the_measured_tokens_stay_at_zero()
    {
        var source = Source("usage.json", """{"source": "size of the evidence", "estimate": true, "input": 5000, "output": 800}""");

        var (code, output, _) = Usage("--source", source);

        Assert.Equal(Application.Completed, code);
        using var results = JsonDocument.Parse(Read("results.json"));
        Assert.Equal(0, results.RootElement.GetProperty("tokens").GetProperty("total").GetInt64());
        using var telemetry = JsonDocument.Parse(Read(Telemetry.FileName));
        Assert.Equal(5800, Metric(telemetry, "repo_auditor.tokens.estimated").GetProperty("gauge").GetProperty("dataPoints").EnumerateArray()
            .Sum(p => long.Parse(p.GetProperty("asInt").GetString()!)));
        Assert.DoesNotContain(telemetry.RootElement.GetProperty("resourceMetrics")[0].GetProperty("scopeMetrics")[0].GetProperty("metrics").EnumerateArray(),
            m => m.GetProperty("name").GetString() == "repo_auditor.tokens");
        Assert.Contains("not measured", Read("report.md"));
        Assert.Contains("not measured", output);
    }

    [Theory]
    [InlineData("""{"source": "self-reported by the model", "attribution": "one-audit-per-session", "input": 1}""", "not the model's own report")]
    [InlineData("""{"source": "claude -p", "input": 1}""", "need an attribution")]
    [InlineData("""{"source": "claude -p", "attribution": "x y z me@example.com", "input": 1}""", "need an attribution")]
    [InlineData("""{"available": false, "source": "none"}""", "not available")]
    [InlineData("""{"hello": "world"}""", "not a usage.json")]
    [InlineData("not json at all, person@example.com", "not valid JSON")]
    public void A_source_that_is_not_a_measure_is_refused_without_repeating_it(string content, string reason)
    {
        var before = Read("results.json");

        var (code, output, error) = Usage("--source", Source("bad.json", content));

        Assert.Equal(Application.UsageError, code);
        Assert.Contains(reason, error);
        Assert.DoesNotContain("example.com", error + output);
        Assert.Equal(before, Read("results.json"));
    }

    [Fact]
    public void A_name_of_a_model_that_is_not_a_name_is_written_as_unknown()
    {
        var source = Source("print.json", PrintOutput.Replace("claude-test-1", "person@example.com"));

        Usage("--source", source);

        Assert.DoesNotContain("example.com", Read(Telemetry.FileName));
        Assert.Contains("\"unknown\"", Read(Telemetry.FileName));
    }

    [Fact]
    public void A_run_without_a_model_has_no_tokens_and_the_command_refuses()
    {
        using var noModel = new UsageTests("no-llm");

        var output = new StringWriter();
        var error = new StringWriter();
        var code = Application.Run(["usage", noModel._run.Path, "--source", noModel.Source("print.json", PrintOutput)], new ProcessRunner(), output, error);

        Assert.Equal(Application.UsageError, code);
        Assert.Contains("--no-llm", error.ToString());
        Assert.Contains("\"total\": 0", noModel.Read("results.json"));
    }

    [Fact]
    public void A_folder_that_is_not_an_audit_and_a_missing_source_are_usage_errors()
    {
        var empty = new StringWriter();
        var error = new StringWriter();
        Assert.Equal(Application.UsageError, Application.Run(["usage", _source.Path, "--source", Source("print.json", PrintOutput)], new ProcessRunner(), empty, error));
        Assert.Contains("not the output of an audit", error.ToString());
        Assert.Equal(Application.UsageError, Usage().Code);
        Assert.Equal(Application.UsageError, Usage("--source", Path.Combine(_source.Path, "missing.json")).Code);
    }

    [Fact]
    public void The_help_of_the_command_says_what_it_reads()
    {
        var output = new StringWriter();

        var code = Application.Run(["usage", "--help"], new ProcessRunner(), output, new StringWriter());

        Assert.Equal(Application.Completed, code);
        Assert.Contains("Only the numbers are read", output.ToString());
    }

    private static JsonElement Metric(JsonDocument document, string name) =>
        document.RootElement.GetProperty("resourceMetrics")[0].GetProperty("scopeMetrics")[0].GetProperty("metrics").EnumerateArray()
            .Single(m => m.GetProperty("name").GetString() == name);

    private static string Attribute(JsonElement point, string key) =>
        point.GetProperty("attributes").EnumerateArray().Single(a => a.GetProperty("key").GetString() == key)
            .GetProperty("value").GetProperty("stringValue").GetString()!;

    private static IReadOnlyList<string> Schema(string results)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "results.schema.json")));
        using var value = JsonDocument.Parse(results);
        return SchemaValidator.Validate(schema.RootElement, value.RootElement);
    }
}
