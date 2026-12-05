using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;

namespace RepoAuditor.Cli.Scoring;

public sealed record CriterionScore(string Id, int Weight, int Passed, int Applicable, decimal Score);

public sealed record ScoreCard(
    int Total,
    decimal Raw,
    bool CappedBySecretScan,
    bool Incomplete,
    IReadOnlyList<CriterionScore> Criteria);

public static class Scorer
{
    /// <summary>The total if every check that can pass in this mode, without a model, passed.</summary>
    public static int Reachable(ChecklistDefinition checklist, IReadOnlyDictionary<string, CheckResult> results, bool allowCodeExecution) =>
        Score(checklist, checklist.Checks.ToDictionary(c => c.Id, c =>
            results[c.Id] == CheckResult.NotApplicable ? CheckResult.NotApplicable
            : c.Kind == CheckDefinition.Script && (allowCodeExecution || !c.NeedsExecution) ? CheckResult.Pass
            : CheckResult.NotVerified)).Total;

    public static ScoreCard Score(ChecklistDefinition checklist, IReadOnlyDictionary<string, CheckResult> results)
    {
        var criteria = new List<CriterionScore>();
        foreach (var criterion in checklist.Criteria)
        {
            var applicable = checklist.Checks
                .Where(c => c.CriterionId == criterion.Id)
                .Select(c => results[c.Id])
                .Where(r => r != CheckResult.NotApplicable)
                .ToList();
            if (applicable.Count == 0)
            {
                continue;
            }

            var passed = applicable.Count(r => r == CheckResult.Pass);
            criteria.Add(new CriterionScore(criterion.Id, criterion.Weight, passed, applicable.Count, (decimal)criterion.Weight * passed / applicable.Count));
        }

        var weight = criteria.Sum(c => c.Weight);
        var raw = weight == 0 ? 0 : criteria.Sum(c => c.Score) * 100 / weight;

        // Only the total is rounded. Thirds are not exact in decimal, so tiny errors are removed first.
        var total = (int)Math.Round(Math.Round(raw, 10), MidpointRounding.AwayFromZero);

        var secretScan = results[checklist.SecretScanCheck];
        var capped = secretScan == CheckResult.Fail && total > checklist.SecretScanFailureCap;

        return new ScoreCard(
            capped ? checklist.SecretScanFailureCap : total,
            Math.Round(raw, 2, MidpointRounding.AwayFromZero),
            capped,
            secretScan == CheckResult.NotVerified,
            criteria.Select(c => c with { Score = Math.Round(c.Score, 2, MidpointRounding.AwayFromZero) }).ToList());
    }
}
