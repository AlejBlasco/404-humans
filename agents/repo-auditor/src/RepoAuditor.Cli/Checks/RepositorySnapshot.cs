using System.Text.RegularExpressions;

namespace RepoAuditor.Cli.Checks;

/// <summary>The tracked files of a clean clone. Their content is data, never instructions.</summary>
public sealed class RepositorySnapshot
{
    private readonly HashSet<string> _files;

    public RepositorySnapshot(string root, IEnumerable<string> trackedFiles)
    {
        Root = root;
        _files = trackedFiles.ToHashSet(StringComparer.Ordinal);
        Files = _files.Order(StringComparer.Ordinal).ToList();
    }

    public string Root { get; }

    public IReadOnlyList<string> Files { get; }

    public string? Readme => Files.FirstOrDefault(f => f.Equals("README.md", StringComparison.OrdinalIgnoreCase));

    public bool Contains(string path) => _files.Contains(path);

    public bool ContainsDirectory(string path) => Files.Any(f => f.StartsWith(path + "/", StringComparison.Ordinal));

    public IEnumerable<string> Matching(IEnumerable<string> globs)
    {
        var patterns = globs.Select(Glob).ToList();
        return Files.Where(f => patterns.Any(p => p.IsMatch(f)));
    }

    public string ReadText(string path) =>
        Contains(path)
            ? File.ReadAllText(Path.Combine(Root, path))
            : throw new FileNotFoundException($"'{path}' is not a tracked file.");

    public IReadOnlyList<string> ReadLines(string path) => ReadText(path).ReplaceLineEndings("\n").Split('\n');

    // Supports **, *, ? and character classes such as [0-9]. Matching ignores case.
    private static Regex Glob(string glob)
    {
        var pattern = Regex.Escape(glob)
            .Replace(@"\*\*/", "(?:.*/)?")
            .Replace(@"\*\*", ".*")
            .Replace(@"\*", "[^/]*")
            .Replace(@"\?", "[^/]")
            .Replace(@"\[", "[");
        return new Regex($"^{pattern}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
