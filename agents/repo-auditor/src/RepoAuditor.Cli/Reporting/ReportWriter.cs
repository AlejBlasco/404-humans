using System.Globalization;
using System.Text;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;

namespace RepoAuditor.Cli.Reporting;

public static class ReportWriter
{
    private const int MaximumEvidence = 20;

    public static string Write(ChecklistDefinition checklist, AuditResults results)
    {
        var text = new StringBuilder();
        void Line(string line = "") => text.Append(line).Append('\n');

        Line("# Repository audit");
        Line();
        Line("## Summary");
        Line();
        Line($"- Repository: {Markup.Code(results.Repository)}");
        Line($"- Branch and commit: {Markup.Code(results.Branch)} at {Markup.Code(results.Commit)}");
        Line($"- Type: {results.Type}");
        var mode = results.AllowCodeExecution ? "no model, with code execution" : "no model, no code execution";
        if (results.Mode == "model")
        {
            Line($"- Model: {Markup.Code(results.Model ?? "")}. Its answers were validated by the tool and it could not change script checks.");
        }

        if (results.Mode == "model" && !results.Partial)
        {
            Line($"- **Score: {results.Score.Total}/100.**");
        }
        else
        {
            var why = results.Mode switch
            {
                "model" => "the model left some of its checks not verified, which count as not passed.",
                "bundle" => "the answers of a model are missing, so model checks count as not passed. Answer the evidence bundle and run the audit again with --answers.",
                _ => "no model was used, so model checks count as not passed.",
            };
            Line($"- **Score: {results.Score.Total}/100, partial:** {why} "
                + $"The maximum reachable in this mode ({mode}) is {results.ReachableScore(checklist)}/100.");
        }
        if (results.Incomplete)
        {
            Line($"- **Incomplete:** {checklist.SecretScanCheck} (secret scan) could not be verified.");
        }

        if (results.Score.CappedBySecretScan)
        {
            Line($"- The score is capped at {checklist.SecretScanFailureCap} because the secret scan failed.");
        }

        foreach (var result in Enum.GetValues<CheckResult>())
        {
            Line($"- {Label(result)}: {results.Checks.Count(c => c.Result == result)}");
        }

        Line($"- P0 failures: {results.Checks.Count(c => c is { Priority: "P0", Result: CheckResult.Fail })}");
        Line();
        Line("## Score per criterion");
        Line();
        Line("| Criterion | Weight | Passed / applicable | Score |");
        Line("|---|---|---|---|");
        foreach (var criterion in results.Score.Criteria)
        {
            var name = checklist.Criteria.Single(c => c.Id == criterion.Id).Name;
            Line($"| {criterion.Id} {name} | {criterion.Weight} | {criterion.Passed} / {criterion.Applicable} | {criterion.Score.ToString("0.##", CultureInfo.InvariantCulture)} |");
        }

        Line();
        Line("## Findings");
        var findings = results.Checks.Where(c => c.Result == CheckResult.Fail).OrderBy(c => c.Priority, StringComparer.Ordinal).ToList();
        if (findings.Count == 0)
        {
            Line();
            Line("No check failed.");
        }

        foreach (var check in findings)
        {
            Line();
            Line($"### {check.Id} ({check.Priority}): {checklist.Checks.Single(c => c.Id == check.Id).PassesWhen}");
            Line();
            foreach (var evidence in check.Evidence.Take(MaximumEvidence))
            {
                Line($"- {Markup.Evidence(evidence)}");
            }

            if (check.Evidence.Count > MaximumEvidence)
            {
                Line($"- {check.Evidence.Count - MaximumEvidence} more in results.json");
            }
        }

        Line();
        Line("## Not verified");
        Line();
        Line("These checks count as not passed and create no issue.");
        Line();
        Line("| Check | Priority | Reason |");
        Line("|---|---|---|");
        foreach (var check in results.Checks.Where(c => c.Result == CheckResult.NotVerified))
        {
            Line($"| {check.Id} | {check.Priority} | {Markup.Code(check.Reason ?? "")} |");
        }

        Line();
        Line("## Observations");
        Line();
        foreach (var observation in results.Observations)
        {
            Line($"- {Markup.Code(observation)}");
        }

        foreach (var exclusion in results.Exclusions)
        {
            Line($"- Secret scan result excluded by the auditor: {Markup.Code(exclusion.Fingerprint)}. Reason: {Markup.Code(exclusion.Reason)}");
        }

        if (results.AllowCodeExecution)
        {
            Line("- The audited code was built and run on this machine without isolation.");
        }

        foreach (var error in results.Errors)
        {
            Line($"- Error: {Markup.Code(error)}");
        }

        if (results.Observations.Count + results.Exclusions.Count + results.Errors.Count == 0 && !results.AllowCodeExecution)
        {
            Line("None.");
        }

        Line();
        Line("## Consumption");
        Line();
        Line($"- Duration: {results.DurationSeconds.ToString("0.#", CultureInfo.InvariantCulture)} seconds");
        Line(results.Mode == "model" ? "- Model tokens: not available. The tool does not measure them." : $"- Model tokens: {results.Tokens.Total}");
        Line($"- Checklist version: {results.ChecklistVersion}");
        Line($"- Operating system: {Markup.Code(results.OperatingSystem)}");
        foreach (var tool in results.Tools)
        {
            Line($"- {tool.Key}: {Markup.Code(tool.Value)}");
        }

        return text.ToString();
    }

    private static string Label(CheckResult result) => result switch
    {
        CheckResult.Pass => "Passed",
        CheckResult.Fail => "Failed",
        CheckResult.NotApplicable => "Not applicable",
        _ => "Not verified",
    };
}
