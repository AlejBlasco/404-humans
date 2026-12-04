using RepoAuditor.Cli.Checks;
using RepoAuditor.Cli.Configuration;
using RepoAuditor.Cli.Tools;

namespace RepoAuditor.Cli.Tests;

public class HistoryCheckTests
{
    private static (CheckOutcome Outcome, AuditContext Context) Run(
        FixtureRepository repository, string id, IProcessRunner? processes = null, AuditorConfiguration? configuration = null)
    {
        var snapshot = new RepositorySnapshot(repository.Path, []);
        var context = Fixtures.Context(
            snapshot,
            processes ?? new GitAndGitHub(),
            repository.Path,
            repository.Path,
            configuration: configuration,
            gitHub: new GitHubRepository("owner", "name"));
        var check = CheckRegistry.ScriptChecks(context).Single(c => c.Id == id);
        return (check.Run(snapshot, Fixtures.Definition(id), "app"), context);
    }

    [Fact]
    public void SEC2_passes_with_allowed_noreply_and_bot_addresses()
    {
        using var repository = new FixtureRepository();
        repository.Commit(email: "owner@example.com");
        repository.Commit(email: "1+someone@users.noreply.github.com");
        repository.Commit(email: "2+app[bot]@example.com");

        var (outcome, _) = Run(repository, "SEC-2", configuration: new AuditorConfiguration { AllowedEmails = ["owner@example.com"] });

        Assert.Equal(CheckResult.Pass, outcome.Result);
    }

    [Theory]
    [InlineData("owner@example.com")]
    [InlineData("1+someone@users.noreply.github.com")]
    public void SEC2_is_not_verified_without_allowed_addresses_and_says_how_to_configure_them(string email)
    {
        using var repository = new FixtureRepository();
        repository.Commit(email: email);

        var (outcome, _) = Run(repository, "SEC-2");

        Assert.Equal(CheckResult.NotVerified, outcome.Result);
        Assert.Contains("allowedEmails", outcome.Reason);
        Assert.Contains("--config", outcome.Reason);
        Assert.Empty(outcome.Evidence);
    }

    [Fact]
    public void SEC2_fails_on_another_branch_and_masks_the_address()
    {
        using var repository = new FixtureRepository();
        repository.Commit(email: "owner@example.com");
        repository.Git("checkout", "--quiet", "-b", "other");
        repository.Commit(email: "somebody.private@private-company.test");
        repository.Git("checkout", "--quiet", "main");

        var (outcome, _) = Run(repository, "SEC-2", configuration: new AuditorConfiguration { AllowedEmails = ["owner@example.com"] });

        Assert.Equal(CheckResult.Fail, outcome.Result);
        var detail = Assert.Single(outcome.Evidence).Detail;
        Assert.Contains("s***@p***.test", detail);
        Assert.DoesNotContain("private-company", detail);
        Assert.DoesNotContain("somebody", detail);
    }

    [Fact]
    public void GIT1_passes_when_the_recent_commits_comply()
    {
        using var repository = new FixtureRepository();
        repository.Commit("feat(api): add orders");
        repository.Commit("fix!: reject empty orders");

        Assert.Equal(CheckResult.Pass, Run(repository, "GIT-1").Outcome.Result);
    }

    [Fact]
    public void GIT1_fails_on_one_commit_that_does_not_comply()
    {
        using var repository = new FixtureRepository();
        repository.Commit("feat: add orders");
        repository.Commit("Updated stuff");

        var (outcome, _) = Run(repository, "GIT-1");

        Assert.Equal(CheckResult.Fail, outcome.Result);
        Assert.Single(outcome.Evidence);
    }

    [Fact]
    public void GIT1_looks_only_at_the_last_20_commits()
    {
        using var repository = new FixtureRepository();
        repository.Commit("Initial commit");
        for (var i = 0; i < 20; i++)
        {
            repository.Commit($"chore: step {i}");
        }

        Assert.Equal(CheckResult.Pass, Run(repository, "GIT-1").Outcome.Result);
    }

