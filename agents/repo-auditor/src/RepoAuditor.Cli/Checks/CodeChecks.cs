using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using RepoAuditor.Cli.Checklist;

namespace RepoAuditor.Cli.Checks;

/// <summary>ARQ-2, script part: project references have no cycles.</summary>
public sealed class ProjectCycleCheck : ICheck
{
    public string Id => "ARQ-2";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var graph = new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var unreadable = new List<string>();
        foreach (var project in repository.Matching(definition.List("projectFiles")))
        {
            try
            {
                graph[project] = XDocument.Parse(repository.ReadText(project))
                    .Descendants()
                    .Where(e => e.Name.LocalName == "ProjectReference")
                    .Select(e => (string?)e.Attribute("Include"))
                    .OfType<string>()
                    .Select(include => Resolve(project, include))
                    .ToList();
            }
            catch (XmlException)
            {
                unreadable.Add(project);
            }
        }

        var cycle = FindCycle(graph);
        if (cycle is not null)
        {
            return CheckOutcome.Fail(new Evidence(cycle[0], $"circular reference: {string.Join(" -> ", cycle)}"));
        }

        var note = unreadable.Count > 0 ? $" Unreadable projects: {string.Join(", ", unreadable)}." : "";
        return CheckOutcome.NotVerified($"No cycles among {graph.Count} projects. Declared layers need a model.{note}");
    }

    private static string Resolve(string project, string include)
    {
        var segments = project.Split('/').SkipLast(1).ToList();
        foreach (var segment in include.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == ".." && segments.Count > 0)
            {
                segments.RemoveAt(segments.Count - 1);
            }
            else if (segment != ".")
            {
                segments.Add(segment);
            }
        }

        return string.Join('/', segments);
    }

    private static List<string>? FindCycle(IDictionary<string, List<string>> graph)
    {
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var path = new List<string>();

        List<string>? Visit(string node)
        {
            var seen = path.FindIndex(p => p.Equals(node, StringComparison.OrdinalIgnoreCase));
            if (seen >= 0)
            {
                return [.. path.Skip(seen), node];
            }

            if (done.Contains(node) || !graph.TryGetValue(node, out var references))
            {
                return null;
            }

            path.Add(node);
            foreach (var reference in references)
            {
                if (Visit(reference) is { } cycle)
                {
                    return cycle;
                }
            }

            path.RemoveAt(path.Count - 1);
            done.Add(node);
            return null;
        }

        foreach (var node in graph.Keys)
        {
            if (Visit(node) is { } cycle)
            {
                return cycle;
            }
        }

        return null;
    }
}

/// <summary>COD-3, script part: large blocks of commented-out code and TODOs without an issue.</summary>
public sealed partial class LeftoverCodeCheck : ICheck
{
    public string Id => "COD-3";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var minimum = definition.Thresholds["minimumBlockLines"];
        var skipped = repository.Matching(definition.List("skippedFiles")).ToHashSet();
        var commented = repository.Matching(definition.List("commentedCodeFiles")).ToHashSet();
        var markers = new Regex($@"(?://|#|/\*|<!--|@\*|^\s*\*)\s*(?:{string.Join('|', definition.List("todoMarkers").Select(Regex.Escape))})\b");
        var extensions = definition.List("todoExtensions");
        var findings = new List<Evidence>();

        foreach (var file in repository.Files.Where(f => !skipped.Contains(f)))
        {
            var isCommentCandidate = commented.Contains(file);
            var isTodoCandidate = extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase);
            if (!isCommentCandidate && !isTodoCandidate)
            {
                continue;
            }

            var lines = repository.ReadLines(file);
            if (isTodoCandidate)
            {
                findings.AddRange(lines
                    .Select((text, index) => (text, index))
                    .Where(l => markers.Matches(l.text).Any(m => !IsInsideString(l.text, m.Index)) && !IssueReferencePattern().IsMatch(l.text))
                    .Select(l => new Evidence($"{file}:{l.index + 1}", "marker without an issue reference")));
            }

