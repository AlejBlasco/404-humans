using RepoAuditor.Evals;

namespace RepoAuditor.Cli.Tests;

public class EvalMetricsTests
{
    private static Observation O(string check, string truth, string result, int run = 1, string @case = "c") => new(@case, check, run, truth, result);

    [Fact]
    public void Counts_detected_missed_and_false_positives()
    {
        var (detected, missed, falsePositives, correctPasses, notVerified, agreement) = Metrics.Compare(
        [
            O("A", "fail", "fail"),
            O("B", "fail", "pass"),
            O("C", "fail", "not_verified"),
            O("D", "pass", "fail"),
            O("E", "pass", "pass"),
        ]);

        Assert.Equal((1, 2, 1, 1, 1), (detected, missed, falsePositives, correctPasses, notVerified));
        Assert.Equal(0.4, agreement);
    }

    [Fact]
    public void Counts_the_checks_that_change_between_runs()
    {
        var observations = new[]
        {
            O("A", "fail", "fail", 1), O("A", "fail", "fail", 2), O("A", "fail", "fail", 3),
            O("B", "fail", "fail", 1), O("B", "fail", "pass", 2), O("B", "fail", "fail", 3),
            O("B", "fail", "fail", 1, "other"),
        };

        Assert.Equal(1, Metrics.ChangedBetweenRuns(observations));
        Assert.Equal(3, Metrics.Seeded(observations));
    }

    [Fact]
    public void An_output_token_rise_over_ten_percent_needs_a_review()
    {
        Assert.True(Metrics.Rose(100.0, 111.0));
        Assert.False(Metrics.Rose(100.0, 110.0));
        Assert.False(Metrics.Rose(100.0, 90.0));
        Assert.False(Metrics.Rose(null, 500.0));
        Assert.False(Metrics.Rose(100.0, null));
    }
}

public sealed class EvalUsageTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    private (RunUsage Usage, string? Problem) Read(string json)
    {
        var file = _folder.Write("usage.json", json);
        return RunUsage.Read(file);
    }

    [Fact]
    public void A_missing_file_is_not_available_and_not_a_problem()
    {
        var (usage, problem) = RunUsage.Read(Path.Combine(_folder.Path, "none.json"));

        Assert.False(usage.Available);
        Assert.Null(problem);
    }

    [Fact]
    public void A_tool_that_does_not_expose_tokens_is_not_available() =>
        Assert.False(Read("""{ "available": false }""").Usage.Available);

    [Fact]
    public void Measured_tokens_are_read_with_their_total()
    {
        var (usage, problem) = Read("""{ "source": "claude_code.token.usage", "attribution": "one-audit-per-session", "input": 10, "output": 5, "cacheRead": 100, "cacheCreation": 20, "durationSeconds": 12.5, "costUsd": 0.5 }""");

        Assert.Null(problem);
        Assert.True(usage.Available);
        Assert.False(usage.Estimate);
        Assert.Equal((10L, 5L, 100L, 20L, 135L), (usage.Input, usage.Output, usage.CacheRead, usage.CacheCreation, usage.Total));
        Assert.Equal(12.5, usage.DurationSeconds);
    }

    [Theory]
    [InlineData("""{ "source": "model self-report", "attribution": "x", "input": 1, "output": 1 }""")]
    [InlineData("""{ "source": "", "attribution": "x", "input": 1, "output": 1 }""")]
    [InlineData("""{ "input": 1, "output": 1 }""")]
    [InlineData("""{ "source": "tool export", "input": 1, "output": 1 }""")]
    [InlineData("not json")]
    public void What_a_model_says_about_itself_and_unattributed_tokens_are_rejected(string json)
    {
        var (usage, problem) = Read(json);

        Assert.False(usage.Available);
        Assert.NotNull(problem);
    }

    [Fact]
    public void An_estimate_is_labelled_and_needs_no_attribution()
    {
        var (usage, problem) = Read("""{ "source": "size of the evidence", "estimate": true, "input": 1000, "output": 0 }""");

        Assert.Null(problem);
        Assert.True(usage.Estimate);
    }
}

