using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

public class ProgressTests
{
    [Fact]
    public void Each_step_has_its_number_the_total_and_the_elapsed_time()
    {
        var writer = new StringWriter();
        var time = TimeSpan.Zero;
        using (var progress = new ProgressReporter(writer, () => time, Timeout.InfiniteTimeSpan))
        {
            progress.Plan(2);
            progress.Step("cloning the repository");
            time = TimeSpan.FromSeconds(75);
            progress.Step("check TST-4");
            progress.Detail("test run 2/3");
            time = TimeSpan.FromMinutes(61);
            progress.Refresh();
        }

        var lines = Lines(writer);
        Assert.Equal(
            ["[1/2] cloning the repository  01:15", "[2/2] check TST-4  01:15", "[2/2] check TST-4: test run 2/3  61:00"],
            lines);
    }

    [Fact]
    public void The_elapsed_time_moves_while_a_step_runs()
    {
        var writer = new StringWriter();
        var time = TimeSpan.Zero;
        using var progress = new ProgressReporter(writer, () => time, Timeout.InfiniteTimeSpan);
        progress.Plan(1);
        progress.Step("check TST-1");

        time = TimeSpan.FromSeconds(9);
        progress.Refresh();

        Assert.EndsWith("\r[1/1] check TST-1  00:09", writer.ToString());
    }

    [Theory]
    [InlineData(false, false, null, true)]
    [InlineData(true, false, null, false)]
    [InlineData(false, true, null, false)]
    [InlineData(false, false, "CI", false)]
    [InlineData(false, false, "CLAUDECODE", false)]
    [InlineData(false, false, "AI_AGENT", false)]
    public void Only_a_person_at_a_terminal_is_interactive(bool output, bool error, string? variable, bool expected) =>
        Assert.Equal(expected, ProgressReporter.IsInteractive(output, error, name => name == variable ? "1" : null));

    [Fact]
    public void An_audit_counts_the_clone_every_script_check_and_the_report()
    {
        var (_, output, error) = Audit(interactive: true);

        var lines = Lines(new StringWriter(new System.Text.StringBuilder(error)));
        var total = lines.Count;
        Assert.StartsWith($"[1/{total}] cloning the repository", lines[0]);
        Assert.Contains(lines, l => l.Contains("check SEC-1", StringComparison.Ordinal));
        Assert.StartsWith($"[{total}/{total}] preparing the report", lines[^1]);
        Assert.EndsWith(Environment.NewLine, error);
        Assert.DoesNotContain("check", output);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Otherwise_nothing_is_written_to_the_error_stream(bool interactive, bool quiet)
    {
        var (_, _, error) = Audit(interactive, quiet);

        Assert.Empty(error);
    }

    [Fact]
    public void Progress_changes_neither_the_output_nor_the_report()
    {
        using var repository = new FixtureRepository();
        repository.Write("README.md", "# Sample\n");
        repository.Commit();
        using var folder = new TempFolder();

        (string Output, string Report, string Results) Run(bool interactive)
        {
            var output = new StringWriter();
            Application.Run(
                ["audit", repository.Path, "--type", "kit-docs", "--no-llm", "--output", folder.Path],
                new ProcessRunner(), output, new StringWriter(), interactive);
            // The time, the duration and the identifier differ between any two runs.
            var results = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(folder.Path, "results.json")))!.AsObject();
            results.Remove("startedAtUtc");
            results.Remove("durationSeconds");
            results.Remove("runId");
            var report = string.Join('\n', File.ReadAllLines(Path.Combine(folder.Path, "report.md"))
                .Where(l => !l.Contains("Duration", StringComparison.OrdinalIgnoreCase) && !l.Contains("Started", StringComparison.OrdinalIgnoreCase)));
            return (output.ToString(), report, results.ToJsonString());
        }

