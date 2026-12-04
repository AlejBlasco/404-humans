using System.Text.RegularExpressions;
using RepoAuditor.Cli.Checklist;

namespace RepoAuditor.Cli.Checks;

/// <summary>DEP-1, script part: collects evidence. Only a model can judge it.</summary>
public sealed class ReproducibleEnvironmentCheck : ICheck
{
    public string Id => "DEP-1";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var evidence = repository.Matching(definition.List("files")).Select(f => new Evidence(f, "environment definition")).ToList();
        return CheckOutcome.NotVerified(Signals.Reason(evidence.Count), evidence);
    }
}

/// <summary>DEP-3, script part: collects evidence. Only a model can judge it.</summary>
public sealed class ObservabilityCheck : ICheck
{
    private const int MaximumEvidence = 10;

    public string Id => "DEP-3";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var packages = new Regex($@"PackageReference\s+Include=""(?:{string.Join('|', definition.List("packages").Select(Regex.Escape))})");
        var signals = definition.List("codeSignals");

        var evidence = Find(repository, ["**/*.csproj", "**/Directory.Packages.props"], packages.IsMatch, "logging or telemetry package")
            .Concat(Find(repository, ["**/*.cs"], line => signals.Any(s => line.Contains(s, StringComparison.Ordinal)), "health check"))
            .Take(MaximumEvidence)
            .ToList();

        return CheckOutcome.NotVerified(Signals.Reason(evidence.Count), evidence);
    }

    private static IEnumerable<Evidence> Find(RepositorySnapshot repository, string[] files, Func<string, bool> matches, string detail) =>
        from file in repository.Matching(files)
        from line in repository.ReadLines(file).Select((text, index) => (text, number: index + 1))
        where matches(line.text)
        select new Evidence($"{file}:{line.number}", detail);
}

internal static class Signals
{
    public static string Reason(int count) =>
        count > 0 ? "Signals were collected. Judging them needs a model." : "No signal of the closed list was found.";
}
