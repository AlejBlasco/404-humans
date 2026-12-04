using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;

namespace RepoAuditor.Cli.Reporting;

public sealed record Draft(string File, string Content);

/// <summary>Drafts of one milestone and its issues, with the fields of the playbook forms. Nothing is created.</summary>
public static partial class IssueProposal
{
    private const int MaximumEvidence = 10;

    /// <param name="changes">Commits that touched the files in the frequency window, or null if no file is cited.</param>
    public static IReadOnlyList<Draft> Create(
        ChecklistDefinition checklist,
        AuditResults results,
        Func<IReadOnlyList<Evidence>, int?> changes)
    {
        var failed = results.Checks.Where(c => c.Result == CheckResult.Fail).ToList();
        var candidates = failed.Where(c => c.Priority == "P0").Concat(failed.Where(c => c.Priority == "P1")).ToList();
        var selected = candidates.Take(checklist.Issues.Maximum).ToList();

        var drafts = selected.Select((check, index) =>
        {
            var definition = checklist.Checks.Single(c => c.Id == check.Id);
            var content = definition.Issue!.Form == "bug"
                ? Bug(definition, check, results)
                : Debt(checklist, definition, check, results, changes(check.Evidence));
            return new Draft($"{(index + 1).ToString("00", CultureInfo.InvariantCulture)}-{check.Id}.md", content);
        }).ToList();

        drafts.Insert(0, new Draft("milestone.md", Milestone(checklist, results, selected, candidates)));
        return drafts;
    }

    private static string Debt(ChecklistDefinition checklist, CheckDefinition definition, CheckReport check, AuditResults results, int? changes)
    {
        var issue = definition.Issue!;
        return Document(
            $"[Debt]: {issue.Title}",
            ("What and where", $"{check.Id} fails at commit `{results.Commit}`: the check passes when \"{definition.PassesWhen}\".\nFound by an audit, not taken on purpose.\n\n{List(check)}"),
            ("Who it hurts", issue.Fields["hurts"]),
            ("How often the area changes", Frequency(changes, checklist.Issues.FrequencyWindowDays)),
            ("Cost to fix, as a range", issue.Fields["cost"]),
            ("Risk if ignored", issue.Fields["risk"]),
            ("Proposed priority", issue.Fields["priority"]));
    }

    private static string Bug(CheckDefinition definition, CheckReport check, AuditResults results)
    {
        var issue = definition.Issue!;
        var execution = results.AllowCodeExecution ? " --allow-code-execution" : "";
        return Document(
            $"[Bug]: {issue.Title}",
            ("Steps to reproduce", $"1. Take the repository at commit `{results.Commit}` of branch {Markup.Code(results.Branch)}.\n2. Run `repo-auditor audit <repository> --type {results.Type} --no-llm{execution}`.\n3. Read check {check.Id} in `report.md`."),
            ("Expected behaviour", issue.Fields["expected"]),
            ("Actual behaviour", List(check)),
            ("Environment and version", $"Commit `{results.Commit}`, audited on {Markup.Code(results.OperatingSystem)}."),
            ("Impact", issue.Fields["impact"]));
    }

    private static string Milestone(ChecklistDefinition checklist, AuditResults results, List<CheckReport> selected, List<CheckReport> candidates)
    {
        var definitions = selected.Select(c => checklist.Checks.Single(d => d.Id == c.Id)).ToList();
        var ranges = definitions.Select(d => Range(d.Issue!.Fields["cost"])).ToList();
        var (low, high) = (ranges.Sum(r => r.Low), ranges.Sum(r => r.High));

        var text = new StringBuilder();
        void Line(string line = "") => text.Append(line).Append('\n');

        Line($"# Milestone: audit findings at {results.Commit[..Math.Min(7, results.Commit.Length)]}");
        Line();
        Line("## Goal");
        Line();
        Line("The most urgent findings of the audit are fixed.");
        Line();
        Line("## Scope: in");
        Line();
        if (selected.Count == 0)
        {
            Line("No P0 or P1 check failed.");
        }

        foreach (var (check, definition) in selected.Zip(definitions))
        {
            Line($"- {check.Priority} {check.Id}: {definition.Issue!.Title}");
        }

        var p0 = candidates.Count(c => c.Priority == "P0");
        if (p0 > checklist.Issues.Maximum)
        {
            Line();
            Line($"**Warning:** {p0} P0 checks failed and only {checklist.Issues.Maximum} fit in this proposal.");
        }

        Line();
        Line("## Scope: out");
        Line();
        foreach (var check in candidates.Skip(selected.Count))
        {
            Line($"- {check.Priority} {check.Id}: over the limit of {checklist.Issues.Maximum} issues");
        }

        foreach (var check in results.Checks.Where(c => c is { Priority: "P2", Result: CheckResult.Fail }))
        {
            Line($"- P2 {check.Id}: {checklist.Checks.Single(d => d.Id == check.Id).PassesWhen}");
        }

        Line($"- {results.Checks.Count(c => c.Result == CheckResult.NotVerified)} checks that were not verified");
        Line();
        Line("## Exit criteria");
        Line();
        foreach (var check in selected)
        {
            Line($"- [ ] A new audit reports {check.Id} as passed or, for a check that needs a model, without this finding");
        }

        Line();
        Line("## Estimate");
        Line();
        Line("| | Effort (person-days) | Duration (weeks) |");
        Line("|---|---|---|");
        Line($"| Optimistic | {Number(low)} | Not estimated |");
        Line($"| Likely | {Number((low + high) / 2)} | Not estimated |");
        Line($"| Pessimistic | {Number(high)} | Not estimated |");
        Line();
        Line("- **Confidence:** Low, because the ranges are fixed per check and nobody has looked at the work.");
        Line("- **Main assumptions:** one person; the findings are independent.");
        Line();
        Line("## Risks and dependencies");
        Line();
        Line("Not assessed. The maintainer completes this section.");
        Line();
        Line("## Review date");
        Line();
        Line("To be set by the maintainer.");
        return text.ToString();
    }

    private static string Document(string title, params (string Label, string Value)[] fields) =>
        $"# {title}\n\n" + string.Join("\n", fields.Select(f => $"## {f.Label}\n\n{f.Value}\n"));

    private static string List(CheckReport check)
    {
        var lines = check.Evidence.Take(MaximumEvidence).Select(e => $"- {Markup.Evidence(e)}").ToList();
        if (check.Evidence.Count > MaximumEvidence)
        {
            lines.Add($"- {check.Evidence.Count - MaximumEvidence} more in `results.json`");
        }

        return string.Join('\n', lines);
    }

    private static string Frequency(int? changes, int days)
    {
        if (changes is not { } count)
        {
            return "Not measured: the finding is not tied to a file.";
        }

        var perYear = count * 365.0 / days;
        var option = perYear >= 52 ? "Weekly or more" : perYear >= 12 ? "Monthly" : perYear >= 2 ? "A few times a year" : "Almost never";
        return $"{option}\n\n{count} commits touched the cited files in the {days} days before the audited commit.";
    }

    private static (decimal Low, decimal High) Range(string cost)
    {
        var numbers = NumberPattern().Matches(cost).Select(m => decimal.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
        return numbers.Count switch
        {
            0 => (0, 0),
            1 => (0, numbers[0]),
            _ => (numbers[0], numbers[1]),
        };
    }

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\d+(?:\.\d+)?")]
    private static partial Regex NumberPattern();
}