        Assert.Equal(Run(false), Run(true));
    }

    [Fact]
    public void Test_runs_and_the_build_are_announced()
    {
        var details = new List<string>();
        var session = new BuildSession(new FakeRunner(), "audited-code", ["A.sln"], [], details.Add, 3);

        session.Build();
        session.TestRuns(1);
        session.TestRuns(3);

        Assert.Equal(["build", "test run 1/3", "test run 2/3", "test run 3/3"], details);
    }

    [Fact]
    public void A_build_or_test_run_that_did_not_finish_is_not_started_again()
    {
        var runner = new FakeRunner((_, _) => throw new ToolUnavailableException("'dotnet' did not finish within 30 minutes."));
        var session = new BuildSession(runner, "audited-code", ["A.sln"], []);

        Assert.Throws<ToolUnavailableException>(() => session.Build());
        var build = Assert.Throws<ToolUnavailableException>(() => session.Build());
        Assert.Throws<ToolUnavailableException>(() => session.TestRuns(1));
        var tests = Assert.Throws<ToolUnavailableException>(() => session.TestRuns(3));

        Assert.Contains("did not finish", build.Message);
        Assert.Contains("did not finish", tests.Message);
        Assert.Equal(2, runner.Calls.Count);
    }

    // The alias runs in the shell that comes with git, so it behaves the same on every system.
    [Theory]
    [InlineData("!sleep 20")]
    [InlineData("!sleep 20 &")]
    public void A_process_over_the_time_limit_is_unavailable(string alias)
    {
        var runner = new ProcessRunner(TimeSpan.FromSeconds(3));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        var exception = Assert.Throws<ToolUnavailableException>(() => runner.Run("git", ["-c", $"alias.wait={alias}", "wait"]));

        Assert.Contains("'git' did not finish within 0.05 minutes", exception.Message);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), clock.Elapsed.ToString());
    }

    [Fact]
    public void A_check_whose_process_runs_out_of_time_is_not_verified_with_the_reason()
    {
        var slow = new ProcessRunner(TimeSpan.FromSeconds(1));
        var runner = new AuditRunner(
            Fixtures.Checklist,
            _ => [new SlowCheck(() => slow.Run("git", ["-c", "alias.wait=!sleep 10", "wait"]))],
            new FakeRunner((_, arguments) => new ProcessResult(0, arguments.Contains("rev-parse") ? new string('0', 40) : "", "")));

        var report = runner.Run(new AuditOptions("https://example.com/r.git", "app", null, null, null, false, NoModel: true))
            .Results.Checks.Single(c => c.Id == "CI-1");

        Assert.Equal(CheckResult.NotVerified, report.Result);
        Assert.Contains("did not finish within", report.Reason);
    }

    [Fact]
    public void A_container_that_runs_out_of_time_is_removed()
    {
        var runner = new FakeRunner((tool, arguments) => (tool, arguments[0]) switch
        {
            ("gitleaks", _) => throw new ToolUnavailableException("missing"),
            ("docker", "run") => throw new ToolUnavailableException("'docker' did not finish within 30 minutes."),
            _ => null,
        });
        using var workspace = new TempFolder();

        var exception = Assert.Throws<ToolUnavailableException>(() => new GitleaksClient(runner).Scan("mirror", workspace.Path, "image"));

        Assert.Contains("did not finish", exception.Message);
        Assert.StartsWith("docker rm --force repo-auditor-", runner.Calls[^1]);
    }

    /// <summary>The last text of every line, as a terminal shows it.</summary>
    private static List<string> Lines(StringWriter writer) =>
        writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.TrimEnd('\r').Split('\r')[^1].TrimEnd())
            .ToList();

    private static (int Code, string Output, string Error) Audit(bool interactive, bool quiet = false)
    {
        using var repository = new FixtureRepository();
        repository.Write("README.md", "# Sample\n");
        repository.Commit();
        using var folder = new TempFolder();
        var output = new StringWriter();
        var error = new StringWriter();
        string[] arguments = ["audit", repository.Path, "--type", "kit-docs", "--no-llm", "--output", folder.Path];
        var code = Application.Run(quiet ? [.. arguments, "--quiet"] : arguments, new ProcessRunner(), output, error, interactive);
        Assert.True(code != Application.UsageError, error.ToString());
        return (code, output.ToString(), error.ToString());
    }

    private sealed class SlowCheck(Action run) : ICheck
    {
        public string Id => "CI-1";

        public CheckOutcome Run(RepositorySnapshot repository, Checklist.CheckDefinition definition, string repositoryType)
        {
            run();
            return CheckOutcome.NotApplicable();
        }
    }
}
