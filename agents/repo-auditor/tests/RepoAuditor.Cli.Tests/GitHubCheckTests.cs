using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

public class GitHubCheckTests
{
    private const string Workflow = ".github/workflows/ci.yml";

    private static CheckOutcome Run(string id, Func<string, string> answer, params string[] files)
    {
        var snapshot = new RepositorySnapshot(".", files);
        var runner = new FakeRunner((_, arguments) => new ProcessResult(0, answer(arguments[^1]), ""));
        var context = Fixtures.Context(snapshot, runner, gitHub: new GitHubRepository("owner", "name"));
        return CheckRegistry.ScriptChecks(context).Single(c => c.Id == id).Run(snapshot, Fixtures.Definition(id), "app");
    }

    private static Func<string, string> Runs(string conclusion) => url => url switch
    {
        "repos/owner/name" => """{ "default_branch": "main" }""",
        "repos/owner/name/actions/workflows?per_page=100" => """
            { "workflows": [
              { "id": 1, "path": ".github/workflows/ci.yml", "state": "active" },
              { "id": 2, "path": ".github/workflows/deleted.yml", "state": "active" } ] }
            """,
        "repos/owner/name/actions/workflows/1/runs?branch=main&event=push&status=completed&per_page=1" =>
            conclusion.Length == 0
                ? """{ "workflow_runs": [] }"""
                : $$"""{ "workflow_runs": [ { "id": 10, "conclusion": "{{conclusion}}", "head_sha": "0123456789abcdef" } ] }""",
        _ => throw new InvalidOperationException(url),
    };

    [Fact]
    public void CI2_passes_when_the_latest_run_is_green() =>
        Assert.Equal(CheckResult.Pass, Run("CI-2", Runs("success"), Workflow).Result);

    [Theory]
    [InlineData("failure")]
    [InlineData("cancelled")]
    [InlineData("timed_out")]
    public void CI2_fails_when_it_is_not(string conclusion) =>
        Assert.Equal(CheckResult.Fail, Run("CI-2", Runs(conclusion), Workflow).Result);

    [Fact]
    public void CI2_is_not_verified_without_a_run() =>
        Assert.Equal(CheckResult.NotVerified, Run("CI-2", Runs(""), Workflow).Result);

    [Fact]
    public void DOC5_passes_with_license_description_and_topics() => Assert.Equal(
        CheckResult.Pass,
        Run("DOC-5", _ => """{ "license": { "key": "mit" }, "description": "Orders", "topics": ["dotnet"] }""").Result);

    [Fact]
    public void DOC5_fails_and_names_what_is_missing()
    {
        var outcome = Run("DOC-5", _ => """{ "license": null, "description": null, "topics": [] }""");

        Assert.Equal(CheckResult.Fail, outcome.Result);
        Assert.Equal(["no license", "no description", "no topics"], outcome.Evidence.Select(e => e.Detail));
    }

    [Fact]
    public void An_unreadable_GitHub_is_an_unavailable_tool()
    {
        var snapshot = new RepositorySnapshot(".", []);
        var runner = new FakeRunner((_, _) => new ProcessResult(1, "", "gh: Not Found (HTTP 404)"));
        var context = Fixtures.Context(snapshot, runner, gitHub: new GitHubRepository("owner", "name"));

        Assert.Throws<ToolUnavailableException>(
            () => new RepositoryMetadataCheck(context).Run(snapshot, Fixtures.Definition("DOC-5"), "app"));
    }

    [Theory]
    [InlineData("https://github.com/owner/name", "owner/name")]
    [InlineData("https://github.com/owner/name.git", "owner/name")]
    [InlineData("git@github.com:owner/name.git", "owner/name")]
    [InlineData("ssh://git@github.com/owner/my.repo.git", "owner/my.repo")]
    [InlineData("https://example.com/owner/name", null)]
    [InlineData("https://github.com.example.com/owner/name", null)]
    [InlineData("https://github.com/owner/..", null)]
    [InlineData("https://github.com/owner/name/tree/main", null)]
    public void Recognises_GitHub_repositories(string url, string? expected) =>
        Assert.Equal(expected, GitHubRepository.FromUrl(url)?.ToString());

    [Fact]
    public void CI3_accepts_a_validation_script_declared_by_the_auditor()
    {
        var configuration = AuditorConfiguration.Parse("validationScripts:\n  - repository: Owner/Name\n    command: scripts/check_kit.py\n");
        var workflow = (Workflow, "on: pull_request\njobs:\n  a:\n    steps:\n      - run: python scripts/check_kit.py\n");

        var (outcome, context) = Fixtures.RunWith("kit-docs", "CI-3", configuration, workflow);

        Assert.Equal(CheckResult.Pass, outcome.Result);
        Assert.Contains("scripts/check_kit.py", Assert.Single(context.Observations));
    }

    [Theory]
    [InlineData("kit-docs", "other/name")]
    [InlineData("app", "owner/name")]
    public void CI3_ignores_declarations_for_other_repositories_and_types(string type, string repository)
    {
        var configuration = AuditorConfiguration.Parse($"validationScripts:\n  - repository: {repository}\n    command: scripts/check_kit.py\n");
        var workflow = (Workflow, "on: pull_request\njobs:\n  a:\n    steps:\n      - run: python scripts/check_kit.py\n");

        Assert.Equal(CheckResult.Fail, Fixtures.RunWith(type, "CI-3", configuration, workflow).Outcome.Result);
    }
}
