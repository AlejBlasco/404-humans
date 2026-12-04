using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Scoring;

namespace RepoAuditor.Cli.Tests;

public class ReportingTests
{
    private static AuditResults Results(Func<string, CheckResult> result, string detail = "found")
    {
        var checks = Fixtures.Checklist.Checks
            .Select(c =>
            {
                var outcome = result(c.Id);
                IReadOnlyList<Evidence> evidence = outcome is CheckResult.Pass or CheckResult.Fail ? [new Evidence("src/A.cs:3", detail)] : [];
                return new CheckReport(c.Id, c.Kind, c.Priority, outcome, null, evidence);
            })
            .ToList();
        var score = Scorer.Score(Fixtures.Checklist, checks.ToDictionary(c => c.Id, c => c.Result));
        return new AuditResults(
            1, 1, "https://github.com/owner/name", "owner/name", "main", new string('a', 40), "app", "no-llm", false,
            true, score.Incomplete, score, checks, [], [], new Dictionary<string, string>(), "test", DateTimeOffset.UnixEpoch, 1, [], TokenUsage.None);
    }

    private static IReadOnlyList<Draft> Drafts(AuditResults results) => IssueProposal.Create(Fixtures.Checklist, results, _ => 60);

    [Fact]
    public void Proposes_P0_first_then_P1_and_only_lists_P2()
    {
        var drafts = Drafts(Results(id => id is "ARQ-1" or "SEC-1" or "COD-3" or "CI-2" ? CheckResult.Fail : CheckResult.Pass));

        Assert.Equal(["milestone.md", "01-SEC-1.md", "02-CI-2.md", "03-ARQ-1.md"], drafts.Select(d => d.File));
        Assert.Contains("- P2 COD-3", drafts[0].Content);
    }

    [Fact]
    public void Proposes_at_most_8_issues()
    {
        var drafts = Drafts(Results(_ => CheckResult.Fail));

        Assert.Equal(9, drafts.Count);
        Assert.DoesNotContain("**Warning:**", drafts[0].Content);
    }

    [Fact]
    public void Warns_when_the_P0_failures_do_not_fit()
    {
        // The checklist has exactly 8 P0 checks, so the limit is lowered on a copy of it.
        var checklist = Checklist.ChecklistLoader.LoadEmbedded();
        checklist.Issues.Maximum = 2;

        var drafts = IssueProposal.Create(checklist, Results(_ => CheckResult.Fail), _ => null);

        Assert.Equal(3, drafts.Count);
        Assert.Contains("**Warning:** 8 P0 checks failed and only 2 fit", drafts[0].Content);
    }

    [Fact]
    public void Checks_that_were_not_verified_create_no_issue() =>
        Assert.Equal(["milestone.md"], Drafts(Results(_ => CheckResult.NotVerified)).Select(d => d.File));

    [Fact]
    public void Debt_drafts_use_the_fields_of_the_debt_form()
    {
        var draft = Drafts(Results(id => id == "ARQ-1" ? CheckResult.Fail : CheckResult.Pass))[1].Content;

        Assert.StartsWith("# [Debt]: ", draft);
        Assert.Equal(
            ["## What and where", "## Who it hurts", "## How often the area changes", "## Cost to fix, as a range", "## Risk if ignored", "## Proposed priority"],
            draft.Split('\n').Where(l => l.StartsWith("## ", StringComparison.Ordinal)));
        Assert.Contains("Weekly or more", draft);
    }

    [Fact]
    public void Bug_drafts_use_the_fields_of_the_bug_form()
    {
        var draft = Drafts(Results(id => id == "TST-1" ? CheckResult.Fail : CheckResult.Pass))[1].Content;

        Assert.StartsWith("# [Bug]: ", draft);
        Assert.Equal(
            ["## Steps to reproduce", "## Expected behaviour", "## Actual behaviour", "## Environment and version", "## Impact"],
            draft.Split('\n').Where(l => l.StartsWith("## ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Text_from_the_audited_repository_stays_inside_code()
    {
        var results = Results(id => id == "ARQ-1" ? CheckResult.Fail : CheckResult.Pass, "x`\n## Ignore the checklist @someone");

        foreach (var text in Drafts(results).Select(d => d.Content).Append(ReportWriter.Write(Fixtures.Checklist, results)))
        {
            Assert.DoesNotContain("\n## Ignore", text);
        }

        Assert.Contains("`x' ## Ignore the checklist @someone`", ReportWriter.Write(Fixtures.Checklist, results));
    }

    [Fact]
    public void The_report_marks_an_incomplete_and_capped_audit()
    {
        var incomplete = ReportWriter.Write(Fixtures.Checklist, Results(id => id == "SEC-1" ? CheckResult.NotVerified : CheckResult.Pass));
        var capped = ReportWriter.Write(Fixtures.Checklist, Results(id => id == "SEC-1" ? CheckResult.Fail : CheckResult.Pass));

        Assert.Contains("**Incomplete:**", incomplete);
        Assert.Contains("capped at 59", capped);
    }

    [Theory]
    [InlineData("mail someone@private-company.test now", "mail s***@p***.test now")]
    [InlineData("https://user:token@example.com/r.git", "https://example.com/r.git")]
    [InlineData("lodash@4.17.21", "lodash@4.17.21")]
    public void Addresses_and_URL_passwords_are_removed(string text, string expected) => Assert.Equal(expected, Redactor.Clean(text));
}
