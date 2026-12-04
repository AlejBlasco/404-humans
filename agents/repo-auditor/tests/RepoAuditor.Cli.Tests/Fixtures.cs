using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

/// <summary>A throwaway folder with the files of a fixture repository.</summary>
public sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("repo-auditor-test-").FullName;

    public string Write(string file, string content = "x")
    {
        var full = System.IO.Path.Combine(Path, file);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Path, recursive: true);
    }
}

public static class Fixtures
{
    public static ChecklistDefinition Checklist { get; } = ChecklistLoader.LoadEmbedded();

    public static CheckOutcome Run(string id, params (string File, string Content)[] files) => RunAs("app", id, files);

    public static CheckOutcome RunAs(string type, string id, params (string File, string Content)[] files)
    {
        using var folder = new TempFolder();
        foreach (var (file, content) in files)
        {
            folder.Write(file, content);
        }

        var check = CheckRegistry.ScriptChecks().Single(c => c.Id == id);
        var snapshot = new RepositorySnapshot(folder.Path, files.Select(f => f.File));
        return check.Run(snapshot, Checklist.Checks.Single(c => c.Id == id), type);
    }

    /// <summary>A real git repository with one commit, isolated from the configuration of this machine.</summary>
    public static void Commit(TempFolder folder)
    {
        var empty = folder.Write(".git-test-config", "");
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", empty);
        Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
        var git = new ProcessRunner();
        foreach (var arguments in new string[][]
        {
            ["init", "--quiet", "--initial-branch=main"],
            ["add", "--all", "--", ".", ":!.git-test-config"],
            ["-c", "user.name=Test", "-c", "user.email=test@example.com", "commit", "--quiet", "-m", "chore: fixture"],
        })
        {
            var result = git.Run("git", arguments, folder.Path);
            Assert.True(result.ExitCode == 0, result.Error);
        }
    }
}
