using System.Globalization;
using System.Text;

namespace RepoAuditor.Evals;

public static class Report
{
    public static string Markdown(EvalReport report, IReadOnlyDictionary<string, double?> baseline)
    {
        var text = new StringBuilder();
        void Line(string line = "") => text.Append(line).Append('\n');

        Line("# Eval results");
        Line();
        Line("## Script checks");
        Line();
        Line($"- Cases: {report.Script.Cases}");
        Line($"- Compared with the expected result: {report.Script.Compared}, matched: {report.Script.Matched}, skipped: {report.Script.Skipped} (secret scan that could not run, and not strict)");
        Line($"- Share of applicable checks decided without a model: {(report.Script.DecidedWithoutModel * 100).ToString("0.#", CultureInfo.InvariantCulture)}%");
        foreach (var mismatch in report.Script.Mismatches)
        {
            Line($"- **Different:** {mismatch.Case} {mismatch.Check}: expected {mismatch.Expected}, got {mismatch.Actual}");
        }

        foreach (var problem in report.Script.Problems)
        {
            Line($"- **Problem:** {problem}");
        }

        Line();
        Line("## Model checks");
        Line();
        if (report.Models.Count == 0)
        {
            Line("No recorded model run was found, so there are no model metrics. Script checks are the only part that ran.");
            Line();
        }

        foreach (var model in report.Models)
        {
            Line($"### {model.Label} ({model.Tool}, {model.Model}, {model.Vendor})");
            Line();
            Line($"- Runs: {model.Runs}, seeded checks: {model.SeededChecks}, observations: {model.Observations}");
            Line($"- Detected: {model.Detected}, missed: {model.Missed}, false positives: {model.FalsePositives}, correct passes: {model.CorrectPasses}, not verified: {model.NotVerified}");
            Line($"- Checks that change between runs: {model.ChangedBetweenRuns} of {model.SeededChecks}");
            Line($"- Agreement with the expected result: {(model.Agreement * 100).ToString("0.#", CultureInfo.InvariantCulture)}%");
            Line($"- Duration: {model.Duration}. Cost: {model.Cost}.");
            Line($"- Tokens ({model.TokensStatus}): {Tokens(model.Tokens)}");
            if (model.EstimatedTokens is not null)
            {
                Line($"- Estimated tokens, kept apart and not measured: {Tokens(model.EstimatedTokens)}");
            }

            if (baseline.TryGetValue(model.Label, out var before) && Metrics.Rose(before, model.OutputTokensPerRun))
            {
                Line($"- **Review needed:** output tokens per run rose from {before} to {model.OutputTokensPerRun}. Record the review before accepting the change.");
            }

            Line();
        }

        Line("## Coverage of the exit criteria");
        Line();
        var labels = report.Models.Select(m => m.Vendor).ToList();
        Line($"- At least two models or tools: {(report.Models.Count >= 2 ? "yes" : "no")} ({report.Models.Count} found)");
        Line($"- One of them not from Anthropic: {(labels.Any(v => !v.Equals("anthropic", StringComparison.OrdinalIgnoreCase) && v != "unknown") ? "yes" : "no")}");
        Line($"- Three runs of each case: {(report.Models.Count > 0 && report.Models.All(m => m.Runs >= 3 * Math.Max(1, report.Script.Cases)) ? "yes" : "no")}");
        foreach (var note in report.Notes)
        {
            Line($"- Note: {note}");
        }

        return text.ToString();
    }

    private static string Tokens(TokenTotals? tokens) =>
        tokens is null
            ? "not available"
            : $"input {tokens.Input}, output {tokens.Output}, cache read {tokens.CacheRead}, cache creation {tokens.CacheCreation}, total {tokens.Total}";
}
