using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Scoring;

namespace RepoAuditor.Cli.Tests;

public class ScoringTests
{
    [Fact]
    public void All_passing_scores_100() => Assert.Equal(100, Score("app", _ => CheckResult.Pass).Total);

    [Fact]
    public void A_criterion_scores_its_passed_share()
    {
        var card = Score("app", id => id is "TST-1" or "TST-2" ? CheckResult.Pass : CheckResult.Fail);

        var testing = card.Criteria.Single(c => c.Id == "TST");
        Assert.Equal(7.5m, testing.Score);
        // 7.5 rounds up, and only the total is rounded.
        Assert.Equal(8, card.Total);
    }

    [Fact]
    public void Thirds_are_not_rounded_per_criterion()
    {
        var card = Score("app", id => id is "ARQ-1" or "DEC-1" ? CheckResult.Pass : CheckResult.Fail);

        // 15/3 + 10/3 = 8.33
        Assert.Equal(8.33m, card.Raw);
        Assert.Equal(8, card.Total);
    }

    [Fact]
    public void Not_applicable_criteria_are_excluded_and_the_total_is_rescaled()
    {
        // kit-docs keeps 60 points of weight; ARQ-1 is its only architecture check.
        var card = Score("kit-docs", id => id is "ARQ-1" or "SEC-1" or "SEC-2" ? CheckResult.Pass : CheckResult.Fail);

        Assert.DoesNotContain(card.Criteria, c => c.Id is "COD" or "TST" or "PERF" or "DEP");
        // (15 + 10) * 100 / 60 = 41.67
        Assert.Equal(42, card.Total);
    }

    [Fact]
    public void Not_verified_counts_as_not_passed() =>
        Assert.Equal(0, Score("app", _ => CheckResult.NotVerified).Total);

    [Fact]
    public void A_failed_secret_scan_caps_the_total()
    {
        var card = Score("app", id => id == "SEC-1" ? CheckResult.Fail : CheckResult.Pass);

        Assert.Equal(59, card.Total);
        Assert.True(card.CappedBySecretScan);
        Assert.False(card.Incomplete);
    }

    [Fact]
    public void The_cap_never_raises_a_low_total()
    {
        var card = Score("app", _ => CheckResult.Fail);

        Assert.Equal(0, card.Total);
        Assert.False(card.CappedBySecretScan);
    }

    [Fact]
    public void An_unverified_secret_scan_marks_the_audit_incomplete()
    {
        var card = Score("app", id => id == "SEC-1" ? CheckResult.NotVerified : CheckResult.Pass);

        Assert.True(card.Incomplete);
        Assert.False(card.CappedBySecretScan);
    }

    [Theory]
    [InlineData("app", false, 35)]
    [InlineData("app", true, 52)]
    [InlineData("desktop", false, 35)]
    [InlineData("library-cli", false, 36)]
    [InlineData("kit-docs", false, 82)]
    [InlineData("kit-docs", true, 82)]
    public void The_reachable_maximum_depends_on_the_type_and_the_mode(string type, bool allowCodeExecution, int expected)
    {
        var excluded = Fixtures.Checklist.RepositoryTypes.Single(t => t.Id == type).NotApplicable;
        var results = Fixtures.Checklist.Checks.ToDictionary(
            c => c.Id, c => excluded.Contains(c.Id) ? CheckResult.NotApplicable : CheckResult.Fail);

        Assert.Equal(expected, Scorer.Reachable(Fixtures.Checklist, results, allowCodeExecution));
    }

    private static ScoreCard Score(string type, Func<string, CheckResult> result)
    {
        var excluded = Fixtures.Checklist.RepositoryTypes.Single(t => t.Id == type).NotApplicable;
        return Scorer.Score(
            Fixtures.Checklist,
            Fixtures.Checklist.Checks.ToDictionary(c => c.Id, c => excluded.Contains(c.Id) ? CheckResult.NotApplicable : result(c.Id)));
    }
}
