using RepoAuditor.Cli.Checks;

namespace RepoAuditor.Cli.Tests;

public class PipelineCheckTests
{
    private const string File = ".github/workflows/ci.yml";

    private const string BuildAndTest = """
        on:
          pull_request:
        jobs:
          build:
            runs-on: ubuntu-latest
            steps:
              - uses: actions/checkout@v4
              - run: dotnet build -c Release
              - run: dotnet test --no-build
        """;

    private const string PushOnly = """
        on: push
        jobs:
          build:
            runs-on: ubuntu-latest
            steps:
              - run: dotnet test
        """;

    [Theory]
    [InlineData(BuildAndTest)]
    [InlineData("on: pull_request\njobs: {}\n")]
    [InlineData("on: [push, pull_request]\njobs: {}\n")]
    public void CI1_passes_with_a_pull_request_workflow(string workflow) =>
        Assert.Equal(CheckResult.Pass, Fixtures.Run("CI-1", (File, workflow)).Result);

    [Fact]
    public void CI1_fails_when_workflows_run_only_on_push() =>
        Assert.Equal(CheckResult.Fail, Fixtures.Run("CI-1", (File, PushOnly)).Result);

    [Fact]
    public void CI1_is_not_verified_when_a_workflow_cannot_be_read() =>
        Assert.Equal(CheckResult.NotVerified, Fixtures.Run("CI-1", (File, "on: [pull_request\n")).Result);

    [Fact]
    public void CI3_passes_when_pull_requests_build_and_test() =>
        Assert.Equal(CheckResult.Pass, Fixtures.Run("CI-3", (File, BuildAndTest)).Result);

    [Theory]
    [InlineData(PushOnly)]
    [InlineData("on: pull_request\njobs:\n  a:\n    steps:\n      - run: dotnet build\n")]
    [InlineData("on: pull_request\njobs:\n  a:\n    steps:\n      - run: dotnet test --no-build\n")]
    [InlineData("on: pull_request\njobs:\n  a:\n    steps:\n      - name: dotnet test\n        run: |\n          # dotnet test\n          echo skipped\n")]
    public void CI3_fails_when_pull_requests_do_not_build_and_test(string workflow) =>
        Assert.Equal(CheckResult.Fail, Fixtures.Run("CI-3", (File, workflow)).Result);

    [Fact]
    public void CI3_is_not_verified_when_steps_live_in_a_called_workflow() => Assert.Equal(
        CheckResult.NotVerified,
        Fixtures.Run("CI-3", (File, "on: pull_request\njobs:\n  a:\n    uses: o/r/.github/workflows/b.yml@v1\n")).Result);

    [Fact]
    public void CI3_accepts_link_validation_in_documentation_repositories() => Assert.Equal(
        CheckResult.Pass,
        Fixtures.RunAs("kit-docs", "CI-3", (File, "on: pull_request\njobs:\n  a:\n    steps:\n      - uses: lycheeverse/lychee-action@v2\n")).Result);

    [Fact]
    public void CI3_fails_in_documentation_repositories_without_validation() => Assert.Equal(
        CheckResult.Fail,
        Fixtures.RunAs("kit-docs", "CI-3", (File, "on: pull_request\njobs:\n  a:\n    steps:\n      - run: echo ok\n")).Result);

    [Theory]
    [InlineData(".github/dependabot.yml", "version: 2\n")]
    [InlineData(File, "on: push\njobs:\n  a:\n    steps:\n      - uses: github/codeql-action/init@v3\n")]
    public void CI4_passes_with_automatic_analysis(string file, string content) =>
        Assert.Equal(CheckResult.Pass, Fixtures.Run("CI-4", (file, content)).Result);

    [Fact]
    public void CI4_fails_without_it() => Assert.Equal(CheckResult.Fail, Fixtures.Run("CI-4", (File, BuildAndTest)).Result);

    [Theory]
    [InlineData("kit-docs", true)]
    [InlineData("app", false)]
    public void CI3_names_the_declaration_only_where_it_applies(string type, bool mentioned)
    {
        var outcome = Fixtures.RunAs(type, "CI-3", (File, "on: pull_request\njobs:\n  a:\n    steps:\n      - run: echo ok\n"));

        Assert.Equal(CheckResult.Fail, outcome.Result);
        Assert.Equal(mentioned, Assert.Single(outcome.Evidence).Detail.Contains("validationScripts"));
    }
}
