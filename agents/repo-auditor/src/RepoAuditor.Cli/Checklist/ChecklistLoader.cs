using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace RepoAuditor.Cli.Checklist;

public static class ChecklistLoader
{
    private static readonly Dictionary<string, string[]> IssueFields = new()
    {
        ["debt"] = ["hurts", "cost", "risk", "priority"],
        ["bug"] = ["expected", "impact", "cost"],
    };

    public static ChecklistDefinition LoadEmbedded()
    {
        using var stream = typeof(ChecklistLoader).Assembly.GetManifestResourceStream("checklist.yaml")
            ?? throw new ChecklistException("The embedded checklist is missing.");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    public static ChecklistDefinition Parse(string yaml)
    {
        var deserializer = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build();
        ChecklistDefinition checklist;
        try
        {
            checklist = deserializer.Deserialize<ChecklistDefinition>(yaml)
                ?? throw new ChecklistException("The checklist is empty.");
        }
        catch (YamlException exception)
        {
            throw new ChecklistException($"The checklist is not valid: {exception.Message}");
        }

        Validate(checklist);
        return checklist;
    }

    private static void Validate(ChecklistDefinition checklist)
    {
        var ids = checklist.Checks.Select(c => c.Id).ToList();
        Require(ids.Count == ids.Distinct().Count(), "Check IDs must be unique.");
        Require(checklist.Criteria.Sum(c => c.Weight) == 100, "Criterion weights must add up to 100.");
        Require(ids.Contains(checklist.SecretScanCheck), "The secret scan check does not exist.");

        foreach (var check in checklist.Checks)
        {
            Require(check.Kind is CheckDefinition.Script or CheckDefinition.Mixed or CheckDefinition.Model, $"{check.Id}: unknown kind.");
            Require(check.Priority is "P0" or "P1" or "P2", $"{check.Id}: unknown priority.");
            Require(checklist.Criteria.Any(c => c.Id == check.CriterionId), $"{check.Id}: unknown criterion.");

            if (check.Priority == "P2")
            {
                continue;
            }

            Require(check.Issue is not null, $"{check.Id}: an issue template is required for P0 and P1.");
            Require(IssueFields.TryGetValue(check.Issue!.Form, out var fields), $"{check.Id}: unknown issue form.");
            Require(fields!.All(check.Issue.Fields.ContainsKey), $"{check.Id}: the issue template lacks fields.");
        }

        var modelChecks = checklist.Checks.Where(c => c.Kind != CheckDefinition.Script).Select(c => c.Id).Order().ToList();
        var documented = checklist.ModelParts.Select(p => p.Id).Order().ToList();
        Require(modelChecks.SequenceEqual(documented), "Every check that uses a model, and only those, needs a model part.");
        Require(
            checklist.ModelParts.All(p => p.Definition.Trim().Length > 0 && p.Reason.Trim().Length > 0),
            "Every model part needs a definition and a reason.");

        foreach (var type in checklist.RepositoryTypes)
        {
            Require(type.NotApplicable.All(ids.Contains), $"{type.Id}: unknown check in notApplicable.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new ChecklistException(message);
        }
    }
}
