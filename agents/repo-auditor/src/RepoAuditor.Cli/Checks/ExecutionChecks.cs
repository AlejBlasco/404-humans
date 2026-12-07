using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Checks;

/// <summary>A check that runs the audited code.</summary>
public abstract class ExecutionCheck(AuditContext context) : ICheck
{
    protected const int MaximumEvidence = 20;

    public abstract string Id { get; }

    protected AuditContext Context => context;

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType) =>
        context.CodeExecutionAllowed
            ? Execute(repository, definition, context.Build())
            : CheckOutcome.NotVerified(AuditContext.ExecutionNotAllowed);

    protected abstract CheckOutcome Execute(RepositorySnapshot repository, CheckDefinition definition, BuildSession build);

    protected static List<Evidence> Describe(IReadOnlyList<Diagnostic> diagnostics, string kind)
    {
        var evidence = diagnostics.Take(MaximumEvidence)
            .Select(d => new Evidence(d.File is null ? "build" : d.Line > 0 ? $"{d.File}:{d.Line}" : d.File, $"{kind} {d.Code}"))
            .ToList();
        if (diagnostics.Count > MaximumEvidence)
        {
            evidence.Add(new Evidence("build", $"{diagnostics.Count - MaximumEvidence} more not listed"));
        }

        return evidence;
    }
}

/// <summary>COD-1: the solution builds in Release without warnings.</summary>
public sealed class BuildWarningsCheck(AuditContext context) : ExecutionCheck(context)
{
    public override string Id => "COD-1";

    protected override CheckOutcome Execute(RepositorySnapshot repository, CheckDefinition definition, BuildSession build)
    {
        var report = build.Build();
        if (!report.Succeeded)
        {
            return CheckOutcome.Fail(Describe(report.Errors, "error"));
        }

        return report.Warnings.Count > 0
            ? CheckOutcome.Fail(Describe(report.Warnings, "warning"))
            : CheckOutcome.Pass(new Evidence("build", "Release build without warnings"));
    }
}

/// <summary>COD-2: the formatter reports no changes.</summary>
public sealed class FormatCheck(AuditContext context) : ExecutionCheck(context)
{
    public override string Id => "COD-2";

    protected override CheckOutcome Execute(RepositorySnapshot repository, CheckDefinition definition, BuildSession build)
    {
        var changes = build.FormatChanges();
        return changes.Count > 0
            ? CheckOutcome.Fail(Describe(changes, "format"))
            : CheckOutcome.Pass(new Evidence("dotnet format", "no changes"));
    }
}

/// <summary>TST-1 and TST-4 share the same test runs.</summary>
public abstract class TestCheck(AuditContext context) : ExecutionCheck(context)
{
    protected bool HasTestProjects(RepositorySnapshot repository)
    {
        var signals = Context.Execution.TestProjectSignals;
        return repository.Matching(Context.Execution.TestProjectFiles)
            .Any(p => signals.Any(s => repository.ReadText(p).Contains(s, StringComparison.OrdinalIgnoreCase)));
    }

    protected void RequireServices(IReadOnlyList<TestRun> runs)
    {
        var signals = Context.Execution.ServiceSignals;
        var blocked = runs.SelectMany(r => r.Results)
            .Where(r => r.Outcome == "Failed")
            .Count(r => signals.Any(s => r.Message.Contains(s, StringComparison.OrdinalIgnoreCase)));
        if (blocked > 0)
        {
            throw new ToolUnavailableException($"{blocked} test results need a service that is not available on this machine.");
        }
    }

    /// <summary>The test name without its arguments, which can hold any data.</summary>
    protected static string WithoutArguments(string name) => name.Split('(')[0];
}

/// <summary>TST-1: tests exist and pass from a clean clone.</summary>
public sealed class TestsPassCheck(AuditContext context) : TestCheck(context)
{
    public override string Id => "TST-1";

    protected override CheckOutcome Execute(RepositorySnapshot repository, CheckDefinition definition, BuildSession build)
    {
        if (!HasTestProjects(repository))
        {
            return CheckOutcome.Fail(new Evidence("repository", "no test project"));
        }

        var report = build.Build();
        if (!report.Succeeded)
        {
            return CheckOutcome.Fail(Describe(report.Errors, "build error"));
        }

        var run = build.TestRuns(1)[0];
        var failed = run.Results.Where(r => r.Outcome == "Failed").ToList();
        if (failed.Count > 0)
        {
            // A failure that is not about a missing service counts, whatever else failed.
            var signals = Context.Execution.ServiceSignals;
            if (failed.All(f => signals.Any(s => f.Message.Contains(s, StringComparison.OrdinalIgnoreCase))))
            {
                RequireServices([run]);
            }

            return CheckOutcome.Fail(failed.Take(MaximumEvidence)
                .Select(f => new Evidence(WithoutArguments(f.Name), $"failed; {failed.Count} failures in total"))
                .ToList());
        }

        var passed = run.Results.Count(r => r.Outcome == "Passed");
        return passed > 0
            ? CheckOutcome.Pass(new Evidence("dotnet test", $"{passed} of {run.Results.Count} tests passed, none failed"))
            : CheckOutcome.NotVerified("The test run reported no passing test.");
    }
}

