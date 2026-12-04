using System.Globalization;

namespace RepoAuditor.Cli.Tools;

public sealed class CloneException(string message) : Exception(message);

public sealed record CommitAddresses(string Commit, string Author, string Committer);

public sealed record CommitMessage(string Commit, string Subject, string Body);

public sealed record Tag(string Name, bool Annotated, string Message);

public sealed class GitClient(IProcessRunner runner)
{
    private static readonly string[] SafeSettings = ["-c", "core.autocrlf=false", "-c", "core.symlinks=false", "-c", "core.longpaths=true"];

    /// <summary>Clones every ref from scratch. History checks read this copy.</summary>
    public void Mirror(string repository, string destination) =>
        RunClone(["clone", "--quiet", "--mirror", .. SafeSettings, "--", repository, destination]);

    /// <summary>Creates a working copy. Symbolic links become plain files, so nothing outside the clone is read.</summary>
    public void Clone(string repository, string? branch, string destination)
    {
        string[] branchArguments = branch is null ? [] : ["--branch", branch];
        RunClone(["clone", "--quiet", .. SafeSettings, .. branchArguments, "--", repository, destination]);
    }

    public string HeadCommit(string clone) => Read(clone, "rev-parse", "HEAD").Trim();

    public string Branch(string clone) => Read(clone, "rev-parse", "--abbrev-ref", "HEAD").Trim();

    public bool IsShallow(string clone) => Read(clone, "rev-parse", "--is-shallow-repository").Trim() == "true";

    public IReadOnlyList<string> TrackedFiles(string clone) => Read(clone, "ls-files", "-z").Split('\0', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The origin of a local repository, as its owner configured it.</summary>
    public string? OriginUrl(string repository)
    {
        var result = runner.Run("git", ["config", "--get", "remote.origin.url"], repository);
        return result.ExitCode == 0 && result.Output.Trim().Length > 0 ? result.Output.Trim() : null;
    }

    public IReadOnlyList<CommitAddresses> Addresses(string mirror) =>
        Records(Read(mirror, "log", "--all", "--format=%H%x00%ae%x00%ce%x00"), 3)
            .Select(r => new CommitAddresses(r[0], r[1], r[2]))
            .ToList();

    public IReadOnlyList<CommitMessage> RecentCommits(string clone, int count) =>
        Records(Read(clone, "log", "--no-merges", "-n", count.ToString(CultureInfo.InvariantCulture), "--format=%H%x00%s%x00%b%x00"), 3)
            .Select(r => new CommitMessage(r[0], r[1], r[2]))
            .ToList();

    public IReadOnlyList<Tag> Tags(string mirror) =>
        Records(Read(mirror, "for-each-ref", "refs/tags", "--format=%(refname:strip=2)%00%(objecttype)%00%(contents)%00"), 3)
            .Select(r => new Tag(r[0], r[1] == "tag", r[1] == "tag" ? r[2].Trim() : ""))
            .ToList();

    /// <summary>Commits that touched the files in the days before the audited commit.</summary>
    public int CommitsTouching(string clone, IReadOnlyList<string> files, int days)
    {
        var head = DateTimeOffset.Parse(Read(clone, "log", "-1", "--format=%cI").Trim(), CultureInfo.InvariantCulture);
        var since = head.AddDays(-days).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        return Read(clone, ["log", "--format=%H", $"--since={since}", "--", .. files]).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private static IEnumerable<string[]> Records(string output, int fields)
    {
        var values = output.Split('\0');
        for (var i = 0; i + fields <= values.Length; i += fields)
        {
            // Each record after the first starts with the line break that ended the one before.
            var record = values[i..(i + fields)];
            record[0] = record[0].TrimStart('\r', '\n');
            if (record[0].Length > 0)
            {
                yield return record;
            }
        }
    }

    private void RunClone(string[] arguments)
    {
        var result = runner.Run("git", arguments);
        if (result.ExitCode != 0)
        {
            throw new CloneException($"git clone failed: {result.Error.Trim()}");
        }
    }

    private string Read(string clone, params string[] arguments)
    {
        var result = runner.Run("git", arguments, clone);
        return result.ExitCode == 0
            ? result.Output
            : throw new CloneException($"git {arguments[0]} failed: {result.Error.Trim()}");
    }
}
