using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

/// <summary>These tests build small seeded projects with the real .NET SDK. They need the package feed.</summary>
public class ExecutionCheckTests
{
    private static string Project(string items = "", string properties = "") => $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <Nullable>enable</Nullable>
            {properties}
          </PropertyGroup>
          <ItemGroup>
            {items}
          </ItemGroup>
        </Project>

        """;

    private static string TestProject() => Project(
        """
        <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
        <PackageReference Include="xunit" Version="2.9.3" />
        <PackageReference Include="xunit.runner.visualstudio" Version="3.1.4" />
        """);

    private static string Test(string body) => $$"""
        using Xunit;

        public class SampleTests
        {
            [Fact]
            public void Sample()
            {
                {{body}}
            }
        }

        """;

    private static Dictionary<string, CheckOutcome> Audit(string[] ids, params (string File, string Content)[] files)
    {
        using var folder = new TempFolder();
        var clone = Path.Combine(folder.Path, "audited-code");
        Directory.CreateDirectory(clone);
        foreach (var (file, content) in files)
        {
            folder.Write(Path.Combine("audited-code", file), content);
        }

        var snapshot = new RepositorySnapshot(clone, files.Select(f => f.File));
        var targets = files.Select(f => f.File).Where(f => f.EndsWith(".csproj", StringComparison.Ordinal)).ToList();
        var processes = new ProcessRunner();
        var context = Fixtures.Context(
            snapshot, processes, clone, build: signals => new BuildSession(processes, clone, targets, signals));
        var checks = CheckRegistry.ScriptChecks(context);
        return ids.ToDictionary(id => id, id => checks.Single(c => c.Id == id).Run(snapshot, Fixtures.Definition(id), "app"));
    }

    private static string Describe(CheckOutcome outcome) =>
        $"{outcome.Result}: {outcome.Reason} {string.Join("; ", outcome.Evidence.Select(e => $"{e.Location} {e.Detail}"))}";

    private static void Expect(CheckResult expected, CheckOutcome outcome) => Assert.True(outcome.Result == expected, Describe(outcome));

    [Fact]
    public void Clean_code_passes()
    {
        var outcomes = Audit(
            ["COD-1", "COD-2", "TST-1", "TST-4", "SEC-3", "DOC-2"],
            ("README.md", "# Sample\n"),
            ("Sample.Tests.csproj", TestProject()),
            ("SampleTests.cs", Test("Assert.True(true);")));

        Expect(CheckResult.Pass, outcomes["COD-1"]);
        Expect(CheckResult.Pass, outcomes["COD-2"]);
        Expect(CheckResult.Pass, outcomes["TST-1"]);
        Expect(CheckResult.Pass, outcomes["TST-4"]);
        Expect(CheckResult.Pass, outcomes["SEC-3"]);
        Expect(CheckResult.NotVerified, outcomes["DOC-2"]);
    }

    [Fact]
    public void A_warning_a_format_change_and_a_vulnerable_package_fail()
    {
        var outcomes = Audit(
            ["COD-1", "COD-2", "SEC-3", "TST-1"],
            ("Sample.csproj", Project("""<PackageReference Include="Newtonsoft.Json" Version="12.0.1" />""")),
            ("Sample.cs", "public class Sample\n{\n        public void Run()   { int unused = 1; }\n}\n"));

        Expect(CheckResult.Fail, outcomes["COD-1"]);
        Assert.Contains(outcomes["COD-1"].Evidence, e => e.Location == "Sample.cs:3" && e.Detail == "warning CS0219");
        Expect(CheckResult.Fail, outcomes["COD-2"]);
        Assert.Contains(outcomes["COD-2"].Evidence, e => e.Location == "Sample.cs:3");
        Expect(CheckResult.Fail, outcomes["SEC-3"]);
        Assert.Contains(outcomes["SEC-3"].Evidence, e => e.Detail.StartsWith("Newtonsoft.Json 12.0.1", StringComparison.Ordinal));
        // There is no test project.
        Expect(CheckResult.Fail, outcomes["TST-1"]);
    }

    [Fact]
    public void DOC2_says_when_there_is_nothing_to_build()
    {
        var outcome = Audit(["DOC-2"], ("README.md", "# Sample\n"))["DOC-2"];

        Expect(CheckResult.NotVerified, outcome);
        Assert.Equal("Cited paths exist. No .NET solution or project was found to restore or build. The rest needs a model.", outcome.Reason);
    }

    [Fact]
    public void Code_that_does_not_build_fails()
    {
        var outcomes = Audit(
            ["COD-1", "TST-1", "DOC-2"],
            ("README.md", "# Sample\n"),
            ("Sample.Tests.csproj", TestProject()),
            ("SampleTests.cs", Test("undefined();")));

        Expect(CheckResult.Fail, outcomes["COD-1"]);
        Expect(CheckResult.Fail, outcomes["TST-1"]);
        Expect(CheckResult.Fail, outcomes["DOC-2"]);
    }

    [Fact]
    public void A_failing_test_fails_TST1_and_is_stable()
    {
        var outcomes = Audit(
            ["TST-1", "TST-4"],
            ("Sample.Tests.csproj", TestProject()),
            ("SampleTests.cs", Test("Assert.Equal(1, 2);")));

        Expect(CheckResult.Fail, outcomes["TST-1"]);
        Assert.Equal("SampleTests.Sample", Assert.Single(outcomes["TST-1"].Evidence).Location);
        Expect(CheckResult.Pass, outcomes["TST-4"]);
    }

    [Fact]
    public void An_unstable_test_fails_TST4()
    {
        using var folder = new TempFolder();
        var marker = Path.Combine(folder.Path, "marker").Replace('\\', '/');

        var outcomes = Audit(
            ["TST-4"],
            ("Sample.Tests.csproj", TestProject()),
            ("SampleTests.cs", Test($"var seen = System.IO.File.Exists(\"{marker}\"); System.IO.File.WriteAllText(\"{marker}\", \"x\"); Assert.False(seen);")));

        Expect(CheckResult.Fail, outcomes["TST-4"]);
        Assert.Equal("Passed / Failed / Failed", Assert.Single(outcomes["TST-4"].Evidence).Detail);
    }

    [Fact]
    public void A_test_that_needs_a_missing_service_is_not_verified()
    {
        var exception = Assert.Throws<ToolUnavailableException>(() => Audit(
            ["TST-1"],
            ("Sample.Tests.csproj", TestProject()),
            ("SampleTests.cs", Test("throw new System.Exception(\"Docker is either not running or misconfigured\");"))));

        Assert.Contains("need a service", exception.Message);
    }

    [Theory]
    [InlineData("COD-1")]
    [InlineData("COD-2")]
    [InlineData("TST-1")]
    [InlineData("TST-4")]
    [InlineData("SEC-3")]
    [InlineData("DOC-2")]
    public void Without_permission_nothing_is_built(string id)
    {
        using var folder = new TempFolder();
        folder.Write("README.md", "# Sample\n");
        var snapshot = new RepositorySnapshot(folder.Path, ["README.md"]);
        var runner = new FakeRunner();
        var context = Fixtures.Context(snapshot, runner);

        var outcome = CheckRegistry.ScriptChecks(context).Single(c => c.Id == id).Run(snapshot, Fixtures.Definition(id), "app");

        Assert.Equal(CheckResult.NotVerified, outcome.Result);
        Assert.Contains("--allow-code-execution", outcome.Reason);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public void A_machine_without_the_SDK_is_not_a_finding()
    {
        var runner = new FakeRunner((_, _) => new ProcessResult(1, "A compatible .NET SDK was not found.", ""));
        var session = new BuildSession(runner, "audited-code", ["A.sln"], Fixtures.Checklist.Execution.EnvironmentSignals);

        Assert.Throws<ToolUnavailableException>(() => session.Build());
    }
}
