namespace RepoAuditor.Cli.Checks;

public static class CheckRegistry
{
    public static IReadOnlyList<ICheck> ScriptChecks() =>
    [
        DocumentPresenceCheck.Architecture(),
        new ProjectCycleCheck(),
        new LeftoverCodeCheck(),
        DocumentPresenceCheck.Decisions(),
        DocumentPresenceCheck.Limitations(),
        new PullRequestWorkflowCheck(),
        new PipelineContentCheck(),
        new AutomaticAnalysisCheck(),
        new ReadmePathsCheck(),
        new ReadmeShowcaseCheck(),
        new ReproducibleEnvironmentCheck(),
        new ObservabilityCheck(),
    ];
}