            if (isCommentCandidate)
            {
                var isYaml = file.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase);
                var blocks = isYaml ? YamlBlocks(lines) : CSharpBlocks(lines);
                findings.AddRange(blocks
                    .Where(b => b.Length >= minimum)
                    .Select(b => new Evidence($"{file}:{b.Start}", $"{b.Length} lines of commented-out code")));
            }
        }

        return findings.Count > 0
            ? CheckOutcome.Fail(findings)
            : CheckOutcome.NotVerified("No commented-out blocks or unlinked markers found. Dead files need a model.");
    }

    // Only strings that open and close on this line count. When in doubt, the marker is reported.
    private static bool IsInsideString(string line, int index)
    {
        for (var i = 0; i < index; i++)
        {
            // Quotes after the start of a comment are prose.
            if (CommentStartPattern().Match(line, i).Success)
            {
                return false;
            }

            // An apostrophe after a letter or a digit belongs to a word.
            if (line[i] is not ('"' or '`' or '\'') || (line[i] == '\'' && i > 0 && char.IsLetterOrDigit(line[i - 1])))
            {
                continue;
            }

            var end = ClosingQuote(line, i);
            if (end >= index)
            {
                return true;
            }

            i = Math.Max(i, end);
        }

        return false;
    }

    private static int ClosingQuote(string line, int opening)
    {
        for (var i = opening + 1; i < line.Length; i++)
        {
            if (line[i] == '\\')
            {
                i++;
            }
            else if (line[i] == line[opening])
            {
                return i;
            }
        }

        return -1;
    }

    private static IEnumerable<(int Start, int Length)> CSharpBlocks(IReadOnlyList<string> lines) =>
        Runs(lines, line =>
        {
            var text = line.TrimStart();
            return text.StartsWith("//", StringComparison.Ordinal)
                && !text.StartsWith("///", StringComparison.Ordinal)
                && CSharpCodePattern().IsMatch(text[2..].Trim());
        });

    // A comment block counts as code when at least two of its lines are workflow keys.
    private static IEnumerable<(int Start, int Length)> YamlBlocks(IReadOnlyList<string> lines) =>
        Runs(lines, line => line.TrimStart().StartsWith('#'))
            .Where(b => lines.Skip(b.Start - 1).Take(b.Length).Count(l => YamlKeyPattern().IsMatch(l)) >= 2);

    private static IEnumerable<(int Start, int Length)> Runs(IReadOnlyList<string> lines, Func<string, bool> belongs)
    {
        var start = 0;
        for (var i = 0; i <= lines.Count; i++)
        {
            if (i < lines.Count && belongs(lines[i]))
            {
                continue;
            }

            if (i > start)
            {
                yield return (start + 1, i - start);
            }

            start = i + 1;
        }
    }

    [GeneratedRegex(@"[;{}]$|^\.\w+\(|^\[\w+.*\]$|^(?:if|for|foreach|while|switch|catch)\s*\(|^var\s+\w+\s*=")]
    private static partial Regex CSharpCodePattern();

    [GeneratedRegex(@"^\s*#\s*(?:-\s+)?(?:name|uses|run|with|steps|if|env):(?:\s|$)")]
    private static partial Regex YamlKeyPattern();

    [GeneratedRegex(@"\G(?://|#|/\*|<!--|@\*)")]
    private static partial Regex CommentStartPattern();

    [GeneratedRegex(@"#\d+|/issues/\d+")]
    private static partial Regex IssueReferencePattern();
}

/// <summary>COD-4, script part: a catch block with nothing inside silences the exception.</summary>
public sealed partial class EmptyCatchCheck : ICheck
{
    public string Id => "COD-4";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var skipped = repository.Matching(definition.List("skippedFiles")).ToHashSet();
        var findings = new List<Evidence>();

        foreach (var file in repository.Matching(definition.List("files")).Where(f => !skipped.Contains(f)))
        {
            var text = repository.ReadText(file);
            findings.AddRange(EmptyCatchPattern().Matches(text)
                .Where(m => !IsNotCode(text, m.Index))
                .Select(m => new Evidence($"{file}:{LineOf(text, m.Index)}", "catch block with nothing inside")));
        }

        return findings.Count > 0
            ? CheckOutcome.Fail(findings)
            : CheckOutcome.NotVerified("No empty catch blocks found. Whether the other catch blocks handle the error needs a model.");
    }

    private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    // A match after "//" on its line is prose or commented-out code, which COD-3 covers. One after an odd number of quotes is text.
    private static bool IsNotCode(string text, int index)
    {
        var lineStart = text.LastIndexOf('\n', Math.Max(index - 1, 0)) + 1;
        var before = text.AsSpan(lineStart, index - lineStart);
        return before.TrimStart().StartsWith("//") || UnescapedQuotes(before) % 2 == 1;
    }

    // An escaped quote does not close a string. A doubled quote of a verbatim string leaves the count even.
    private static int UnescapedQuotes(ReadOnlySpan<char> text)
    {
        var count = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                i++;
            }
            else if (text[i] == '"')
            {
                count++;
            }
        }

        return count;
    }

    [GeneratedRegex(@"\bcatch\b\s*(?:\([^()]*\))?\s*(?:when\s*\([^{}]*\))?\s*\{\s*\}")]
    private static partial Regex EmptyCatchPattern();
}
