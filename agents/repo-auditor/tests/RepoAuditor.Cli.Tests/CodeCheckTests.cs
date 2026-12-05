using RepoAuditor.Cli.Checks;

namespace RepoAuditor.Cli.Tests;

public class CodeCheckTests
{
    private static (string, string) Project(string name, params string[] references) => (
        $"src/{name}/{name}.csproj",
        $"<Project><ItemGroup>{string.Concat(references.Select(r => $"<ProjectReference Include=\"..\\{r}\\{r}.csproj\" />"))}</ItemGroup></Project>");

    [Fact]
    public void ARQ2_fails_on_a_circular_reference()
    {
        var outcome = Fixtures.Run("ARQ-2", Project("A", "B"), Project("B", "C"), Project("C", "A"));

        Assert.Equal(CheckResult.Fail, outcome.Result);
        Assert.Contains("circular reference", Assert.Single(outcome.Evidence).Detail);
    }

    [Fact]
    public void ARQ2_is_not_verified_without_cycles()
    {
        var outcome = Fixtures.Run("ARQ-2", Project("A", "B", "C"), Project("B", "C"), Project("C"));

        Assert.Equal(CheckResult.NotVerified, outcome.Result);
        Assert.Contains("No cycles among 3 projects", outcome.Reason);
    }

    [Theory]
    [InlineData("src/A.cs", "// var total = 0;\n// foreach (var item in items)\n// {\n//     total += item;\n// }\n")]
    [InlineData(".github/workflows/ci.yml", "jobs:\n  a:\n    steps:\n      # - name: Report\n      #   uses: x/y@v1\n      #   with:\n      #     a: b\n      #     c: d\n")]
    [InlineData("src/A.cs", "// TODO: handle errors\n")]
    [InlineData("scripts/run.ps1", "# FIXME later\n")]
    public void COD3_fails_on_leftover_code(string file, string content) =>
        Assert.Equal(CheckResult.Fail, Fixtures.Run("COD-3", (file, content)).Result);

    [Theory]
    [InlineData("src/A.cs", "// var a = 1;\n// var b = 2;\n// var c = 3;\n// var d = 4;\nvar e = 5;\n")]
    [InlineData("src/A.cs", "/// <summary>\n/// var a = 1;\n/// var b = 2;\n/// var c = 3;\n/// var d = 4;\n/// var e = 5;\n")]
    [InlineData("src/A.cs", "// This service keeps the totals of every order\n// and it was split from the billing service\n// because both changed for different reasons.\n// Totals are cached for one minute\n// since prices rarely change.\n")]
    [InlineData(".github/workflows/ci.yml", "# This workflow builds the solution.\n# It runs on every pull request\n# and on every push to main.\n# Keep it fast.\n# Ask before adding steps.\n")]
    [InlineData("src/A.cs", "// TODO(#12): handle errors\n")]
    [InlineData("src/A.cs", "var todo = \"TODO\";\n")]
    [InlineData("src/wwwroot/lib/x.js", "// TODO: third party\n")]
    [InlineData("README.md", "<!-- TODO -->\n")]
    public void COD3_is_not_verified_without_findings(string file, string content) =>
        Assert.Equal(CheckResult.NotVerified, Fixtures.Run("COD-3", (file, content)).Result);

    [Theory]
    [InlineData("tests/A.cs", "[InlineData(\"src/A.cs\", \"// TODO: handle errors\\n\")]\n")]
    [InlineData("tests/A.cs", "[InlineData(\"README.md\", \"<!-- TODO -->\\n\")]\n")]
    [InlineData("tests/A.cs", "var a = \"say \\\"hi\\\" // TODO\";\n")]
    [InlineData("src/a.js", "const a = '// FIXME';\n")]
    [InlineData("src/a.ts", "const a = `# HACK`;\n")]
    public void COD3_ignores_markers_inside_string_literals(string file, string content) =>
        Assert.Equal(CheckResult.NotVerified, Fixtures.Run("COD-3", (file, content)).Result);

    [Theory]
    [InlineData("src/A.cs", "var a = \"x\"; // TODO: handle errors\n")]
    [InlineData("src/A.cs", "var a = '\"'; // TODO: handle errors\n")]
    [InlineData("src/A.cs", "Run(); // don't forget // TODO the 'rest'\n")]
    [InlineData("src/a.js", "const q = /\"/; // TODO: escape\n")]
    [InlineData("scripts/run.sh", "echo it's done # TODO the user's part\n")]
    [InlineData("src/A.cs", "var path = @\"C:\\\"; // TODO: configure\n")]
    public void COD3_fails_on_a_marker_in_a_comment_next_to_quotes(string file, string content) =>
        Assert.Equal(CheckResult.Fail, Fixtures.Run("COD-3", (file, content)).Result);

    [Theory]
    [InlineData("DEP-1", "docker-compose.yml", "services: {}\n")]
    [InlineData("DEP-1", "src/Api/Dockerfile", "FROM scratch\n")]
    [InlineData("DEP-3", "src/A/A.csproj", "<Project><ItemGroup><PackageReference Include=\"Serilog.AspNetCore\" Version=\"1\" /></ItemGroup></Project>")]
    [InlineData("DEP-3", "src/A/Program.cs", "app.MapHealthChecks(\"/health\");\n")]
    public void Signal_checks_collect_evidence_and_stay_not_verified(string id, string file, string content)
    {
        var outcome = Fixtures.Run(id, (file, content));

        Assert.Equal(CheckResult.NotVerified, outcome.Result);
        Assert.StartsWith(file, Assert.Single(outcome.Evidence).Location);
    }

    [Theory]
    [InlineData("DEP-1")]
    [InlineData("DEP-3")]
    public void Signal_checks_without_signals_have_no_evidence(string id)
    {
        var outcome = Fixtures.Run(id, ("README.md", "# App\n"));

        Assert.Equal(CheckResult.NotVerified, outcome.Result);
        Assert.Empty(outcome.Evidence);
    }
}
