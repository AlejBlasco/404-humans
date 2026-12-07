using System.Text.RegularExpressions;
using RepoAuditor.Cli.Reporting;

namespace RepoAuditor.Cli.Model;

/// <summary>
/// Keeps secret values out of the evidence given to a model. It is a second barrier: the lines that the
/// secret scan reports are withheld whole, and files that usually hold secrets are never read.
/// </summary>
public static partial class SecretGuard
{
    public const string Mask = "***";

    public static string Clean(string line)
    {
        var text = Redactor.Clean(line);
        text = AssignmentPattern().Replace(text, m => $"{m.Groups["name"].Value}{m.Groups["separator"].Value}{Mask}");
        text = ConnectionStringPattern().Replace(text, m => $"{m.Groups["name"].Value}={Mask}");
        text = PrivateKeyPattern().Replace(text, Mask);
        return TokenPattern().Replace(text, Mask);
    }

    public static bool IsBinary(string text) => text.AsSpan(0, Math.Min(text.Length, 8000)).Contains('\0');

    [GeneratedRegex(
        @"(?<name>(?:pass(?:word|wd)?|pwd|secret|token|api[-_]?key|access[-_]?key|private[-_]?key|client[-_]?secret|auth[-_]?key)[""']?)(?<separator>\s*[:=]\s*[""']?)(?<value>[^\s""',;]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AssignmentPattern();

    [GeneratedRegex(@"(?<name>\b(?:password|pwd|accountkey|sharedaccesskey)\b)=[^;""']+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ConnectionStringPattern();

    [GeneratedRegex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PrivateKeyPattern();

    [GeneratedRegex(
        @"\b(?:AKIA[0-9A-Z]{16}|gh[pousr]_[A-Za-z0-9]{30,}|xox[baprs]-[A-Za-z0-9-]{10,}|sk-[A-Za-z0-9_-]{20,}|eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{5,})",
        RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TokenPattern();
}
