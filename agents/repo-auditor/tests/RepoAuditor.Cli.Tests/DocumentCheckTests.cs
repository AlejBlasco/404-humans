using RepoAuditor.Cli.Checks;

namespace RepoAuditor.Cli.Tests;

public class DocumentCheckTests
{
    [Theory]
    [InlineData("README.md", "# App\n\n## 3. Architecture\n")]
    [InlineData("README.md", "## 🏗️ Arquitectura del sistema\n")]
    [InlineData("docs/architecture/overview.md", "Text")]
    [InlineData("ARCHITECTURE.md", "Text")]
    public void ARQ1_passes_with_a_heading_or_a_document(string file, string content) =>
        Assert.Equal(CheckResult.Pass, Fixtures.Run("ARQ-1", (file, content)).Result);

    [Theory]
    [InlineData("# App\n\nThe architecture is nice.\n")]
    [InlineData("# App\n\n```\n## Architecture\n```\n")]
    [InlineData("## Architectures we rejected\n")]
    public void ARQ1_fails_without_them(string readme) =>
        Assert.Equal(CheckResult.Fail, Fixtures.Run("ARQ-1", ("README.md", readme)).Result);

    [Theory]
    [InlineData("docs/adr/0001-use-postgres.md", "Text")]
    [InlineData("docs/technical/issue.md", "## Decisiones de Diseño y Alternativas\n")]
    public void DEC1_passes_with_a_decision_file_or_heading(string file, string content) =>
        Assert.Equal(CheckResult.Pass, Fixtures.Run("DEC-1", (file, content)).Result);

    [Theory]
    [InlineData("docs/adr/template.md", "Text")]
    [InlineData("README.md", "## Decisions\n")]
    public void DEC1_fails_outside_the_closed_list(string file, string content) =>
        Assert.Equal(CheckResult.Fail, Fixtures.Run("DEC-1", (file, content)).Result);

    [Theory]
    [InlineData("README.md", "## Known limitations\n")]
    [InlineData("docs/notes.md", "### Limitaciones\n")]
    [InlineData("TECHNICAL_DEBT.md", "Text")]
    public void DEC3_passes_with_a_limitations_file_or_heading(string file, string content) =>
        Assert.Equal(CheckResult.Pass, Fixtures.Run("DEC-3", (file, content)).Result);

    [Fact]
    public void DEC3_fails_without_them() =>
        Assert.Equal(CheckResult.Fail, Fixtures.Run("DEC-3", ("README.md", "# App\n")).Result);

    [Theory]
    [InlineData("![screenshot](docs/home.png)")]
    [InlineData("<img src=\"home.png\" width=\"400\">")]
    [InlineData("[Live demo](https://example.com)")]
    [InlineData("[Aplicación en producción](https://example.com)")]
    [InlineData("## Usage examples")]
    public void DOC4_passes_when_the_readme_shows_the_project(string line) =>
        Assert.Equal(CheckResult.Pass, Fixtures.Run("DOC-4", ("README.md", $"# App\n\n{line}\n")).Result);

    [Theory]
    [InlineData("![build](https://img.shields.io/badge/build-ok-green)")]
    [InlineData("[![build](https://github.com/o/r/actions/workflows/ci.yml/badge.svg)](https://github.com/o/r/actions)")]
    [InlineData("[Delivery notes](notes.md)")]
    [InlineData("`![example](x.png)`")]
    public void DOC4_fails_with_only_badges_or_unrelated_links(string line) =>
        Assert.Equal(CheckResult.Fail, Fixtures.Run("DOC-4", ("README.md", $"# App\n\n{line}\n")).Result);

    [Fact]
    public void DOC2_fails_on_a_cited_path_that_does_not_exist()
    {
        var outcome = Fixtures.Run("DOC-2", ("README.md", "# App\n\nRead [setup](docs/setup.md#run).\n"));

        Assert.Equal(CheckResult.Fail, outcome.Result);
        Assert.Equal("README.md:3", Assert.Single(outcome.Evidence).Location);
    }

    [Fact]
    public void DOC2_fails_on_a_path_with_the_wrong_case() =>
        Assert.Equal(CheckResult.Fail, Fixtures.Run("DOC-2", ("README.md", "[s](Docs/setup.md)"), ("docs/setup.md", "x")).Result);

    [Fact]
    public void DOC2_is_not_verified_when_the_cited_paths_exist() => Assert.Equal(
        CheckResult.NotVerified,
        Fixtures.Run(
            "DOC-2",
            ("README.md", "[a](./docs/setup.md) [b](docs/) [c](#top) [d](https://example.com) [e](../../issues) [f](mailto:a@example.com)"),
            ("docs/setup.md", "x")).Result);

    [Fact]
    public void DOC2_says_that_kit_docs_are_not_built()
    {
        var outcome = Fixtures.RunAs("kit-docs", "DOC-2", ("README.md", "# Kit\n"));

        Assert.Equal(CheckResult.NotVerified, outcome.Result);
        Assert.Equal("Cited paths exist. kit-docs repositories are not restored or built. The rest needs a model.", outcome.Reason);
    }
}