    [Fact]
    public void GIT3_passes_with_references_or_pull_requests()
    {
        using var repository = new FixtureRepository();
        repository.Commit("feat: add orders (#4)");
        repository.Commit("fix: totals");

        var (outcome, _) = Run(repository, "GIT-3", new GitAndGitHub(_ => """[ { "number": 5 } ]"""));

        Assert.Equal(CheckResult.Pass, outcome.Result);
    }

    [Fact]
    public void GIT3_fails_on_a_commit_with_neither()
    {
        using var repository = new FixtureRepository();
        repository.Commit("feat: add orders (#4)");
        repository.Commit("fix: totals");

        var (outcome, _) = Run(repository, "GIT-3", new GitAndGitHub(_ => "[]"));

        Assert.Equal(CheckResult.Fail, outcome.Result);
        Assert.Single(outcome.Evidence);
    }

    [Fact]
    public void GIT3_needs_GitHub_only_for_commits_without_a_reference()
    {
        using var repository = new FixtureRepository();
        repository.Commit("fix: totals");

        Assert.Throws<ToolUnavailableException>(() => Run(repository, "GIT-3", new GitAndGitHub()));
    }

    [Fact]
    public void GIT2_passes_with_an_annotated_version_tag()
    {
        using var repository = new FixtureRepository();
        repository.Commit();
        repository.Git("-c", "user.name=Test", "-c", "user.email=test@example.com", "tag", "-a", "v1.2.0", "-m", "Adds orders");

        Assert.Equal(CheckResult.Pass, Run(repository, "GIT-2").Outcome.Result);
    }

    [Fact]
    public void GIT2_passes_with_release_notes_for_a_light_tag()
    {
        using var repository = new FixtureRepository();
        repository.Commit();
        repository.Git("tag", "1.0.0");

        var (outcome, _) = Run(repository, "GIT-2", new GitAndGitHub(_ => """[ { "tag_name": "1.0.0", "draft": false, "body": "Notes" } ]"""));

        Assert.Equal(CheckResult.Pass, outcome.Result);
    }

    [Theory]
    [InlineData("v1", "[]")]
    [InlineData("1.0.0", """[ { "tag_name": "1.0.0", "draft": false, "body": "" } ]""")]
    [InlineData("1.0.0", """[ { "tag_name": "1.0.0", "draft": true, "body": "Notes" } ]""")]
    public void GIT2_fails_without_a_noted_version(string tag, string releases)
    {
        using var repository = new FixtureRepository();
        repository.Commit();
        repository.Git("tag", tag);

        Assert.Equal(CheckResult.Fail, Run(repository, "GIT-2", new GitAndGitHub(_ => releases)).Outcome.Result);
    }

    [Fact]
    public void History_checks_refuse_a_shallow_source()
    {
        using var repository = new FixtureRepository();
        repository.Commit("feat: one");
        repository.Commit("feat: two");
        using var folder = new TempFolder();
        var shallow = Path.Combine(folder.Path, "shallow");
        repository.Git("clone", "--quiet", "--depth", "1", new Uri(repository.Path).AbsoluteUri, shallow);
        var snapshot = new RepositorySnapshot(shallow, []);
        var context = Fixtures.Context(snapshot, new ProcessRunner(), shallow, shallow);

        Assert.Throws<ToolUnavailableException>(
            () => new AuthorAddressCheck(context).Run(snapshot, Fixtures.Definition("SEC-2"), "app"));
    }

    /// <summary>Real git, and GitHub answers written after the shape of real ones.</summary>
    private sealed class GitAndGitHub(Func<string, string>? answer = null) : IProcessRunner
    {
        private readonly ProcessRunner _real = new();

        public ProcessResult Run(string tool, IReadOnlyList<string> arguments, string? workingDirectory = null)
        {
            if (tool != "gh")
            {
                return _real.Run(tool, arguments, workingDirectory);
            }

            return answer is null
                ? new ProcessResult(1, "", "gh: not logged in")
                : new ProcessResult(0, answer(arguments[^1]), "");
        }
    }
}
