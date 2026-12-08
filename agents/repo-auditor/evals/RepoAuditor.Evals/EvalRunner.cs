using System.Text.Json;
using RepoAuditor.Cli;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Evals;

public sealed record ScriptMismatch(string Case, string Check, string Expected, string Actual);

public sealed record ScriptReport(
    int Cases,
    int Compared,
    int Matched,
    int Skipped,
    IReadOnlyList<ScriptMismatch> Mismatches,
    IReadOnlyList<string> Problems,
    double DecidedWithoutModel);

public sealed record EvalReport(ScriptReport Script, IReadOnlyList<ModelMetrics> Models, IReadOnlyList<string> Notes);

public sealed class EvalRunner(string work)
{
    private const string ScannerMissing = "Neither gitleaks nor a running Docker is available.";

    private readonly ChecklistDefinition _checklist = ChecklistLoader.LoadEmbedded();

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, NewLine = "\n" };

    public static string Format(CheckResult result) => result switch
    {
        CheckResult.Pass => "pass",
        CheckResult.Fail => "fail",
        CheckResult.NotApplicable => "not_applicable",
        _ => "not_verified",
    };

    public EvalReport Run(IReadOnlyList<EvalCase> cases, string runs, bool strict)
    {
        var materialized = cases.ToDictionary(c => c.Id, c => (Case: c, Folder: Path.Combine(work, c.Id), Commit: ""));
        foreach (var id in materialized.Keys.ToList())
        {
            var item = materialized[id];
            materialized[id] = item with { Commit = item.Case.Materialize(item.Folder) };
        }

        var scriptResults = new Dictionary<string, AuditResults>();
        var mismatches = new List<ScriptMismatch>();
        var problems = new List<string>();
        int compared = 0, matched = 0, skipped = 0;
        var decided = new List<double>();

        foreach (var (id, item) in materialized)
        {
            var results = Audit(item.Folder, item.Case.Type, new AuditOptions(item.Folder, item.Case.Type, null, null, null, false, NoModel: true));
            scriptResults[id] = results;
            var missing = _checklist.Checks.Select(c => c.Id).Except(item.Case.ScriptExpected.Keys).ToList();
            if (missing.Count > 0)
            {
                problems.Add($"{id}: the expected results lack {string.Join(", ", missing)}.");
            }

            foreach (var (check, expected) in item.Case.ScriptExpected)
            {
                var report = results.Checks.SingleOrDefault(c => c.Id == check);
                if (report is null)
                {
                    problems.Add($"{id}: {check} is not a check of the checklist.");
                    continue;
                }

                var actual = Format(report.Result);
                if (!strict && report.Reason == ScannerMissing && actual == "not_verified" && expected != actual)
                {
                    skipped++;
                    continue;
                }

                compared++;
                if (actual == expected)
                {
                    matched++;
                }
                else
                {
                    mismatches.Add(new ScriptMismatch(id, check, expected, actual));
                }
            }

            var applicable = results.Checks.Where(c => c.Result != CheckResult.NotApplicable).ToList();
            decided.Add(applicable.Count == 0 ? 0 : (double)applicable.Count(c => c.Result is CheckResult.Pass or CheckResult.Fail) / applicable.Count);
        }

        var notes = new List<string>();
        var models = Directory.Exists(runs) ? ModelRuns(materialized.ToDictionary(p => p.Key, p => (p.Value.Case, p.Value.Folder, p.Value.Commit)), runs, notes) : [];
        var script = new ScriptReport(cases.Count, compared, matched, skipped, mismatches, problems, decided.Count == 0 ? 0 : Math.Round(decided.Average(), 4));
        return new EvalReport(script, models, notes);
    }

    private List<ModelMetrics> ModelRuns(Dictionary<string, (EvalCase Case, string Folder, string Commit)> cases, string runs, List<string> notes)
    {
        var all = new List<ModelMetrics>();
        foreach (var labelFolder in Directory.GetDirectories(runs).Order(StringComparer.Ordinal))
        {
            var label = Path.GetFileName(labelFolder);
            var (tool, model, vendor) = ReadLabel(labelFolder);
            var observations = new List<Observation>();
            var usages = new List<RunUsage>();
            var durations = new List<double>();
            var costs = new List<double>();
            var runCount = 0;

            foreach (var caseFolder in Directory.GetDirectories(labelFolder).Order(StringComparer.Ordinal))
            {
                if (!cases.TryGetValue(Path.GetFileName(caseFolder), out var item))
                {
                    notes.Add($"{label}: the folder {Path.GetFileName(caseFolder)} is not a case and was ignored.");
                    continue;
                }

                foreach (var runFolder in Directory.GetDirectories(caseFolder).Order(StringComparer.Ordinal))
                {
                    var answers = Path.Combine(runFolder, "answers.json");
                    if (!File.Exists(answers) || !int.TryParse(Path.GetFileName(runFolder), out var number))
                    {
                        continue;
                    }

                    runCount++;
                    var results = Audit(item.Folder, item.Case.Type, new AuditOptions(item.Folder, item.Case.Type, null, null, null, false, AnswersFile: answers));
                    notes.AddRange(results.Errors.Select(e => $"{label}/{item.Case.Id}/{number}: {e}"));
                    foreach (var (check, truth) in item.Case.ModelTruth)
                    {
                        var report = results.Checks.Single(c => c.Id == check);
                        observations.Add(new Observation(item.Case.Id, check, number, truth, Format(report.Result)));
                    }

                    var (usage, problem) = RunUsage.Read(Path.Combine(runFolder, "usage.json"));
                    if (problem is not null)
                    {
                        notes.Add(problem);
                    }

                    usages.Add(usage);
                    if (usage.DurationSeconds is { } duration)
                    {
                        durations.Add(duration);
                    }

                    if (usage.CostUsd is { } cost)
                    {
                        costs.Add(cost);
                    }
                }
            }

            if (runCount == 0)
            {
                continue;
            }

            var (detected, missed, falsePositives, correctPasses, notVerified, agreement) = Metrics.Compare(observations);
            var measured = usages.Where(u => u.Available && !u.Estimate).ToList();
            var estimated = usages.Where(u => u.Available && u.Estimate).ToList();
            all.Add(new ModelMetrics(
                label, tool, model, vendor, runCount, observations.Count, detected, missed, falsePositives, correctPasses, notVerified,
                Metrics.ChangedBetweenRuns(observations), Metrics.Seeded(observations), agreement,
                durations.Count == runCount ? $"{durations.Average():0.#} s per run" : "not available",
                costs.Count == runCount ? $"{costs.Average():0.####} USD per run" : "not available",
                measured.Count == 0 ? null : Sum(measured),
                estimated.Count == 0 ? null : Sum(estimated),
                measured.Count == runCount ? "measured" : measured.Count == 0 ? "not available" : "partly available",
                measured.Count == runCount ? Math.Round((double)measured.Sum(u => u.Output) / runCount, 1) : null));
        }

        return all;
    }

    private static TokenTotals Sum(List<RunUsage> usages) =>
        new(usages.Sum(u => u.Input), usages.Sum(u => u.Output), usages.Sum(u => u.CacheRead), usages.Sum(u => u.CacheCreation), usages.Sum(u => u.Total));

    private static (string Tool, string Model, string Vendor) ReadLabel(string folder)
    {
        var file = Path.Combine(folder, "label.json");
        if (!File.Exists(file))
        {
            return ("unknown", "unknown", "unknown");
        }

        using var document = JsonDocument.Parse(File.ReadAllText(file));
        string Get(string name) => document.RootElement.TryGetProperty(name, out var value) ? value.GetString() ?? "unknown" : "unknown";
        return (Get("tool"), Get("model"), Get("vendor"));
    }

    private static AuditResults Audit(string folder, string type, AuditOptions options)
    {
        var checklist = ChecklistLoader.LoadEmbedded();
        var runner = new AuditRunner(checklist, CheckRegistry.ScriptChecks, new ProcessRunner());
        return runner.Run(options with { Repository = folder, Type = type }).Results;
    }

    public static string ToJson(EvalReport report) => JsonSerializer.Serialize(report, Json) + "\n";
}
