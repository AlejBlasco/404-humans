using System.Text.RegularExpressions;
using RepoAuditor.Cli.Checklist;

namespace RepoAuditor.Cli.Checks;

/// <summary>ARQ-1, DEC-1 and DEC-3: a file of a closed list, or a heading of a closed list, exists.</summary>
public sealed class DocumentPresenceCheck(string id, string headingList, Func<RepositorySnapshot, IEnumerable<string>> headingSources) : ICheck
{
    public string Id => id;

    public static DocumentPresenceCheck Architecture() => new("ARQ-1", "readmeHeadings", Readme);

    public static DocumentPresenceCheck Decisions() => new("DEC-1", "docsHeadings", Documentation);

    public static DocumentPresenceCheck Limitations() => new("DEC-3", "headings", r => Readme(r).Concat(Documentation(r)));

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var file = repository.Matching(definition.List("files")).FirstOrDefault();
        if (file is not null)
        {
            return CheckOutcome.Pass(new Evidence(file, "document found"));
        }

        var headings = definition.List(headingList);
        foreach (var source in headingSources(repository))
        {
            var heading = Markdown.Headings(repository.ReadLines(source)).FirstOrDefault(h => Markdown.StartsWithAny(h.Text, headings));
            if (heading is not null)
            {
                return CheckOutcome.Pass(new Evidence($"{source}:{heading.Line}", $"heading '{heading.Text}'"));
            }
        }

        return CheckOutcome.Fail(new Evidence(
            "repository",
            $"no file matches {string.Join(", ", definition.List("files"))} and no heading starts with {string.Join(", ", headings)}"));
    }

    private static IEnumerable<string> Readme(RepositorySnapshot repository) => repository.Readme is { } readme ? [readme] : [];

    private static IEnumerable<string> Documentation(RepositorySnapshot repository) => repository.Matching(["docs/**/*.md"]);
}

/// <summary>DOC-4: the README shows the project.</summary>
public sealed class ReadmeShowcaseCheck : ICheck
{
    public string Id => "DOC-4";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        if (repository.Readme is not { } readme)
        {
            return CheckOutcome.Fail(new Evidence("repository", "there is no README.md"));
        }

        var lines = repository.ReadLines(readme);
        var badges = definition.List("badgeMarkers");
        var words = new Regex($@"\b(?:{string.Join('|', definition.List("linkWords").Select(Regex.Escape))})\b", RegexOptions.IgnoreCase);

        foreach (var link in Markdown.Links(lines))
        {
            if (link.IsImage && !badges.Any(b => link.Target.Contains(b, StringComparison.OrdinalIgnoreCase)))
            {
                return CheckOutcome.Pass(new Evidence($"{readme}:{link.Line}", "image"));
            }

            if (!link.IsImage && words.IsMatch(link.Text))
            {
                return CheckOutcome.Pass(new Evidence($"{readme}:{link.Line}", $"link '{link.Text}'"));
            }
        }

        var heading = Markdown.Headings(lines).FirstOrDefault(h => Markdown.StartsWithAny(h.Text, definition.List("headings")));
        return heading is not null
            ? CheckOutcome.Pass(new Evidence($"{readme}:{heading.Line}", $"heading '{heading.Text}'"))
            : CheckOutcome.Fail(new Evidence(readme, "no image other than badges, no demo link and no examples heading"));
    }
}

/// <summary>DOC-2, script part: every path the README cites exists.</summary>
public sealed partial class ReadmePathsCheck : ICheck
{
    public const string PathsExist = "Cited paths exist.";

    public string Id => "DOC-2";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        if (repository.Readme is not { } readme)
        {
            return CheckOutcome.Fail(new Evidence("repository", "there is no README.md"));
        }

        var broken = Markdown.Links(repository.ReadLines(readme))
            .Where(link => IsBroken(repository, link.Target))
            .Select(link => new Evidence($"{readme}:{link.Line}", $"'{link.Target}' does not exist"))
            .ToList();

        return broken.Count > 0
            ? CheckOutcome.Fail(broken)
            : CheckOutcome.NotVerified(PathsExist);
    }

    private static bool IsBroken(RepositorySnapshot repository, string target)
    {
        if (target.Length == 0 || target.StartsWith('#') || target.StartsWith("//", StringComparison.Ordinal) || SchemePattern().IsMatch(target))
        {
            return false;
        }

        var path = Uri.UnescapeDataString(target.Split('#', '?')[0]);
        var segments = new List<string>();
        foreach (var segment in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment == "..")
            {
                if (segments.Count == 0)
                {
                    // Leaves the repository, as in links to the issues page of the hosting site.
                    return false;
                }

                segments.RemoveAt(segments.Count - 1);
            }
            else if (segment != ".")
            {
                segments.Add(segment);
            }
        }

        var resolved = string.Join('/', segments);
        return resolved.Length > 0 && !repository.Contains(resolved) && !repository.ContainsDirectory(resolved);
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*:")]
    private static partial Regex SchemePattern();
}

/// <summary>DEC-2, script part: every decision record has a heading that compares options.</summary>
public sealed class AlternativesCheck : ICheck
{
    public string Id => "DEC-2";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var records = repository.Matching(definition.List("files")).ToList();
        if (records.Count == 0)
        {
            return CheckOutcome.NotVerified("There are no numbered decision records. DEC-1 reports their absence.");
        }

        var headings = definition.List("headings");
        var missing = records
            .Where(r => !Markdown.Headings(repository.ReadLines(r)).Any(h => Markdown.StartsWithAny(h.Text, headings)))
            .Select(r => new Evidence(r, $"no heading starts with {string.Join(", ", headings)}"))
            .ToList();

        return missing.Count > 0
            ? CheckOutcome.Fail(missing)
            : CheckOutcome.NotVerified($"Every one of {records.Count} decision records has a heading about options. Whether they compare real alternatives needs a model.");
    }
}
