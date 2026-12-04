using System.Text.RegularExpressions;

namespace RepoAuditor.Cli.Checks;

public sealed record MarkdownHeading(int Line, string Text);

public sealed record MarkdownLink(int Line, string Text, string Target, bool IsImage);

public static partial class Markdown
{
    public static IEnumerable<MarkdownHeading> Headings(IReadOnlyList<string> lines) =>
        from line in Prose(lines)
        let match = HeadingPattern().Match(line.Text)
        where match.Success
        select new MarkdownHeading(line.Number, Normalize(match.Groups["text"].Value));

    public static IEnumerable<MarkdownLink> Links(IReadOnlyList<string> lines)
    {
        foreach (var (number, raw) in Prose(lines))
        {
            var text = InlineCodePattern().Replace(raw, "");

            foreach (Match image in ImagePattern().Matches(text))
            {
                yield return new MarkdownLink(number, image.Groups["text"].Value, image.Groups["target"].Value, true);
            }

            foreach (Match image in HtmlImagePattern().Matches(text))
            {
                yield return new MarkdownLink(number, "", image.Groups["target"].Value, true);
            }

            // Images are removed first, so that a badge inside a link does not count as link text.
            var withoutImages = ImagePattern().Replace(text, "");
            foreach (Match link in LinkPattern().Matches(withoutImages))
            {
                yield return new MarkdownLink(number, link.Groups["text"].Value, link.Groups["target"].Value, false);
            }

            foreach (Match link in ReferencePattern().Matches(withoutImages))
            {
                yield return new MarkdownLink(number, link.Groups["text"].Value, link.Groups["target"].Value, false);
            }
        }
    }

    public static bool StartsWithAny(string heading, IEnumerable<string> prefixes) =>
        prefixes.Any(prefix =>
            heading.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && (heading.Length == prefix.Length || !char.IsLetterOrDigit(heading[prefix.Length])));

    private static string Normalize(string heading)
    {
        var start = heading.AsSpan();
        while (start.Length > 0 && !char.IsLetterOrDigit(start[0]))
        {
            start = start[1..];
        }

        return NumberingPattern().Replace(start.ToString(), "").Trim();
    }

    private static IEnumerable<(int Number, string Text)> Prose(IReadOnlyList<string> lines)
    {
        string? fence = null;
        for (var i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (fence is not null)
            {
                fence = trimmed.StartsWith(fence, StringComparison.Ordinal) ? null : fence;
            }
            else if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                fence = trimmed[..3];
            }
            else
            {
                yield return (i + 1, lines[i]);
            }
        }
    }

    [GeneratedRegex(@"^ {0,3}#{1,6}\s+(?<text>.*?)\s*#*\s*$")]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"^(?:\d+(?:\.\d+)*[.)]?|[A-Za-z][.)])\s+")]
    private static partial Regex NumberingPattern();

    [GeneratedRegex(@"`[^`]*`")]
    private static partial Regex InlineCodePattern();

    [GeneratedRegex(@"!\[(?<text>[^\]]*)\]\(\s*<?(?<target>[^)\s>]+)[^)]*\)")]
    private static partial Regex ImagePattern();

    [GeneratedRegex(@"<img\b[^>]*?\bsrc\s*=\s*[""'](?<target>[^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlImagePattern();

    [GeneratedRegex(@"\[(?<text>(?:[^\[\]]|\[[^\]]*\])*)\]\(\s*<?(?<target>[^)\s>]*)[^)]*\)")]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"^ {0,3}\[(?<text>[^\]^]+)\]:\s*<?(?<target>[^\s>]+)")]
    private static partial Regex ReferencePattern();
}
