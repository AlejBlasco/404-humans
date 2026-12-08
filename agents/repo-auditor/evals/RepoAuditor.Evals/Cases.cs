using System.Text;
using System.Text.Json;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Evals;

/// <summary>A synthetic repository with seeded faults, and what an audit of it must say.</summary>
public sealed record EvalCase(
    string Id,
    string Description,
    string Type,
    IReadOnlyDictionary<string, string> ScriptExpected,
    IReadOnlyDictionary<string, string> ModelTruth,
    string Folder)
{
    // Secret-shaped text is built here, so that no file of this repository looks like a secret.
    private static readonly Dictionary<string, string> Placeholders = new() { ["{{SEEDED_KEY}}"] = "AKIA" + "QWERTYUIOPASDFGH" };

    public static IReadOnlyList<EvalCase> LoadAll(string folder) =>
        [.. Directory.GetDirectories(folder).Order(StringComparer.Ordinal).Where(d => File.Exists(Path.Combine(d, "case.json"))).Select(Load)];

    public static EvalCase Load(string folder)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "case.json")));
        var root = document.RootElement;
        Dictionary<string, string> Map(string name) => root.TryGetProperty(name, out var value)
            ? value.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!)
            : [];
        return new EvalCase(Path.GetFileName(folder), root.GetProperty("description").GetString()!, root.GetProperty("type").GetString()!, Map("scriptExpected"), Map("modelTruth"), folder);
    }

    /// <summary>Writes the files of the case into a new git repository with a commit that is the same on every machine.</summary>
    public string Materialize(string destination)
    {
        var source = Path.Combine(Folder, "repo");
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            // Files carry a .case suffix so that tools that read this repository do not take the seeded faults for its own.
            var relative = Path.GetRelativePath(source, file).Replace('\\', '/');
            relative = relative.EndsWith(".case", StringComparison.Ordinal) ? relative[..^5] : relative;
            var target = Path.Combine(destination, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var text = File.ReadAllText(file).ReplaceLineEndings("\n");
            foreach (var (name, value) in Placeholders)
            {
                text = text.Replace(name, value, StringComparison.Ordinal);
            }

            File.WriteAllText(target, text, new UTF8Encoding(false));
        }

        Git(destination, "init", "--quiet", "--initial-branch=main");
        Git(destination, "add", "--all");
        Git(destination, "-c", "user.name=Eval Fixture", "-c", "user.email=noreply@github.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "feat: add the case");
        return Git(destination, "rev-parse", "HEAD").Trim();
    }

    // A fixed date and no settings of the machine, so that the commit is the same everywhere.
    private static readonly Lazy<ProcessRunner> Runner = new(() =>
    {
        var config = Path.Combine(Directory.CreateTempSubdirectory("repo-auditor-evals-git-").FullName, "config");
        File.WriteAllText(config, "[core]\n\tautocrlf = false\n");
        return new ProcessRunner(ProcessRunner.DefaultLimit, new Dictionary<string, string>
        {
            ["GIT_AUTHOR_DATE"] = "2026-01-01T00:00:00Z",
            ["GIT_COMMITTER_DATE"] = "2026-01-01T00:00:00Z",
            ["GIT_CONFIG_NOSYSTEM"] = "1",
            ["GIT_CONFIG_GLOBAL"] = config,
        });
    });

    private static string Git(string folder, params string[] arguments)
    {
        var result = Runner.Value.Run("git", arguments, folder);
        return result.ExitCode == 0 ? result.Output : throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {result.Error}");
    }
}
