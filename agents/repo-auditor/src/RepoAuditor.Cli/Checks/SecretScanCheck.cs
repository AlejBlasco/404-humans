using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Checks;

/// <summary>SEC-1: no secrets in any ref. Only the exclusions of the auditor configuration apply.</summary>
public sealed class SecretScanCheck(AuditContext context) : ICheck
{
    public string Id => "SEC-1";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        context.RequireFullHistory();
        var ignored = repository.Matching(definition.List("repositorySettingFiles")).ToList();
        if (ignored.Count > 0)
        {
            context.Observations.Add($"Secret scan settings of the audited repository were ignored: {string.Join(", ", ignored)}.");
        }

        var scan = new GitleaksClient(context.Processes).Scan(context.Mirror, context.Workspace, definition.List("containerImage").Single());

        var identity = context.GitHub.Repository?.ToString();
        var exclusions = context.Configuration.SecretScan.Exclusions
            .Where(e => string.Equals(e.Repository, identity, StringComparison.OrdinalIgnoreCase))
            .GroupBy(e => e.Fingerprint, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Reason, StringComparer.Ordinal);
        if (identity is null && context.Configuration.SecretScan.Exclusions.Count > 0)
        {
            context.Observations.Add("No exclusion was applied: the audited repository has no GitHub name to match them.");
        }

        var remaining = new List<SecretFinding>();
        foreach (var finding in scan.Findings.OrderBy(f => f.Fingerprint, StringComparer.Ordinal))
        {
            if (exclusions.TryGetValue(finding.Fingerprint, out var reason))
            {
                context.AppliedExclusions.Add(new AppliedExclusion(finding.Fingerprint, reason));
            }
            else
            {
                remaining.Add(finding);
            }
        }

        var unused = exclusions.Count - context.AppliedExclusions.Count;
        if (unused > 0)
        {
            context.Observations.Add($"{unused} configured exclusions matched no finding.");
        }

        if (remaining.Count > 0)
        {
            context.Observations.Add(
                $"SEC-1: rotate any real secret. Only after verifying a false positive, add it to secretScan.exclusions in the auditor configuration with repository {identity ?? "owner/name"}, its fingerprint and the reason.");
        }

        return remaining.Count > 0
            ? CheckOutcome.Fail(remaining
                .Select(f => new Evidence($"{f.File}:{f.Line}", $"rule {f.Rule}, fingerprint {f.Fingerprint}"))
                .ToList())
            : CheckOutcome.Pass(new Evidence(
                "all refs",
                $"{scan.Scanner} reported {scan.Findings.Count} results, {context.AppliedExclusions.Count} excluded by the auditor"));
    }
}
