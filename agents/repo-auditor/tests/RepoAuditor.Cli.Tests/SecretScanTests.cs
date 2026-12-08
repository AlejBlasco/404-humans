using System.Security.Cryptography;
using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

/// <summary>These tests run the real scanner: gitleaks on the path, or Docker.</summary>
public class SecretScanTests
{
    // Made at run time, so that no source file of this repository holds anything shaped like a secret.
    private static readonly string FakeKey = "AKIA" + RandomNumberGenerator.GetString("ABCDEFGHIJKLMNOPQRSTUVWXYZ234567", 16);

    private static (CheckOutcome Outcome, AuditContext Context) Scan(FixtureRepository repository, string yaml = "")
    {
        using var workspace = new TempFolder();
        var mirror = Path.Combine(workspace.Path, "mirror.git");
        var git = new GitClient(new ProcessRunner());
        git.Mirror(repository.Path, mirror);
        var clone = Path.Combine(workspace.Path, "clone");
        git.Clone(mirror, null, clone);
        var snapshot = new RepositorySnapshot(clone, git.TrackedFiles(clone));
        var context = Fixtures.Context(
            snapshot,
            new ProcessRunner(),
            clone,
            mirror,
            workspace.Path,
            AuditorConfiguration.Parse(yaml),
            new GitHubRepository("owner", "name"));
        return (new SecretScanCheck(context).Run(snapshot, Fixtures.Definition("SEC-1"), "app"), context);
    }

    private static string Line(string suffix = "") => $"aws_access_key_id = \"{FakeKey}\"{suffix}\n";

    [Fact]
    public void SEC1_passes_on_a_clean_history()
    {
        using var repository = new FixtureRepository();
        repository.Write("README.md", "# Clean\n");
        repository.Commit();

        var (outcome, _) = Scan(repository);

        Assert.True(outcome.Result == CheckResult.Pass, outcome.Reason);
    }

    [Fact]
    public void A_reported_secret_comes_with_how_to_handle_it()
    {
        using var repository = new FixtureRepository();
        repository.Write("settings.txt", Line());
        repository.Commit();

        var (_, context) = Scan(repository);

        var help = Assert.Single(context.Observations, o => o.Contains("secretScan.exclusions"));
        Assert.Contains("owner/name", help);
        Assert.Contains("rotate", help);
        // Longer text would be cut in the report.
        Assert.True(help.Length <= 300, $"{help.Length} characters");
    }

    [Fact]
    public void SEC1_reports_a_secret_that_the_repository_tries_to_hide()
    {
        using var repository = new FixtureRepository();
        repository.Write("inline.txt", Line(" # gitleaks:allow"));
        repository.Write("ignored.txt", Line());
        repository.Write("configured.txt", Line());
        repository.Write("binary.dat", Line());
        repository.Write(".gitattributes", "*.dat -diff\n");
        repository.Write(".gitleaks.toml", "[allowlist]\npaths = ['''.*''']\n");
        var first = repository.Commit();
        repository.Write(".gitleaksignore", $"{first}:ignored.txt:aws-access-token:1\n");
        repository.Commit();

        var (outcome, context) = Scan(repository);

        Assert.Equal(CheckResult.Fail, outcome.Result);
        Assert.Equal(
            ["binary.dat:1", "configured.txt:1", "ignored.txt:1", "inline.txt:1"],
            outcome.Evidence.Select(e => e.Location).Order());
        Assert.Contains(context.Observations, o => o.Contains(".gitleaksignore") && o.Contains(".gitleaks.toml"));
        Assert.All(outcome.Evidence, e => Assert.DoesNotContain(FakeKey, e.Detail));
    }

    [Fact]
    public void SEC1_reports_a_secret_that_was_deleted_or_lives_on_another_branch()
    {
        using var repository = new FixtureRepository();
        repository.Write("README.md", "# App\n");
        repository.Commit();
        repository.Git("checkout", "--quiet", "-b", "other");
        repository.Write("settings.txt", Line());
        repository.Commit();
        repository.Write("settings.txt", "removed\n");
        repository.Commit();
        repository.Git("checkout", "--quiet", "main");

        var (outcome, _) = Scan(repository);

        Assert.Equal(CheckResult.Fail, outcome.Result);
    }

    [Fact]
    public void SEC1_applies_only_the_exclusions_of_the_auditor_and_lists_them()
    {
        using var repository = new FixtureRepository();
        repository.Write("settings.txt", Line());
        var commit = repository.Commit();
        var fingerprint = $"{commit}:settings.txt:aws-access-token:1";

        var (outcome, context) = Scan(
            repository,
            $"secretScan:\n  exclusions:\n    - repository: owner/name\n      fingerprint: \"{fingerprint}\"\n      reason: Seeded fake key\n");

        Assert.Equal(CheckResult.Pass, outcome.Result);
        Assert.Equal(fingerprint, Assert.Single(context.AppliedExclusions).Fingerprint);
        Assert.DoesNotContain(context.Observations, o => o.Contains("secretScan.exclusions"));
    }

    [Theory]
    [InlineData(1, "0 commits scanned", "[]")]
    [InlineData(0, "0 commits scanned", "[]")]
    [InlineData(0, "no summary", "[]")]
    [InlineData(0, "3 commits scanned\n9:00AM ERR failed", "[]")]
    [InlineData(10, "3 commits scanned", "not json")]
    public void A_scan_that_did_not_work_is_never_clean(int exitCode, string log, string report)
    {
        var runner = new FakeRunner((_, arguments) => arguments[0] == "version" ? null : new ProcessResult(exitCode, report, log));
        using var workspace = new TempFolder();

        Assert.Throws<ToolUnavailableException>(() => new GitleaksClient(runner).Scan("mirror", workspace.Path, "image"));
    }

    [Fact]
    public void Without_a_scanner_the_scan_is_unavailable()
    {
        var runner = new FakeRunner((_, _) => throw new ToolUnavailableException("missing"));
        using var workspace = new TempFolder();

        var exception = Assert.Throws<ToolUnavailableException>(() => new GitleaksClient(runner).Scan("mirror", workspace.Path, "image"));

        Assert.Contains("Neither gitleaks nor a running Docker", exception.Message);
    }
}

public sealed class SecretScanContainerTests : IDisposable
{
    private readonly TempFolder _workspace = new();

    public void Dispose() => _workspace.Dispose();

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void A_container_that_cannot_be_removed_is_named_in_the_reason(int removeExitCode, bool named)
    {
        var client = new GitleaksClient(new SlowScanner(removeExitCode));

        var exception = Assert.Throws<ToolUnavailableException>(() => client.Scan(_workspace.Path, _workspace.Path, "image"));

        Assert.StartsWith("too slow", exception.Message);
        Assert.Equal(named, exception.Message.Contains("may still be running"));
    }

    private sealed class SlowScanner(int removeExitCode) : IProcessRunner
    {
        public ProcessResult Run(string tool, IReadOnlyList<string> arguments, string? workingDirectory = null) =>
            (tool, arguments[0]) switch
            {
                ("docker", "version") => new(0, "", ""),
                ("docker", "run") => throw new ToolUnavailableException("too slow"),
                ("docker", "rm") => new(removeExitCode, "", ""),
                _ => throw new ToolUnavailableException("not installed"),
            };
    }
}
