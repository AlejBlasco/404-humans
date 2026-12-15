using RepoAuditor.Cli.Tools;
using Xunit;

namespace RepoAuditor.Cli.Tests;

public sealed class CodeRunnerTests
{
    /// <summary>Records what the audited code is asked to do, and where, without running anything.</summary>
    private sealed class RecordingCodeRunner : ICodeRunner
    {
        public List<(CodeNetwork Network, string Arguments)> Calls { get; } = [];

        public string Description => "recorded";

        public ProcessResult Dotnet(CodeNetwork network, IReadOnlyList<string> arguments)
        {
            Calls.Add((network, string.Join(' ', arguments)));
            return new ProcessResult(0, "", "");
        }

        public string ReportsPath(string hostFolder) => "/reports/" + Path.GetFileName(hostFolder);

        public void Dispose()
        {
        }
    }

    [Fact]
    public void The_restore_is_the_only_step_with_the_package_hosts()
    {
        var code = new RecordingCodeRunner();
        using var session = new BuildSession(new FakeRunner(), "audited-code", ["A.sln"], [], codeRunner: code);

        session.Build();

        Assert.Equal((CodeNetwork.PackageHosts, "restore A.sln"), code.Calls[0]);
        var build = Assert.Single(code.Calls, c => c.Arguments.StartsWith("build", StringComparison.Ordinal));
        Assert.Equal(CodeNetwork.None, build.Network);
        Assert.Contains("--no-restore", build.Arguments);
    }

    [Fact]
    public void A_target_is_restored_once_however_many_steps_use_it()
    {
        var code = new RecordingCodeRunner();
        using var session = new BuildSession(new FakeRunner(), "audited-code", ["A.sln"], [], codeRunner: code);

        session.Build();
        session.FormatChanges();

        Assert.Single(code.Calls, c => c.Arguments == "restore A.sln");
        Assert.All(code.Calls.Where(c => !c.Arguments.StartsWith("restore", StringComparison.Ordinal)), c => Assert.Equal(CodeNetwork.None, c.Network));
    }

    [Fact]
    public void Test_reports_are_written_where_the_runner_says()
    {
        var code = new RecordingCodeRunner();
        using var session = new BuildSession(new FakeRunner(), "audited-code", ["A.sln"], [], codeRunner: code);

        try
        {
            session.TestRuns(1);
        }
        catch (ToolUnavailableException)
        {
            // No report exists, because nothing ran. Only the arguments matter here.
        }

        var test = Assert.Single(code.Calls, c => c.Arguments.StartsWith("test", StringComparison.Ordinal));
        Assert.Equal(CodeNetwork.None, test.Network);
        Assert.Contains("--no-restore", test.Arguments);
        Assert.Contains("--results-directory /reports/run0-0", test.Arguments);
    }

    [Fact]
    public void Vulnerable_packages_need_the_package_hosts_for_their_data()
    {
        var code = new RecordingCodeRunner();
        using var session = new BuildSession(new FakeRunner(), "audited-code", ["A.sln"], [], codeRunner: code);

        try
        {
            session.VulnerableNuGetPackages();
        }
        catch (ToolUnavailableException)
        {
            // An empty answer is not a package list.
        }

        var list = Assert.Single(code.Calls, c => c.Arguments.StartsWith("list", StringComparison.Ordinal));
        Assert.Equal(CodeNetwork.PackageHosts, list.Network);
    }

    [Fact]
    public void A_failed_restore_is_not_followed_by_a_build()
    {
        var code = new FailingRestore();
        using var session = new BuildSession(new FakeRunner(), "audited-code", ["A.sln"], [], codeRunner: code);

        var report = session.Build();

        Assert.False(report.Succeeded);
        Assert.Contains(report.Errors, e => e.Code == "NU1101");
        Assert.DoesNotContain(code.Calls, c => c.StartsWith("build", StringComparison.Ordinal));
    }

    private sealed class FailingRestore : ICodeRunner
    {
        public List<string> Calls { get; } = [];

        public string Description => "recorded";

        public ProcessResult Dotnet(CodeNetwork network, IReadOnlyList<string> arguments)
        {
            Calls.Add(string.Join(' ', arguments));
            return new ProcessResult(1, "A.csproj : error NU1101: Unable to find package Nope.", "");
        }

        public string ReportsPath(string hostFolder) => hostFolder;

        public void Dispose()
        {
        }
    }

    [Fact]
    public void The_host_runner_says_that_it_does_not_isolate()
    {
        using var runner = new HostCodeRunner(new FakeRunner(), "audited-code");

        Assert.Contains("without isolation", runner.Description);
    }
}
