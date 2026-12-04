using System.Text.RegularExpressions;

namespace RepoAuditor.Cli.Reporting;

/// <summary>Keeps addresses and URL passwords out of every output.</summary>
public static partial class Redactor
{
    public static string Clean(string text) =>
        EmailPattern().Replace(UrlCredentialsPattern().Replace(text, "://"), m => MaskEmail(m.Value));

    public static string MaskEmail(string email)
    {
        var at = email.LastIndexOf('@');
        if (at <= 0 || at == email.Length - 1)
        {
            return "***";
        }

        var domain = email[(at + 1)..];
        var dot = domain.LastIndexOf('.');
        return $"{email[0]}***@{domain[0]}***{(dot >= 0 ? domain[dot..] : "")}";
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+\-\[\]]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"://[^/\s'""]+@")]
    private static partial Regex UrlCredentialsPattern();
}
