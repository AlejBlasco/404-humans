using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

public class CommandTests
{
    private static readonly string[] Types = ["app", "desktop", "library-cli", "kit-docs"];

    [Fact]
    public void Parses_the_design_options()
    {
        var options = AuditOptions.Parse(
            ["audit", "repo", "--type", "app", "--no-llm", "--branch", "main", "--config", "c.yaml", "--output", "out", "--allow-code-execution"],
            Types);

        Assert.Equal(new AuditOptions("repo", "app", "main", "c.yaml", "out", true, NoModel: true), options);
    }

    [Fact]
    public void Code_execution_is_off_by_default() =>
        Assert.False(AuditOptions.Parse(["audit", "repo", "--type", "app", "--no-llm"], Types).AllowCodeExecution);

    [Fact]
    public void Running_on_the_host_needs_code_execution_and_is_never_the_default()
    {
        Assert.False(AuditOptions.Parse(["audit", "repo", "--type", "app", "--no-llm", "--allow-code-execution"], Types).UnsafeHostExecution);
        Assert.True(AuditOptions.Parse(["audit", "repo", "--type", "app", "--no-llm", "--allow-code-execution", "--unsafe-host-execution"], Types).UnsafeHostExecution);

        var exception = Assert.Throws<UsageException>(() =>
            AuditOptions.Parse(["audit", "repo", "--type", "app", "--no-llm", "--unsafe-host-execution"], Types));
        Assert.Contains("--allow-code-execution", exception.Message);
    }

    [Theory]
    [InlineData("audit repo --no-llm")]
    [InlineData("audit repo --type web --no-llm")]
    [InlineData("audit repo --type app --no-llm --answers a.json")]
    [InlineData("audit repo --type app --answers")]
    [InlineData("audit --type app --no-llm")]
    [InlineData("audit repo --type app --no-llm --fix")]
    [InlineData("audit repo other --type app --no-llm")]
    [InlineData("audit repo --type app --no-llm --output")]
    [InlineData("scan repo")]
    public void Wrong_usage_exits_with_2(string command)
    {
        var (code, _, error) = Execute(new FakeRunner(), command.Split(' '));

        Assert.Equal(Application.UsageError, code);
        Assert.StartsWith("Error:", error);
    }

    [Theory]
    [InlineData("secretScan:\n  exclusions:\n    - repository: a/b\n      fingerprint: f\n")]
    [InlineData("allowedEmail: [a@example.com]\n")]
    [InlineData("validationScripts:\n  - repository: a/b\n")]
    [InlineData("allowedEmails: [unterminated\n")]
    public void An_invalid_configuration_exits_with_2(string yaml)
    {
        using var folder = new TempFolder();
        var configuration = folder.Write("config.yaml", yaml);

        var (code, _, error) = Execute(new FakeRunner(), "audit", "repo", "--type", "app", "--no-llm", "--config", configuration);

        Assert.Equal(Application.UsageError, code);
        Assert.Contains("onfiguration", error);
    }

    [Fact]
    public void An_output_folder_inside_the_audited_repository_exits_with_2()
    {
        using var repository = new TempFolder();
        var runner = new FakeRunner();

        var (code, _, error) = Execute(runner, "audit", repository.Path, "--type", "app", "--no-llm", "--output", Path.Combine(repository.Path, "out"));

        Assert.Equal(Application.UsageError, code);
        Assert.Contains("outside the audited repository", error);
        Assert.Empty(runner.Calls);
    }

    [Fact]
    public void A_clone_failure_exits_with_2_without_repeating_credentials()
    {
        var runner = new FakeRunner((_, _) => new ProcessResult(128, "", "fatal: unable to access 'https://user:not-a-real-token@example.com/r.git/'"));

        var (code, _, error) = Execute(runner, "audit", "https://user:not-a-real-token@example.com/r.git", "--type", "app", "--no-llm");

        Assert.Equal(Application.UsageError, code);
        Assert.DoesNotContain("not-a-real-token", error);
    }

    [Fact]
    public void A_missing_tool_is_reported()
    {
        var runner = new FakeRunner((_, _) => throw new ToolUnavailableException("'git' is not available"));

        var (code, _, error) = Execute(runner, "audit", "repo", "--type", "app", "--no-llm");

        Assert.Equal(Application.UsageError, code);
        Assert.Contains("'git' is not available", error);
    }

    private static (int Code, string Output, string Error) Execute(IProcessRunner runner, params string[] arguments)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = Application.Run(arguments, runner, output, error);
        return (code, output.ToString(), error.ToString());
    }
}
