using System.Text.Json;
using System.Text.RegularExpressions;
using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Reporting;

namespace RepoAuditor.Cli.Model;

/// <summary>
/// The result of reading the answers of a model. An answer that does not match the schema, or cites
/// evidence that is not in the audited commit, gives <c>not verified</c> (ADR 0003).
/// </summary>
public sealed class AnswerSet
{
    public const string NoAnswer = "The model gave no answer.";

    public string? Model { get; init; }

    /// <summary>One outcome per answered check. A rejected answer is a not verified outcome.</summary>
    public Dictionary<string, CheckOutcome> Outcomes { get; } = [];

    /// <summary>Why an answer or the whole file was not used. They are reported as errors.</summary>
    public List<string> Problems { get; } = [];

    /// <summary>The reason of a check with no outcome.</summary>
    public string MissingReason { get; init; } = NoAnswer;

    public static AnswerSet None() => new();
}

public static partial class ModelAnswers
{
    public const int SchemaVersion = 1;
    public const int MaximumReasonWords = 20;
    public const int MaximumEvidence = 10;

    private static readonly string[] FileKeys = ["schemaVersion", "commit", "model", "answers"];
    private static readonly string[] AnswerKeys = ["id", "result", "evidence", "reason"];

    public static AnswerSet Read(string json, ChecklistDefinition checklist, string type, RepositorySnapshot snapshot, string commit)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            return Rejected($"The answers file is not valid JSON: {exception.Message}");
        }

        using (document)
        {
            return ReadFile(document.RootElement, checklist, type, snapshot, commit);
        }
    }

    private static AnswerSet ReadFile(JsonElement root, ChecklistDefinition checklist, string type, RepositorySnapshot snapshot, string commit)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Rejected("The answers file must be a JSON object.");
        }

        var unknown = root.EnumerateObject().Select(p => p.Name).Except(FileKeys).FirstOrDefault();
        if (unknown is not null)
        {
            return Rejected($"The answers file has an unknown property: {Printable(unknown)}.");
        }

        if (!root.TryGetProperty("schemaVersion", out var version) || !version.TryGetInt32(out var number) || number != SchemaVersion)
        {
            return Rejected($"The answers file needs schemaVersion {SchemaVersion}.");
        }

        if (!root.TryGetProperty("commit", out var cited) || cited.ValueKind != JsonValueKind.String || cited.GetString() != commit)
        {
            return Rejected($"The answers refer to another commit than the audited one ({commit}).");
        }

        if (!root.TryGetProperty("model", out var model) || model.ValueKind != JsonValueKind.String || !ValidName(model.GetString()!))
        {
            return Rejected("The answers file needs the name of the model, up to 100 characters.");
        }

        if (!root.TryGetProperty("answers", out var answers) || answers.ValueKind != JsonValueKind.Array)
        {
            return Rejected("The answers file needs a list of answers.");
        }

        var set = new AnswerSet { Model = model.GetString() };
        var seen = new HashSet<string>();
        var applicable = checklist.Checks
            .Where(c => c.Kind != CheckDefinition.Script && !checklist.RepositoryTypes.Single(t => t.Id == type).NotApplicable.Contains(c.Id))
            .Select(c => c.Id)
            .ToHashSet();

        foreach (var answer in answers.EnumerateArray())
        {
            var id = answer.ValueKind == JsonValueKind.Object && answer.TryGetProperty("id", out var idElement) && idElement.ValueKind == JsonValueKind.String
                ? idElement.GetString()!
                : null;
            if (id is null)
            {
                set.Problems.Add("An answer without a check ID was ignored.");
                continue;
            }

            var known = checklist.Checks.SingleOrDefault(c => c.Id == id);
            if (known is null || known.Kind == CheckDefinition.Script || !applicable.Contains(id))
            {
                set.Problems.Add($"The answer for {Printable(id)} was ignored: it is not a check that a model judges in this audit.");
                continue;
            }

            if (!seen.Add(id))
            {
                set.Outcomes[id] = CheckOutcome.NotVerified("The model answered this check more than once.");
                set.Problems.Add($"{id}: answered more than once.");
                continue;
            }

            var (outcome, problem) = ReadAnswer(answer, snapshot);
            set.Outcomes[id] = outcome;
            if (problem is not null)
            {
                set.Problems.Add($"{id}: {problem}");
            }
        }

        return set;
    }

    private static (CheckOutcome Outcome, string? Problem) ReadAnswer(JsonElement answer, RepositorySnapshot snapshot)
    {
        static (CheckOutcome, string?) Reject(string problem) => (CheckOutcome.NotVerified($"Answer rejected: {problem}"), problem);

        var unknown = answer.EnumerateObject().Select(p => p.Name).Except(AnswerKeys).FirstOrDefault();
        if (unknown is not null)
        {
            return Reject($"unknown property {Printable(unknown)}");
        }

        var result = answer.TryGetProperty("result", out var resultElement) && resultElement.ValueKind == JsonValueKind.String
            ? resultElement.GetString()
            : null;
        if (result is not ("pass" or "fail" or "not_verified"))
        {
            return Reject("the result must be pass, fail or not_verified");
        }

        var locations = new List<string>();
        if (answer.TryGetProperty("evidence", out var evidence))
        {
            if (evidence.ValueKind != JsonValueKind.Array || evidence.GetArrayLength() > MaximumEvidence)
            {
                return Reject($"evidence must be a list of at most {MaximumEvidence} items");
            }

            foreach (var item in evidence.EnumerateArray())
            {
                var problem = item.ValueKind == JsonValueKind.String ? CheckLocation(item.GetString()!, snapshot) : "evidence must be text";
                if (problem is not null)
                {
                    return Reject(problem);
                }

                locations.Add(item.GetString()!);
            }
        }

        string? reason = null;
        if (answer.TryGetProperty("reason", out var reasonElement))
        {
            if (reasonElement.ValueKind != JsonValueKind.String)
            {
                return Reject("the reason must be text");
            }

            reason = Words(reasonElement.GetString()!);
        }

        switch (result)
        {
            case "not_verified":
                return locations.Count > 0 || reason is not null
                    ? Reject("a not_verified answer has no evidence and no reason")
                    : (CheckOutcome.NotVerified("The model could not decide."), null);
            case "pass":
                return reason is not null
                    ? Reject("only a failure has a reason")
                    : locations.Count == 0
                        ? Reject("a pass needs evidence")
                        : (CheckOutcome.Pass([.. locations.Select(l => new Evidence(l, "cited by the model"))]), null);
            default:
                if (locations.Count == 0)
                {
                    return Reject("a failure needs evidence");
                }

                if (string.IsNullOrWhiteSpace(reason) || reason.Split(' ').Length > MaximumReasonWords)
                {
                    return Reject($"a failure needs a reason of {MaximumReasonWords} words at most");
                }

                return (CheckOutcome.Fail([.. locations.Select(l => new Evidence(l, Redactor.Clean(reason)))]), null);
        }
    }

    /// <summary>Evidence is <c>path:line</c> of a tracked file, with a line that exists.</summary>
    private static string? CheckLocation(string location, RepositorySnapshot snapshot)
    {
        var match = LocationPattern().Match(location);
        if (!match.Success)
        {
            return $"evidence must look like path:line, not {Printable(location)}";
        }

        var path = match.Groups["path"].Value;
        if (!snapshot.Contains(path))
        {
            return $"{Printable(path)} is not a file of the audited commit";
        }

        var lines = snapshot.ReadLines(path);
        var count = lines.Count > 0 && lines[^1].Length == 0 ? lines.Count - 1 : lines.Count;
        return int.TryParse(match.Groups["line"].Value, out var line) && line >= 1 && line <= count
            ? null
            : $"{Printable(path)} has no line {Printable(match.Groups["line"].Value)}";
    }

    private static AnswerSet Rejected(string problem)
    {
        var set = new AnswerSet { MissingReason = "The answers file was rejected. See errors." };
        set.Problems.Add(problem);
        return set;
    }

    // Single line, no control characters, so that text of a model cannot shape a report.
    private static string Words(string text) =>
        string.Join(' ', new string([.. text.Where(c => !char.IsControl(c) || char.IsWhiteSpace(c))]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static bool ValidName(string name) => name.Length is > 0 and <= 100 && name.All(c => !char.IsControl(c));

    private static string Printable(string text)
    {
        var clean = Words(text);
        return clean.Length > 60 ? $"'{clean[..60]}...'" : $"'{clean}'";
    }

    [GeneratedRegex(@"^(?<path>[^\\:]+):(?<line>\d+)$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LocationPattern();
}
