using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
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

/// <summary>Replaces every process with a scripted answer.</summary>
public sealed class FakeRunner(Func<string, IReadOnlyList<string>, ProcessResult?>? answer = null) : IProcessRunner
{
    public List<string> Calls { get; } = [];

    public ProcessResult Run(string tool, IReadOnlyList<string> arguments, string? workingDirectory = null)
    {
        Calls.Add($"{tool} {string.Join(' ', arguments)}");
        return answer?.Invoke(tool, arguments) ?? new ProcessResult(0, "", "");
    }
}

/// <summary>A real git repository, isolated from the configuration of this machine.</summary>
public sealed class FixtureRepository : IDisposable
{
    private static readonly string EmptyConfiguration = CreateEmptyConfiguration();

    private readonly ProcessRunner _git = new();
    private readonly TempFolder _folder = new();

    public FixtureRepository()
    {
        Git("init", "--quiet", "--initial-branch=main");
    }

    public string Path => _folder.Path;

    public void Write(string file, string content = "x") => _folder.Write(file, content);

    public string Commit(string message = "chore: fixture", string email = "test@example.com")
    {
        Git("add", "--all");
        Git("-c", "user.name=Test", "-c", $"user.email={email}", "commit", "--quiet", "--allow-empty", "-m", message);
        return Git("rev-parse", "HEAD").Trim();
    }

    public string Git(params string[] arguments)
    {
        var result = _git.Run("git", arguments, Path);
        Assert.True(result.ExitCode == 0, result.Error);
        return result.Output;
    }

    public void Dispose() => _folder.Dispose();

    private static string CreateEmptyConfiguration()
    {
        var file = System.IO.Path.Combine(Directory.CreateTempSubdirectory("repo-auditor-git-").FullName, "config");
        File.WriteAllText(file, "[core]\n\tautocrlf = false\n");
        Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", file);
        Environment.SetEnvironmentVariable("GIT_CONFIG_NOSYSTEM", "1");
        return file;
    }
}

public static class Fixtures
{
    public static ChecklistDefinition Checklist { get; } = ChecklistLoader.LoadEmbedded();

    public static CheckDefinition Definition(string id) => Checklist.Checks.Single(c => c.Id == id);

    public static AuditContext Context(
        RepositorySnapshot snapshot,
        IProcessRunner? processes = null,
        string clone = "clone",
        string mirror = "mirror",
        string workspace = "workspace",
        AuditorConfiguration? configuration = null,
        GitHubRepository? gitHub = null,
        Func<IReadOnlyList<string>, BuildSession>? build = null)
    {
        processes ??= new FakeRunner();
        return new AuditContext(
            Checklist.Execution,
            configuration ?? new AuditorConfiguration(),
            snapshot,
            clone,
            mirror,
            workspace,
            new GitClient(processes),
            new GitHubClient(processes, gitHub),
            processes,
            build);
    }

    public static CheckOutcome Run(string id, params (string File, string Content)[] files) => RunAs("app", id, files);

    public static CheckOutcome RunAs(string type, string id, params (string File, string Content)[] files) =>
        RunWith(type, id, null, files).Outcome;

    public static (CheckOutcome Outcome, AuditContext Context) RunWith(
        string type, string id, AuditorConfiguration? configuration, params (string File, string Content)[] files)
    {
        using var folder = new TempFolder();
        foreach (var (file, content) in files)
        {
            folder.Write(file, content);
        }

        var snapshot = new RepositorySnapshot(folder.Path, files.Select(f => f.File));
        var context = Context(snapshot, configuration: configuration, gitHub: new GitHubRepository("owner", "name"));
        var check = CheckRegistry.ScriptChecks(context).Single(c => c.Id == id);
        return (check.Run(snapshot, Definition(id), type), context);
    }
}
