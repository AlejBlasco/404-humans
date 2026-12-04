namespace RepoAuditor.Cli.Reporting;

public static class Markup
{
    /// <summary>
    /// Text that comes from the audited repository, shown as inline code so that it cannot add links,
    /// mentions, headings or instructions to a report or an issue.
    /// </summary>
    public static string Code(string text)
    {
        var clean = text.Replace('`', '\'').Replace('\r', ' ').Replace('\n', ' ').Replace("|", "\\|").Trim();
        return clean.Length == 0 ? "`-`" : $"`{(clean.Length > 300 ? clean[..300] + "..." : clean)}`";
    }

    public static string Evidence(Checks.Evidence evidence) => $"{Code(evidence.Location)}: {Code(evidence.Detail)}";
}
