namespace RepoAuditor.Cli.Checks;

public static class CheckRegistry
{
    public static IReadOnlyList<ICheck> ScriptChecks(AuditContext context) =>
    [
        DocumentPresenceCheck.Architecture(),
        new ProjectCycleCheck(),
        new BuildWarningsCheck(context),
        new FormatCheck(context),
        new LeftoverCodeCheck(),
        new TestsPassCheck(context),
        new StableTestsCheck(context),
        DocumentPresenceCheck.Decisions(),
        DocumentPresenceCheck.Limitations(),
        new SecretScanCheck(context),
        new AuthorAddressCheck(context),
        new VulnerableDependenciesCheck(context),
        new PullRequestWorkflowCheck(),
        new DefaultBranchRunsCheck(context),
        new PipelineContentCheck(context.DeclaredValidationScripts(), context.Observations.Add),
        new AutomaticAnalysisCheck(),
        new StartInstructionsCheck(context),
        new ReadmeShowcaseCheck(),
        new RepositoryMetadataCheck(context),
        new ConventionalCommitsCheck(context),
        new VersionedReleaseCheck(context),
        new LinkedChangesCheck(context),
        new ReproducibleEnvironmentCheck(),
        new ObservabilityCheck(),
    ];
}
