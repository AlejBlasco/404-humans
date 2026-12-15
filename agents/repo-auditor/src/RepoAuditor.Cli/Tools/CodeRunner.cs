namespace RepoAuditor.Cli.Tools;

/// <summary>What the code that a command runs may reach. Restore needs the package hosts; nothing else needs a network.</summary>
public enum CodeNetwork
{
    None,
    PackageHosts,
}

/// <summary>
/// The only way the audited code is started. A runner decides where it runs, so a check never knows whether
/// the code ran on this machine or somewhere that limits it ([ADR 0011](../../../../docs/adr/0011-isolated-execution.md)).
/// </summary>
public interface ICodeRunner : IDisposable
{
    /// <summary>How the code runs, for the report.</summary>
    string Description { get; }

    ProcessResult Dotnet(CodeNetwork network, IReadOnlyList<string> arguments);

    /// <summary>The folder for test reports, as the code sees it. <paramref name="hostFolder"/> is a folder inside the reports folder.</summary>
    string ReportsPath(string hostFolder);
}

/// <summary>Runs the code on this machine, with its user, files and network. Only for code that you trust.</summary>
public sealed class HostCodeRunner(IProcessRunner runner, string folder) : ICodeRunner
{
    public string Description => "on this machine, without isolation";

    public ProcessResult Dotnet(CodeNetwork network, IReadOnlyList<string> arguments) => runner.Run("dotnet", arguments, folder);

    public string ReportsPath(string hostFolder) => hostFolder;

    public void Dispose()
    {
    }
}
