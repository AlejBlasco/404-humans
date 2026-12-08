namespace RepoAuditor.Evals;

/// <summary>One answer of one run to one seeded check.</summary>
public sealed record Observation(string Case, string Check, int Run, string Truth, string Result);

public sealed record TokenTotals(long Input, long Output, long CacheRead, long CacheCreation, long Total);

public sealed record ModelMetrics(
    string Label,
    string Tool,
    string Model,
    string Vendor,
    int Runs,
    int Observations,
    int Detected,
    int Missed,
    int FalsePositives,
    int CorrectPasses,
    int NotVerified,
    int ChangedBetweenRuns,
    int SeededChecks,
    double Agreement,
    string Duration,
    string Cost,
    TokenTotals? Tokens,
    TokenTotals? EstimatedTokens,
    string TokensStatus,
    double? OutputTokensPerRun);

public static class Metrics
{
    /// <summary>Detected: a seeded fault reported. Missed: a seeded fault not reported. False positive: a failure reported where there is none.</summary>
    public static (int Detected, int Missed, int FalsePositives, int CorrectPasses, int NotVerified, double Agreement) Compare(IReadOnlyList<Observation> observations)
    {
        var detected = observations.Count(o => o.Truth == "fail" && o.Result == "fail");
        var missed = observations.Count(o => o.Truth == "fail" && o.Result != "fail");
        var falsePositives = observations.Count(o => o.Truth == "pass" && o.Result == "fail");
        var correctPasses = observations.Count(o => o.Truth == "pass" && o.Result == "pass");
        var notVerified = observations.Count(o => o.Result == "not_verified");
        var agreement = observations.Count == 0 ? 0 : Math.Round((double)observations.Count(o => o.Truth == o.Result) / observations.Count, 4);
        return (detected, missed, falsePositives, correctPasses, notVerified, agreement);
    }

    /// <summary>Seeded checks whose result is not the same in every run.</summary>
    public static int ChangedBetweenRuns(IReadOnlyList<Observation> observations) =>
        observations.GroupBy(o => (o.Case, o.Check)).Count(g => g.Select(o => o.Result).Distinct().Count() > 1);

    public static int Seeded(IReadOnlyList<Observation> observations) => observations.Select(o => (o.Case, o.Check)).Distinct().Count();

    /// <summary>Output tokens per run that rose more than the allowed share against the baseline need a review.</summary>
    public static bool Rose(double? baseline, double? current, double allowedShare = 0.10) =>
        baseline is > 0 && current is not null && current > baseline * (1 + allowedShare);
}
