using RepoAuditor.Cli.Checklist;

namespace RepoAuditor.Cli.Checks;

/// <summary>CI-1: a workflow runs on pull requests.</summary>
public sealed class PullRequestWorkflowCheck : ICheck
{
    public string Id => "CI-1";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var set = WorkflowSet.Read(repository);
        var found = set.Workflows.Where(w => w.RunsOnPullRequest).Select(w => new Evidence(w.File, "runs on pull requests")).ToList();
        if (found.Count > 0)
        {
            return CheckOutcome.Pass(found);
        }

        return set.Unreadable.Count > 0
            ? CheckOutcome.NotVerified($"Workflows that cannot be read: {string.Join(", ", set.Unreadable)}")
            : CheckOutcome.Fail(new Evidence(".github/workflows", "no workflow runs on pull requests"));
    }
}

/// <summary>CI-3: pull request workflows build and test, or validate documentation.</summary>
public sealed class PipelineContentCheck(IReadOnlyList<string> declaredScripts, Action<string> observe) : ICheck
{
    public string Id => "CI-3";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var set = WorkflowSet.Read(repository);
        var workflows = set.Workflows.Where(w => w.RunsOnPullRequest).ToList();
        var steps = workflows.SelectMany(w => w.Steps).ToList();

        Evidence[] evidence;
        if (repositoryType == "kit-docs")
        {
            var validation = Find(steps, definition.List("documentationSignals"));
            if (validation is null && Find(steps, declaredScripts) is { } declared)
            {
                observe($"CI-3 counted a validation script declared in the auditor configuration: {declared.Detail}.");
                validation = declared;
            }

            evidence = validation is null ? [] : [validation];
        }
        else
        {
            var test = Find(steps, definition.List("testCommands"));
            // A test command builds too, unless it is told not to.
            var build = Find(steps, definition.List("buildCommands"))
                ?? Find(steps.Where(s => !s.Text.Contains("--no-build", StringComparison.Ordinal)), definition.List("testCommands"));
            evidence = test is null || build is null ? [] : [build, test];
        }

        if (evidence.Length > 0)
        {
            return CheckOutcome.Pass(evidence);
        }

        if (set.Unreadable.Count > 0 || workflows.Any(w => w.CallsOtherWorkflows))
        {
            return CheckOutcome.NotVerified("Some steps are in workflows that cannot be read or are called from another workflow.");
        }

        return CheckOutcome.Fail(new Evidence(
            ".github/workflows",
            repositoryType == "kit-docs"
                ? "no pull request workflow validates links or format; a script of the repository counts only if the auditor configuration declares it under validationScripts"
                : "no pull request workflow both builds and tests"));
    }

    private static Evidence? Find(IEnumerable<WorkflowStep> steps, IReadOnlyList<string> signals) =>
        (from step in steps
         from signal in signals
         where step.Text.Contains(signal, StringComparison.OrdinalIgnoreCase)
         select new Evidence($"{step.File}:{step.Line}", signal)).FirstOrDefault();
}

/// <summary>CI-4: automatic analysis is configured.</summary>
public sealed class AutomaticAnalysisCheck : ICheck
{
    public string Id => "CI-4";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var evidence = repository.Matching(definition.List("files")).Select(f => new Evidence(f, "configuration file")).ToList();
        var set = WorkflowSet.Read(repository);
        evidence.AddRange(
            from step in set.Workflows.SelectMany(w => w.Steps)
            from signal in definition.List("signals")
            where step.Text.Contains(signal, StringComparison.OrdinalIgnoreCase)
            select new Evidence($"{step.File}:{step.Line}", signal));

        if (evidence.Count > 0)
        {
            return CheckOutcome.Pass(evidence);
        }

        return set.Unreadable.Count > 0
            ? CheckOutcome.NotVerified($"Workflows that cannot be read: {string.Join(", ", set.Unreadable)}")
            : CheckOutcome.Fail(new Evidence(".github", "no Dependabot, CodeQL or linter configuration"));
    }
}
