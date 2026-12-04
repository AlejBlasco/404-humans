using System.Text.Json;
using System.Text.RegularExpressions;

namespace RepoAuditor.Cli.Tools;

/// <summary>The owner and name of a repository hosted on GitHub.</summary>
public sealed partial record GitHubRepository(string Owner, string Name)
{
    public override string ToString() => $"{Owner}/{Name}";

    public static GitHubRepository? FromUrl(string? url)
    {
        var match = url is null ? null : UrlPattern().Match(url.Trim());
        if (match is not { Success: true })
        {
            return null;
        }

        var (owner, name) = (match.Groups["owner"].Value, match.Groups["name"].Value);
        return owner is "." or ".." || name is "." or ".." ? null : new GitHubRepository(owner, name);
    }

    [GeneratedRegex(
        @"^(?:https?://(?:[^/@\s]+@)?github\.com/|ssh://git@github\.com/|git@github\.com:)(?<owner>[A-Za-z0-9_.-]+)/(?<name>[A-Za-z0-9_.-]+?)(?:\.git)?/?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex UrlPattern();
}

/// <summary>Reads GitHub through the GitHub CLI. It only sends read requests.</summary>
public sealed class GitHubClient(IProcessRunner runner, GitHubRepository? repository)
{
    public GitHubRepository? Repository => repository;

    /// <summary>Reads a path below the repository, for example "releases?per_page=100".</summary>
    public JsonElement Get(string path)
    {
        if (repository is null)
        {
            throw new ToolUnavailableException("The audited repository is not hosted on GitHub.");
        }

        var url = path.Length == 0 ? $"repos/{repository}" : $"repos/{repository}/{path}";
        var result = runner.Run("gh", ["api", "--method", "GET", url]);
        if (result.ExitCode != 0)
        {
            throw new ToolUnavailableException($"GitHub could not be read ({url}): {result.Error.Trim().Split('\n')[0]}");
        }

        try
        {
            using var document = JsonDocument.Parse(result.Output);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new ToolUnavailableException($"GitHub returned an answer that cannot be read ({url}).");
        }
    }
}
