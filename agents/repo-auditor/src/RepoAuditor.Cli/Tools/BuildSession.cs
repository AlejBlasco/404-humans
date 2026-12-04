using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace RepoAuditor.Cli.Tools;

public sealed record Diagnostic(string? File, int Line, string Code);

public sealed record BuildReport(bool Succeeded, IReadOnlyList<Diagnostic> Warnings, IReadOnlyList<Diagnostic> Errors);

public sealed record TestResult(string Name, string Outcome, string Message);

public sealed record TestRun(bool Succeeded, IReadOnlyList<TestResult> Results);

public sealed record VulnerablePackage(string Source, string Name, string Severity);

/// <summary>
/// Builds, formats, tests and inspects a clean clone of the audited code. This runs that code, so the
/// session only exists when the user allowed it. A failure of the environment, such as a missing SDK or
/// an unreachable service, is reported as an unavailable tool and never as a finding.
/// </summary>
public sealed partial class BuildSession(
    IProcessRunner runner,
    string clone,
    IReadOnlyList<string> targets,
    IReadOnlyList<string> environmentSignals,
    Action<string>? progress = null,
    int plannedTestRuns = 1)
{
    private readonly List<TestRun> _runs = [];
    private BuildReport? _build;
    private ToolUnavailableException? _buildFailure;
    private ToolUnavailableException? _testFailure;
    private bool _restored;

    public bool HasTargets => targets.Count > 0;

    public BuildReport Build()
    {
        if (_build is not null)
        {
            return _build;
        }

        // A build that could not finish is not tried again: the next check would wait just as long.
        if (_buildFailure is not null)
        {
            throw new ToolUnavailableException(_buildFailure.Message);
        }

        RequireTargets();
        progress?.Invoke("build");
        try
        {
            return _build = Compile();
        }
        catch (ToolUnavailableException exception)
        {
            _buildFailure = exception;
            throw;
        }
    }

    private BuildReport Compile()
    {
        var warnings = new HashSet<Diagnostic>();
        var errors = new HashSet<Diagnostic>();
        var succeeded = true;
        foreach (var target in targets)
        {
            var result = Dotnet("build", target, "--configuration", "Release", "--no-incremental");
            RequireEnvironment(result);
            foreach (Match match in DiagnosticPattern().Matches(result.Output))
            {
                var diagnostic = new Diagnostic(
                    Relative(match.Groups["file"].Value),
                    int.TryParse(match.Groups["line"].Value, out var line) ? line : 0,
                    match.Groups["code"].Value);
                (match.Groups["level"].Value == "warning" ? warnings : errors).Add(diagnostic);
            }

            if (result.ExitCode != 0)
            {
                succeeded = false;
                if (!errors.Any())
                {
                    errors.Add(new Diagnostic(target, 0, $"exit code {result.ExitCode}"));
                }
            }
        }

        _restored = succeeded;
        return new BuildReport(succeeded, Sorted(warnings), Sorted(errors));
    }

    /// <summary>The places that the formatter would change.</summary>
    public IReadOnlyList<Diagnostic> FormatChanges()
    {
        RequireTargets();
        var changes = new HashSet<Diagnostic>();
        foreach (var target in targets)
        {
            var result = Dotnet("format", target, "--verify-no-changes");
            RequireEnvironment(result);
            if (result.ExitCode == 0)
            {
                continue;
            }

            var found = DiagnosticPattern().Matches(result.Output + "\n" + result.Error)
                .Select(m => new Diagnostic(Relative(m.Groups["file"].Value), int.Parse("0" + m.Groups["line"].Value), m.Groups["code"].Value))
                .ToList();
            if (result.ExitCode != 2 || found.Count == 0)
            {
                throw new ToolUnavailableException($"The formatter failed with exit code {result.ExitCode}.");
            }

            changes.UnionWith(found);
        }

        return Sorted(changes);
    }

    /// <summary>Test runs of the same build. Runs already made are reused.</summary>
    public IReadOnlyList<TestRun> TestRuns(int count)
    {
        RequireTargets();
        while (_runs.Count < count)
        {
            if (_testFailure is not null)
            {
                throw new ToolUnavailableException(_testFailure.Message);
            }

            progress?.Invoke($"test run {_runs.Count + 1}/{Math.Max(count, plannedTestRuns)}");
            try
            {
                _runs.Add(Test(_runs.Count));
            }
            catch (ToolUnavailableException exception)
            {
                _testFailure = exception;
                throw;
            }
        }

        return _runs.Take(count).ToList();
    }

    public IReadOnlyList<VulnerablePackage> VulnerableNuGetPackages()
    {
        var found = new HashSet<VulnerablePackage>();
        foreach (var target in targets)
        {
            if (!_restored)
            {
                var restore = Dotnet("restore", target);
                if (restore.ExitCode != 0)
                {
                    throw new ToolUnavailableException("Packages could not be restored, so they could not be checked.");
                }
            }

            var result = Dotnet("list", target, "package", "--vulnerable", "--include-transitive", "--format", "json");
            if (result.ExitCode != 0)
            {
                throw new ToolUnavailableException($"The package list failed with exit code {result.ExitCode}.");
            }

            found.UnionWith(ParsePackages(result.Output));
        }

        return found.OrderBy(p => p.Source, StringComparer.Ordinal).ThenBy(p => p.Name, StringComparer.Ordinal).ToList();
    }

    public IReadOnlyList<VulnerablePackage> VulnerableNpmPackages(string lockFile)
    {
        var folder = Path.GetDirectoryName(Path.Combine(clone, lockFile))!;
        var npm = OperatingSystem.IsWindows() ? "npm.cmd" : "npm";
        // The registry is fixed so that the audited repository cannot choose who answers.
        var result = runner.Run(npm, ["audit", "--json", "--package-lock-only", "--registry=https://registry.npmjs.org/"], folder);
        try
        {
            using var document = JsonDocument.Parse(result.Output);
            return document.RootElement.GetProperty("vulnerabilities").EnumerateObject()
                .Select(p => new VulnerablePackage(lockFile, p.Name, p.Value.GetProperty("severity").GetString()!))
                .ToList();
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ToolUnavailableException($"npm audit did not return a result for {lockFile}.");
        }
    }

    private static IEnumerable<VulnerablePackage> ParsePackages(string output)
    {
        try
        {
            using var document = JsonDocument.Parse(output);
            var root = document.RootElement;
            if (root.TryGetProperty("problems", out var problems)
                && problems.EnumerateArray().Any(p => p.TryGetProperty("level", out var level) && level.GetString() == "error"))
            {
                throw new ToolUnavailableException("The package list reported errors, so packages could not be checked.");
            }

            var found = new List<VulnerablePackage>();
            foreach (var project in root.GetProperty("projects").EnumerateArray())
            {
                if (!project.TryGetProperty("frameworks", out var frameworks))
                {
                    continue;
                }

                var source = Path.GetFileName(project.GetProperty("path").GetString()!);
                foreach (var framework in frameworks.EnumerateArray())
                {
                    foreach (var list in new[] { "topLevelPackages", "transitivePackages" })
                    {
                        if (!framework.TryGetProperty(list, out var packages))
                        {
                            continue;
                        }

                        found.AddRange(
                            from package in packages.EnumerateArray()
                            where package.TryGetProperty("vulnerabilities", out _)
                            from vulnerability in package.GetProperty("vulnerabilities").EnumerateArray()
                            select new VulnerablePackage(
                                source,
                                $"{package.GetProperty("id").GetString()} {package.GetProperty("resolvedVersion").GetString()}",
                                vulnerability.GetProperty("severity").GetString()!));
                    }
                }
            }

            return found;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new ToolUnavailableException("The package list cannot be read.");
        }
    }

    private TestRun Test(int index)
    {
        var succeeded = true;
        var results = new List<TestResult>();
        for (var t = 0; t < targets.Count; t++)
        {
            var folder = Path.Combine(clone + "-tests", $"run{index}-{t}");
            string[] arguments = ["test", targets[t], "--configuration", "Release", "--logger", "trx", "--results-directory", folder];
            var result = Dotnet(index == 0 ? arguments : [.. arguments, "--no-build"]);
            RequireEnvironment(result);
            succeeded &= result.ExitCode == 0;

            var reports = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.trx", SearchOption.AllDirectories) : [];
            var read = reports.Order(StringComparer.Ordinal).SelectMany(ReadReport).ToList();
            if (result.ExitCode != 0 && read.All(r => r.Outcome != "Failed"))
            {
                throw new ToolUnavailableException("The tests ended with an error that no test result explains.");
            }

            results.AddRange(read);
        }

        return new TestRun(succeeded, results);
    }

    private static IEnumerable<TestResult> ReadReport(string file)
    {
        XDocument report;
        try
        {
            report = XDocument.Load(file);
        }
        catch (XmlException)
        {
            throw new ToolUnavailableException("A test report cannot be read.");
        }

        var classes = report.Descendants().Where(e => e.Name.LocalName == "UnitTest").ToDictionary(
            e => (string)e.Attribute("id")!,
            e => (string?)e.Elements().FirstOrDefault(c => c.Name.LocalName == "TestMethod")?.Attribute("className") ?? "");

        return report.Descendants().Where(e => e.Name.LocalName == "UnitTestResult").Select(e =>
        {
            var className = classes.GetValueOrDefault((string)e.Attribute("testId")!, "");
            var name = (string)e.Attribute("testName")!;
            var qualified = name.StartsWith(className, StringComparison.Ordinal) ? name : $"{className}.{name}";
            var message = string.Join(' ', e.Descendants().Where(c => c.Name.LocalName is "Message" or "StackTrace").Select(c => c.Value));
            return new TestResult(qualified, (string)e.Attribute("outcome")!, message);
        });
    }

    private ProcessResult Dotnet(params string[] arguments) => runner.Run("dotnet", arguments, clone);

    private void RequireTargets()
    {
        if (!HasTargets)
        {
            throw new ToolUnavailableException("No .NET solution or project was found.");
        }
    }

    private void RequireEnvironment(ProcessResult result)
    {
        if (result.ExitCode == 0)
        {
            return;
        }

        var text = result.Output + "\n" + result.Error;
        var signal = environmentSignals.FirstOrDefault(s => text.Contains(s, StringComparison.OrdinalIgnoreCase)
            && !text.Contains("Test Run Failed", StringComparison.OrdinalIgnoreCase));
        if (signal is not null)
        {
            throw new ToolUnavailableException($"This machine cannot build the code ('{signal}').");
        }
    }

    private string? Relative(string file)
    {
        if (file.Length == 0)
        {
            return null;
        }

        var full = file.Replace('\\', '/');
        var marker = "/" + Path.GetFileName(clone) + "/";
        var at = full.IndexOf(marker, StringComparison.Ordinal);
        return at >= 0 ? full[(at + marker.Length)..] : full;
    }

    private static List<Diagnostic> Sorted(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.OrderBy(d => d.File, StringComparer.Ordinal).ThenBy(d => d.Line).ThenBy(d => d.Code, StringComparer.Ordinal).ToList();

    // "path(line,column): warning CS0168: message", or the same without a position.
    [GeneratedRegex(@"^\s*(?:\d+>)?(?:(?<file>[^\r\n]+?)(?:\((?<line>\d+)[,\d]*\))?\s*:\s*)?(?<level>warning|error)\s+(?<code>[A-Z]+\d+|[A-Z]{4,})\s*:", RegexOptions.Multiline)]
    private static partial Regex DiagnosticPattern();
}
