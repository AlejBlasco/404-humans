using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

public class RunnerTests
{
    [Fact]
    public void A_missing_tool_gives_not_verified_with_the_reason()
    {
        var report = Run("CI-1", () => throw new ToolUnavailableException("'gh' is not available"));

        Assert.Equal(CheckResult.NotVerified, report.Result);
        Assert.Equal("'gh' is not available", report.Reason);
    }

    [Fact]
    public void A_broken_check_gives_not_verified_and_an_error()
    {
        var report = Run("CI-1", () => throw new InvalidOperationException("boom"), out var errors);

        Assert.Equal(CheckResult.NotVerified, report.Result);
        Assert.Contains("boom", Assert.Single(errors));
    }

    [Fact]
    public void A_mixed_check_cannot_pass_without_a_model()
    {
        var report = Run("ARQ-2", () => CheckOutcome.Pass(new Evidence("a", "b")));

        Assert.Equal(CheckResult.NotVerified, report.Result);
    }

    [Fact]
    public void The_variables_given_to_the_runner_reach_the_process()
    {
        // Both are given: where git cannot guess an email, it fails without printing a name.
        var variables = new Dictionary<string, string> { ["GIT_AUTHOR_NAME"] = "Given Name", ["GIT_AUTHOR_EMAIL"] = "given@example.invalid" };
        var runner = new ProcessRunner(ProcessRunner.DefaultLimit, variables);

        Assert.StartsWith("Given Name <given@example.invalid>", runner.Run("git", ["var", "GIT_AUTHOR_IDENT"]).Output);
    }

    private static Reporting.CheckReport Run(string id, Func<CheckOutcome> outcome) => Run(id, outcome, out _);

    private static Reporting.CheckReport Run(string id, Func<CheckOutcome> outcome, out IReadOnlyList<string> errors)
    {
        var runner = new AuditRunner(Fixtures.Checklist, _ => [new StubCheck(id, outcome)], new EmptyRepository());
        var results = runner.Run(new AuditOptions("https://example.com/r.git", "app", null, null, null, false, NoModel: true)).Results;
        errors = results.Errors;
        return results.Checks.Single(c => c.Id == id);
    }

    private sealed class StubCheck(string id, Func<CheckOutcome> outcome) : ICheck
    {
        public string Id => id;

        public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType) => outcome();
    }

    private sealed class EmptyRepository : IProcessRunner
    {
        public ProcessResult Run(string tool, IReadOnlyList<string> arguments, string? workingDirectory = null) =>
            new(0, arguments.Contains("rev-parse") ? "0123456789012345678901234567890123456789" : "", "");
    }
}
