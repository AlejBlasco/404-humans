using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Tools;
using Xunit;

namespace RepoAuditor.Cli.Tests;

public sealed class ContainerCodeRunnerTests
{
    private static IsolationSettings Settings => Fixtures.Checklist.Execution.Isolation;

    [Fact]
    public void The_checklist_pins_the_image_and_names_the_package_hosts()
    {
        Assert.Matches(@"@sha256:[0-9a-f]{64}$", Settings.Image);
        Assert.Contains("api.nuget.org", Settings.PackageHosts);
        Assert.DoesNotContain(Settings.PackageHosts, h => h.Contains('*') || h.Contains('/'));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void The_engine_is_available_when_docker_answers(int exitCode, bool expected) =>
        Assert.Equal(expected, ContainerCodeRunner.EngineAvailable(new FakeRunner((_, _) => new ProcessResult(exitCode, "", ""))));

    [Fact]
    public void The_engine_is_not_available_when_docker_is_not_installed() =>
        Assert.False(ContainerCodeRunner.EngineAvailable(new FakeRunner((_, _) => throw new ToolUnavailableException("docker"))));

    [Fact]
    public void A_step_without_network_has_no_network_and_receives_nothing_of_this_machine()
    {
        var runner = new FakeRunner();
        using var code = new ContainerCodeRunner(runner, Settings, "C:/work/audited-code", "C:/work/packages", "C:/work/reports");

        code.Dotnet(CodeNetwork.None, ["build", "A.sln"]);

        // On Linux the user of this machine is read first, which is not a container.
        var call = Assert.Single(runner.Calls, c => c.StartsWith("docker run", StringComparison.Ordinal));
        Assert.StartsWith("docker run --rm --name repo-auditor-run-", call);
        Assert.Contains("--network none", call);
        Assert.Contains("--cap-drop ALL", call);
        Assert.Contains("--security-opt no-new-privileges", call);
        Assert.Contains("--memory 2g", call);
        Assert.Contains("--pids-limit 512", call);
        Assert.Contains(Settings.Image + " dotnet build A.sln", call);
        Assert.DoesNotContain("docker.sock", call);
        Assert.DoesNotContain("PROXY", call);

        // Only three folders are mounted: the copy, the packages and the reports.
        Assert.Equal(3, call.Split(' ').Count(a => a == "-v"));
    }

    [Fact]
    public void Test_reports_are_read_from_the_folder_that_is_mounted()
    {
        using var code = new ContainerCodeRunner(new FakeRunner(), Settings, "C:/work/audited-code", "C:/work/packages", Path.Combine("C:/work", "reports"));

        Assert.Equal("/results/run0-0", code.ReportsPath(Path.Combine("C:/work", "reports", "run0-0")));
    }

    [Theory]
    [InlineData(125)]
    [InlineData(126)]
    [InlineData(127)]
    [InlineData(137)]
    public void A_failure_of_the_engine_or_of_the_limits_is_not_a_result_of_the_code(int exitCode)
    {
        var runner = new FakeRunner((_, _) => new ProcessResult(exitCode, "", "something went wrong"));
        using var code = new ContainerCodeRunner(runner, Settings, "C:/work/audited-code", "C:/work/packages", "C:/work/reports");

        Assert.Throws<ToolUnavailableException>(() => code.Dotnet(CodeNetwork.None, ["build", "A.sln"]));
    }

    [Fact]
    public void A_build_that_fails_is_a_result_of_the_code()
    {
        var runner = new FakeRunner((_, _) => new ProcessResult(1, "A.cs(1,1): error CS1002: ; expected", ""));
        using var code = new ContainerCodeRunner(runner, Settings, "C:/work/audited-code", "C:/work/packages", "C:/work/reports");

        Assert.Equal(1, code.Dotnet(CodeNetwork.None, ["build", "A.sln"]).ExitCode);
    }

    [Fact]
    public void A_step_that_times_out_removes_its_container()
    {
        var runner = new FakeRunner((tool, arguments) => arguments[0] == "run" ? throw new ToolUnavailableException("'docker' did not finish within 30 minutes.") : null);
        using var code = new ContainerCodeRunner(runner, Settings, "C:/work/audited-code", "C:/work/packages", "C:/work/reports");

        Assert.Throws<ToolUnavailableException>(() => code.Dotnet(CodeNetwork.None, ["test", "A.sln"]));

        Assert.Contains(runner.Calls, c => c.StartsWith("docker rm --force repo-auditor-run-", StringComparison.Ordinal));
    }
}
