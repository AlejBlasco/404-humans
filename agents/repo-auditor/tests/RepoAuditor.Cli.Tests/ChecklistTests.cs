using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;

namespace RepoAuditor.Cli.Tests;

public class ChecklistTests
{
    private static readonly ChecklistDefinition Checklist = Fixtures.Checklist;

    [Fact]
    public void Holds_the_checks_of_the_checklist()
    {
        Assert.Equal(36, Checklist.Checks.Count);
        Assert.Equal(19, Checklist.Checks.Count(c => c.Kind == "S"));
        Assert.Equal(5, Checklist.Checks.Count(c => c.Kind == "S/M"));
        Assert.Equal(12, Checklist.Checks.Count(c => c.Kind == "M"));
    }

    [Fact]
    public void Weights_follow_the_checklist() => Assert.Equal(
        ["ARQ=15", "COD=15", "TST=15", "DEC=10", "SEC=10", "CI=10", "DOC=10", "PERF=5", "GIT=5", "DEP=5"],
        Checklist.Criteria.Select(c => $"{c.Id}={c.Weight}"));

    [Fact]
    public void Priorities_of_P0_checks_follow_the_checklist() => Assert.Equal(
        ["TST-1", "SEC-1", "SEC-2", "SEC-3", "SEC-4", "SEC-5", "CI-2", "DOC-2"],
        Checklist.Checks.Where(c => c.Priority == "P0").Select(c => c.Id));

    [Theory]
    [InlineData("app", 36)]
    [InlineData("desktop", 33)]
    [InlineData("library-cli", 30)]
    [InlineData("kit-docs", 17)]
    public void Repository_types_exclude_their_checks(string type, int applicable) =>
        Assert.Equal(applicable, 36 - Checklist.RepositoryTypes.Single(t => t.Id == type).NotApplicable.Count);

    [Fact]
    public void Every_registered_check_is_a_script_or_mixed_check_of_the_checklist()
    {
        foreach (var check in CheckRegistry.ScriptChecks(Fixtures.Context(new RepositorySnapshot(".", []))))
        {
            Assert.NotEqual("M", Checklist.Checks.Single(c => c.Id == check.Id).Kind);
        }
    }

    [Fact]
    public void Checks_marked_as_needing_execution_are_the_ones_that_run_the_code() => Assert.Equal(
        CheckRegistry.ScriptChecks(Fixtures.Context(new RepositorySnapshot(".", []))).OfType<ExecutionCheck>().Select(c => c.Id).Order(),
        Checklist.Checks.Where(c => c.NeedsExecution).Select(c => c.Id).Order());

    [Fact]
    public void Rejects_a_checklist_with_wrong_weights() => Assert.Throws<ChecklistException>(() => ChecklistLoader.Parse(
        """
        version: 1
        criteria: [ { id: SEC, name: Security, weight: 10 } ]
        secretScanCheck: SEC-1
        checks: [ { id: SEC-1, kind: S, priority: P2 } ]
        """));

    [Fact]
    public void A_pass_or_a_fail_needs_evidence()
    {
        Assert.Throws<ArgumentException>(() => CheckOutcome.Pass());
        Assert.Throws<ArgumentException>(() => CheckOutcome.Fail());
    }

    [Fact]
    public void Every_script_and_mixed_check_is_implemented()
    {
        var implemented = CheckRegistry.ScriptChecks(Fixtures.Context(new RepositorySnapshot(".", []))).Select(c => c.Id).Order();

        Assert.Equal(Checklist.Checks.Where(c => c.Kind != "M").Select(c => c.Id).Order(), implemented);
    }
}
