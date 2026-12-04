namespace RepoAuditor.Cli.Tools;

public static class ToolVersions
{
    private static readonly string[] Tools = ["git", "dotnet", "gh", "gitleaks", "docker", "npm"];

    public static IReadOnlyDictionary<string, string> Read(IProcessRunner runner)
    {
        var versions = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var tool in Tools)
        {
            try
            {
                var command = tool == "npm" && OperatingSystem.IsWindows() ? "npm.cmd" : tool;
                var result = runner.Run(command, [tool == "gitleaks" ? "version" : "--version"]);
                versions[tool] = result.ExitCode == 0 ? result.Output.Split('\n')[0].Trim() : "not available";
            }
            catch (ToolUnavailableException)
            {
                versions[tool] = "not available";
            }
        }

        return versions;
    }
}