/// <summary>TST-4: consecutive runs give the same result for every test.</summary>
public sealed class StableTestsCheck(AuditContext context) : TestCheck(context)
{
    public override string Id => "TST-4";

    protected override CheckOutcome Execute(RepositorySnapshot repository, CheckDefinition definition, BuildSession build)
    {
        if (!HasTestProjects(repository) || !build.Build().Succeeded)
        {
            return CheckOutcome.NotVerified("There are no tests that can be run.");
        }

        var runs = build.TestRuns(definition.Thresholds["runs"]);
        RequireServices(runs);

        var outcomes = runs
            .Select(r => r.Results
                .GroupBy(t => t.Name, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => string.Join(',', g.Select(t => t.Outcome).Order(StringComparer.Ordinal)), StringComparer.Ordinal))
            .ToList();
        var names = outcomes.SelectMany(o => o.Keys).Distinct().Order(StringComparer.Ordinal).ToList();
        if (names.Count == 0)
        {
            return CheckOutcome.NotVerified("The test runs reported no test.");
        }

        var unstable = names
            .Where(n => outcomes.Select(o => o.GetValueOrDefault(n, "missing")).Distinct().Count() > 1)
            .Select(n => new Evidence(WithoutArguments(n), string.Join(" / ", outcomes.Select(o => o.GetValueOrDefault(n, "missing")))))
            .ToList();

        return unstable.Count > 0
            ? CheckOutcome.Fail(unstable.Take(MaximumEvidence).ToList())
            : CheckOutcome.Pass(new Evidence("dotnet test", $"{runs.Count} runs gave the same result for {names.Count} tests"));
    }
}

/// <summary>SEC-3: no dependency with a high or critical vulnerability.</summary>
public sealed class VulnerableDependenciesCheck(AuditContext context) : ExecutionCheck(context)
{
    public override string Id => "SEC-3";

    protected override CheckOutcome Execute(RepositorySnapshot repository, CheckDefinition definition, BuildSession build)
    {
        var severities = definition.List("failingSeverities").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lockFiles = repository.Matching(definition.List("npmLockFiles"))
            .Where(f => !f.Contains("node_modules/", StringComparison.Ordinal))
            .ToList();
        if (!build.HasTargets && lockFiles.Count == 0)
        {
            return CheckOutcome.NotVerified("No .NET project and no npm lock file were found.");
        }

        var packages = new List<VulnerablePackage>();
        var problems = new List<string>();
        void Collect(Func<IReadOnlyList<VulnerablePackage>> read)
        {
            try
            {
                packages.AddRange(read());
            }
            catch (ToolUnavailableException exception)
            {
                problems.Add(exception.Message);
            }
        }

        if (build.HasTargets)
        {
            Collect(build.VulnerableNuGetPackages);
        }

        foreach (var lockFile in lockFiles)
        {
            Collect(() => build.VulnerableNpmPackages(lockFile));
        }

        var severe = packages.Where(p => severities.Contains(p.Severity)).ToList();
        if (severe.Count > 0)
        {
            return CheckOutcome.Fail(severe.Take(MaximumEvidence)
                .Select(p => new Evidence(p.Source, $"{p.Name}: {p.Severity}"))
                .ToList());
        }

        return problems.Count > 0
            ? CheckOutcome.NotVerified(string.Join(' ', problems))
            : CheckOutcome.Pass(new Evidence("dependencies", $"no high or critical vulnerability; {packages.Count} lower ones"));
    }
}

/// <summary>DOC-2, script part: cited paths exist and, when execution is allowed, the code restores and builds.</summary>
public sealed class StartInstructionsCheck(AuditContext context) : ICheck
{
    public string Id => "DOC-2";

    public CheckOutcome Run(RepositorySnapshot repository, CheckDefinition definition, string repositoryType)
    {
        var paths = new ReadmePathsCheck().Run(repository, definition, repositoryType);
        if (paths.Result == CheckResult.Fail)
        {
            return paths;
        }

        if (repositoryType == "kit-docs")
        {
            return PathsExist("kit-docs repositories are not restored or built. The rest needs a model.");
        }

        if (!context.CodeExecutionAllowed)
        {
            return CheckOutcome.Blocked($"{ReadmePathsCheck.PathsExist} {AuditContext.ExecutionNotAllowed}");
        }

        var build = context.Build();
        if (!build.HasTargets)
        {
            return PathsExist("No .NET solution or project was found to restore or build. The rest needs a model.");
        }

        var report = build.Build();
        return report.Succeeded
            ? CheckOutcome.NotVerified("Cited paths exist and the code builds. The rest needs a model.")
            : CheckOutcome.Fail(report.Errors.Take(20).Select(e => new Evidence(e.File ?? "build", $"restore or build error {e.Code}")).ToList());
    }

    private static CheckOutcome PathsExist(string rest) => CheckOutcome.NotVerified($"{ReadmePathsCheck.PathsExist} {rest}");
}
