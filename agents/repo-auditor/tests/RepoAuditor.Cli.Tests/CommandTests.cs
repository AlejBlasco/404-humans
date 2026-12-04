using System.Text.Json;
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

        Assert.Equal(new AuditOptions("repo", "app", "main", "c.yaml", "out", true), options);
    }

    [Fact]
    public void Code_execution_is_off_by_default() =>
        Assert.False(AuditOptions.Parse(["audit", "repo", "--type", "app", "--no-llm"], Types).AllowCodeExecution);

    [Theory]
    [InlineData("audit repo --no-llm")]
    [InlineData("audit repo --type web --no-llm")]
    [InlineData("audit repo --type app")]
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
        var runner = new FakeRunner(_ => new ProcessResult(128, "", "fatal: unable to access 'https://user:not-a-real-token@example.com/r.git/'"));

        var (code, _, error) = Execute(runner, "audit", "https://user:not-a-real-token@example.com/r.git", "--type", "app", "--no-llm");

        Assert.Equal(Application.UsageError, code);
        Assert.DoesNotContain("not-a-real-token", error);
    }

    [Fact]
    public void A_missing_tool_is_reported()
    {
        var runner = new FakeRunner(_ => throw new ToolUnavailableException("'git' is not available"));

        var (code, _, error) = Execute(runner, "audit", "repo", "--type", "app", "--no-llm");

        Assert.Equal(Application.UsageError, code);
        Assert.Contains("'git' is not available", error);
    }

    [Fact]
    public void Audits_a_repository_from_a_clean_clone()
    {
        using var repository = new TempFolder();
        repository.Write("README.md", "# Sample\n\n## Architecture\n\nSee [missing](docs/missing.md).\n");
        Fixtures.Commit(repository);
        repository.Write("DECISIONS.md", "Not committed, so a clean clone does not have it.");
        using var output = new TempFolder();

        var (code, text, error) = Execute(new ProcessRunner(), "audit", repository.Path, "--type", "app", "--no-llm", "--output", output.Path);

        // The secret scan does not exist yet, so every audit is incomplete.
        Assert.True(code == Application.Incomplete, error);
        Assert.Contains("partial", text);
        using var results = JsonDocument.Parse(File.ReadAllText(Path.Combine(output.Path, "results.json")));
        var root = results.RootElement;
        Assert.Equal("main", root.GetProperty("branch").GetString());
        Assert.Equal(40, root.GetProperty("commit").GetString()!.Length);
        Assert.True(root.GetProperty("partial").GetBoolean());
        Assert.True(root.GetProperty("incomplete").GetBoolean());
        Assert.Equal(0, root.GetProperty("errors").GetArrayLength());
        Assert.Equal("pass", Result(root, "ARQ-1"));
        Assert.Equal("fail", Result(root, "DEC-1"));
        Assert.Equal("fail", Result(root, "DOC-2"));
        Assert.Equal("not_verified", Result(root, "ARQ-3"));
        Assert.Equal("not_verified", Result(root, "SEC-1"));
        AssertMatchesSchema(root);
    }

    private static string? Result(JsonElement root, string id) =>
        root.GetProperty("checks").EnumerateArray().Single(c => c.GetProperty("id").GetString() == id).GetProperty("result").GetString();

    // Checks the property names of the output against the published schema.
    private static void AssertMatchesSchema(JsonElement results)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "results.schema.json")));
        Compare(schema.RootElement, results);

        static void Compare(JsonElement schema, JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
            {
                foreach (var element in value.EnumerateArray())
                {
                    Compare(items, element);
                }
            }
            else if (value.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties))
            {
                Assert.Equal(
                    schema.GetProperty("required").EnumerateArray().Select(r => r.GetString()).Order(),
                    value.EnumerateObject().Select(p => p.Name).Order());
                foreach (var property in value.EnumerateObject())
                {
                    Compare(properties.GetProperty(property.Name), property.Value);
                }
            }
        }
    }

    private static (int Code, string Output, string Error) Execute(IProcessRunner runner, params string[] arguments)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = Application.Run(arguments, runner, output, error);
        return (code, output.ToString(), error.ToString());
    }

    private sealed class FakeRunner(Func<string, ProcessResult>? answer = null) : IProcessRunner
    {
        public List<string> Calls { get; } = [];

        public ProcessResult Run(string tool, IReadOnlyList<string> arguments, string? workingDirectory = null)
        {
            Calls.Add($"{tool} {string.Join(' ', arguments)}");
            return answer?.Invoke(tool) ?? new ProcessResult(0, "", "");
        }
    }
}