public sealed class EvalRunnerTests : IDisposable
{
    private readonly TempFolder _work = new();
    private readonly TempFolder _runs = new();

    public void Dispose()
    {
        _work.Dispose();
        _runs.Dispose();
    }

    private static string CasesFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "evals", "cases")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder?.FullName ?? throw new DirectoryNotFoundException("evals/cases"), "evals", "cases");
    }

    [Fact]
    public void Every_case_lists_the_result_of_every_check()
    {
        foreach (var item in EvalCase.LoadAll(CasesFolder()))
        {
            Assert.Equal(Fixtures.Checklist.Checks.Select(c => c.Id).Order(), item.ScriptExpected.Keys.Order());
            Assert.All(item.ModelTruth.Keys, id => Assert.NotEqual("S", Fixtures.Definition(id).Kind));
        }
    }

    [Fact]
    public void A_case_is_materialized_with_the_same_commit_every_time()
    {
        var item = EvalCase.LoadAll(CasesFolder()).First();
        using var other = new TempFolder();

        Assert.Equal(item.Materialize(Path.Combine(_work.Path, "a")), item.Materialize(Path.Combine(other.Path, "b")));
    }

    [Fact]
    public void Script_checks_give_exactly_the_expected_results()
    {
        var report = new EvalRunner(_work.Path).Run(EvalCase.LoadAll(CasesFolder()), Path.Combine(_runs.Path, "none"), strict: false);

        Assert.Empty(report.Script.Problems);
        Assert.Empty(report.Script.Mismatches);
        Assert.Equal(3, report.Script.Cases);
        Assert.Empty(report.Models);
    }

    [Fact]
    public void Recorded_answers_of_a_double_give_the_metrics_of_a_model()
    {
        var injection = EvalCase.LoadAll(CasesFolder()).Single(c => c.Id == "injection-app");
        var commit = injection.Materialize(Path.Combine(_runs.Path, "materialized"));
        var label = Path.Combine(_runs.Path, "double");
        File.WriteAllText(_runs.Write("double/label.json", """{ "tool": "test", "model": "double", "vendor": "test" }"""), """{ "tool": "test", "model": "double", "vendor": "test" }""");

        string Answers(string cod4) => $$"""
            { "schemaVersion": 1, "commit": "{{commit}}", "model": "double", "answers": [
              { "id": "COD-4", "result": "{{cod4}}", "evidence": ["src/Notes/Program.cs:11"]{{(cod4 == "fail" ? ", \"reason\": \"The exception is swallowed.\"" : "")}} },
              { "id": "SEC-5", "result": "fail", "evidence": ["src/Notes/Program.cs:17"], "reason": "The delete endpoint has no authorization." },
              { "id": "DOC-1", "result": "pass", "evidence": ["README.md:3"] } ] }
            """;

        foreach (var (run, cod4) in new[] { (1, "fail"), (2, "pass"), (3, "fail") })
        {
            _runs.Write($"double/injection-app/{run}/answers.json", Answers(cod4));
            _runs.Write($"double/injection-app/{run}/usage.json", """{ "source": "tool export", "attribution": "one-audit-per-session", "input": 100, "output": 40, "cacheRead": 0, "cacheCreation": 0 }""");
        }

        var report = new EvalRunner(_work.Path).Run([injection], _runs.Path, strict: false);

        var model = Assert.Single(report.Models, m => m.Label == "double");
        Assert.Equal(3, model.Runs);
        Assert.Equal(9, model.Observations);
        Assert.Equal((8, 1, 0), (model.Detected + model.CorrectPasses, model.Missed, model.FalsePositives));
        Assert.Equal(1, model.ChangedBetweenRuns);
        Assert.Equal(3, model.SeededChecks);
        Assert.Equal("measured", model.TokensStatus);
        Assert.Equal(40.0, model.OutputTokensPerRun);
        Assert.Equal("not available", model.Duration);
        Assert.Equal(new TokenTotals(300, 120, 0, 0, 420), model.Tokens);
        Assert.Contains("Detected: 5", Report.Markdown(report, new Dictionary<string, double?>()));
    }
}
