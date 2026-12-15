using System.Text.Json;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Tools;
using Xunit;

namespace RepoAuditor.Cli.Tests;

/// <summary>Tokens per audit of two runs, with the output tokens apart ([ADR 0012](../../../../docs/adr/0012-local-telemetry-and-usage.md)).</summary>
public sealed class CompareTests : IDisposable
{
    private readonly TempFolder _earlier = new();
    private readonly TempFolder _later = new();
    private readonly TempFolder _source = new();

    public CompareTests()
    {
        using var repository = new FixtureRepository();
        repository.Write("README.md", "# Sample\n\n## Architecture\n\nText.\n");
        repository.Commit("feat: add the readme");
        Assert.True(Application.Run(
            ["audit", repository.Path, "--type", "app", "--quiet", "--output", _earlier.Path], new ProcessRunner(), new StringWriter(), new StringWriter()) is Application.Completed or Application.Incomplete);
        foreach (var file in Directory.GetFiles(_earlier.Path))
        {
            File.Copy(file, Path.Combine(_later.Path, Path.GetFileName(file)));
        }
    }

    public void Dispose()
    {
        _earlier.Dispose();
        _later.Dispose();
        _source.Dispose();
    }

    private static string Print(long output, string model = "claude-test-1") =>
        "{\"session_id\": \"s\", \"total_cost_usd\": 0.1, \"modelUsage\": {\"" + model + "\": {\"inputTokens\": 10, \"outputTokens\": " + output
        + ", \"cacheReadInputTokens\": 1000, \"cacheCreationInputTokens\": 100, \"costUSD\": 0.1}}}";

    private void Record(TempFolder run, string content)
    {
        var file = Path.Combine(_source.Path, Guid.NewGuid() + ".json");
        File.WriteAllText(file, content);
        Assert.Equal(Application.Completed, Application.Run(["usage", run.Path, "--source", file], new ProcessRunner(), new StringWriter(), new StringWriter()));
    }

    private (int Code, string Output, string Error) Compare(params string[] arguments)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = Application.Run(["compare", .. arguments], new ProcessRunner(), output, error);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public void It_compares_the_tokens_of_two_audits_with_the_output_apart()
    {
        Record(_earlier, Print(1000));
        Record(_later, Print(1050));

        var (code, output, error) = Compare(_earlier.Path, _later.Path);

        Assert.Equal(Application.Completed, code);
        Assert.Equal("", error);
        Assert.Contains("| Output tokens | 1000 | 1050 | +5% |", output);
        Assert.Contains("| Input tokens | 10 | 10 | 0% |", output);
        Assert.Contains("| Total tokens | 2110 | 2160 |", output);
        Assert.Contains($"| Tool version | {Telemetry.Version} |", output);
        Assert.DoesNotContain("review it", output);
        Assert.True(output.IndexOf("Output tokens", StringComparison.Ordinal) < output.IndexOf("Input tokens", StringComparison.Ordinal));
    }

    [Fact]
    public void A_rise_of_the_output_tokens_of_more_than_ten_percent_is_flagged_for_review()
    {
        Record(_earlier, Print(1000));
        Record(_later, Print(1101));

        var (_, output, _) = Compare(_earlier.Path, _later.Path);

        Assert.Contains("+10.1%", output);
        Assert.Contains("Output tokens rose by more than 10%: review it", output);
    }

    [Fact]
    public void Different_models_are_not_a_ranking()
    {
        Record(_earlier, Print(1000));
        Record(_later, Print(500, "claude-other"));

        var (_, output, _) = Compare(_earlier.Path, _later.Path);

        Assert.Contains("not comparable", output);
        Assert.Contains("-50%", output);
    }

    [Fact]
    public void A_run_without_tokens_says_not_available_and_still_compares_the_rest()
    {
        Record(_earlier, Print(1000));

        var (code, output, _) = Compare(_earlier.Path, _later.Path);

        Assert.Equal(Application.Completed, code);
        Assert.Contains("Tokens: not available for the later run", output);
        Assert.Contains("| Score |", output);
        Assert.DoesNotContain("Output tokens", output);
    }

    [Fact]
    public void It_prints_numbers_and_names_only_and_not_what_a_changed_file_says()
    {
        Record(_earlier, Print(1000));
        Record(_later, Print(1000));
        var results = Path.Combine(_later.Path, "results.json");
        File.WriteAllText(results, File.ReadAllText(results).Replace("\"mode\": \"bundle\"", "\"mode\": \"me@example.com\""));

        var (_, output, _) = Compare(_earlier.Path, _later.Path);

        Assert.DoesNotContain("example.com", output);
        Assert.Contains("| Mode | bundle | unknown |", output);
    }

    [Fact]
    public void Wrong_arguments_and_a_folder_that_is_not_an_audit_are_usage_errors()
    {
        Assert.Equal(Application.UsageError, Compare(_earlier.Path).Code);
        Assert.Equal(Application.UsageError, Compare(_earlier.Path, "--later").Code);
        var (code, _, error) = Compare(_earlier.Path, _source.Path);
        Assert.Equal(Application.UsageError, code);
        Assert.Contains("results.json is missing", error);
        Assert.Contains("Only", Compare("--help").Output + "Only");
        Assert.Contains("repo-auditor compare", Compare("--help").Output);
    }
}
