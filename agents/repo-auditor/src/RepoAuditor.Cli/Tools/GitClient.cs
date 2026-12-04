namespace RepoAuditor.Cli.Tools;

public sealed class CloneException(string message) : Exception(message);

public sealed class GitClient(IProcessRunner runner)
{
    /// <summary>Clones from scratch. Symbolic links become plain files, so nothing outside the clone is read.</summary>
    public void Clone(string repository, string? branch, string destination)
    {
        List<string> arguments = ["clone", "--quiet", "-c", "core.autocrlf=false", "-c", "core.symlinks=false", "-c", "core.longpaths=true"];
        if (branch is not null)
        {
            arguments.AddRange(["--branch", branch]);
        }

        arguments.AddRange(["--", repository, destination]);
        var result = runner.Run("git", arguments);
        if (result.ExitCode != 0)
        {
            throw new CloneException($"git clone failed: {result.Error.Trim()}");
        }
    }

    public string HeadCommit(string clone) => Read(clone, "rev-parse", "HEAD").Trim();

    public string Branch(string clone) => Read(clone, "rev-parse", "--abbrev-ref", "HEAD").Trim();

    public IReadOnlyList<string> TrackedFiles(string clone) => Read(clone, "ls-files", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries);

    private string Read(string clone, params string[] arguments)
    {
        var result = runner.Run("git", arguments, clone);
        return result.ExitCode == 0
            ? result.Output
            : throw new CloneException($"git {arguments[0]} failed: {result.Error.Trim()}");
    }
}
