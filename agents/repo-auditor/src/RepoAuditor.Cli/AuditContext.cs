using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Reporting;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli;

/// <summary>What the checks of one audit share.</summary>
public sealed class AuditContext(
    ExecutionSettings execution,
    AuditorConfiguration configuration,
    RepositorySnapshot snapshot,
    string clone,
    string mirror,
    string workspace,
    GitClient git,
    GitHubClient gitHub,
    IProcessRunner processes,
    Func<IReadOnlyList<string>, BuildSession>? build) : IDisposable
{
    private BuildSession? _session;

    public ExecutionSettings Execution => execution;

    public AuditorConfiguration Configuration => configuration;

    public RepositorySnapshot Snapshot => snapshot;

    /// <summary>The working copy that file and history checks read.</summary>
    public string Clone => clone;

    /// <summary>A bare clone with every ref.</summary>
    public string Mirror => mirror;

    public string Workspace => workspace;

    public GitClient Git => git;

    public GitHubClient GitHub => gitHub;

    public IProcessRunner Processes => processes;

    public bool CodeExecutionAllowed => build is not null;

    /// <summary>How the audited code ran, or null when it did not run.</summary>
    public string? HowCodeRan => _session?.HowItRuns;

    /// <summary>Stops whatever the session started to run the audited code.</summary>
    public void Dispose() => _session?.Dispose();

    public List<string> Observations { get; } = [];

    public List<AppliedExclusion> AppliedExclusions { get; } = [];

    public const string ExecutionNotAllowed = "Needs --allow-code-execution, which builds and runs the audited code.";

    /// <summary>A shared session over its own clean clone, so that builds never touch the files that are read.</summary>
    public BuildSession Build() =>
        _session ??= build is not null
            ? build(execution.EnvironmentSignals)
            : throw new ToolUnavailableException(ExecutionNotAllowed);

    /// <summary>Validation scripts that the auditor configuration declares for the audited repository.</summary>
    public IReadOnlyList<string> DeclaredValidationScripts() =>
        configuration.ValidationScripts
            .Where(v => string.Equals(v.Repository, gitHub.Repository?.ToString(), StringComparison.OrdinalIgnoreCase))
            .Select(v => v.Command)
            .ToList();

    /// <summary>History from a shallow source would make history checks pass on missing data.</summary>
    public void RequireFullHistory()
    {
        if (git.IsShallow(mirror))
        {
            throw new ToolUnavailableException("The source is a shallow clone, so its history is incomplete.");
        }
    }
}
