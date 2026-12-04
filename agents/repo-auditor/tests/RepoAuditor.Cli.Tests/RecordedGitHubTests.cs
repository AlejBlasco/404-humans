using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

/// <summary>
/// GitHub answers recorded on 2026-12-04 from public data of the maintainer's repositories, trimmed to a
/// few fields. They guard the property names that the checks read.
/// </summary>
public class RecordedGitHubTests
{
    private static string Recorded(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Recorded", name + ".json"));

    private static CheckOutcome Run(string id, IProcessRunner runner, string clone = ".", params string[] files)
    {
        var snapshot = new RepositorySnapshot(clone, files);
        var context = Fixtures.Context(snapshot, runner, clone, clone, gitHub: new GitHubRepository("AlejBlasco", "404-humans"));
        return CheckRegistry.ScriptChecks(context).Single(c => c.Id == id).Run(snapshot, Fixtures.Definition(id), "app");
    }

    private static FakeRunner GitHub() => new((_, arguments) =>
    {
        var url = arguments[^1];
        var name = url.Contains("/runs?", StringComparison.Ordinal) ? "runs"
            : url.Contains("/actions/workflows?", StringComparison.Ordinal) ? "workflows"
            : "repository";
        return new ProcessResult(0, Recorded(name), "");
    });

    [Fact]
    public void CI2_reads_a_recorded_green_run() =>
        Assert.Equal(CheckResult.Pass, Run("CI-2", GitHub(), ".", ".github/workflows/ci.yml").Result);

    [Fact]
    public void DOC5_reads_recorded_repository_data()
    {
        var outcome = Run("DOC-5", GitHub());

        Assert.Equal(["no license", "no topics"], outcome.Evidence.Select(e => e.Detail));
    }

    [Theory]
    [InlineData("GIT-2", "releases")]
    [InlineData("GIT-3", "pulls")]
    public void History_checks_read_recorded_answers(string id, string recorded)
    {
        using var repository = new FixtureRepository();
        repository.Commit("fix: totals");
        repository.Git("tag", "v1.0.0");
        var real = new ProcessRunner();
        var runner = new Delegating((tool, arguments, folder) =>
            tool == "gh" ? new ProcessResult(0, Recorded(recorded), "") : real.Run(tool, arguments, folder));

        Assert.Equal(CheckResult.Pass, Run(id, runner, repository.Path).Result);
    }

    private sealed class Delegating(Func<string, IReadOnlyList<string>, string?, ProcessResult> run) : IProcessRunner
    {
        public ProcessResult Run(string tool, IReadOnlyList<string> arguments, string? workingDirectory = null) =>
            run(tool, arguments, workingDirectory);
    }
}
