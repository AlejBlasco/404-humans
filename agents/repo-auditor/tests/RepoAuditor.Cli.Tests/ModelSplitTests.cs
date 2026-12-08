using RepoAuditor.Cli.Checklist;
using RepoAuditor.Cli.Checks;

namespace RepoAuditor.Cli.Tests;

public class ModelSplitTests
{
    private const string Adr = "# ADR 0001: Title\n\n## Options considered\n\n### Option A\n\n## Decision\n";

    [Fact]
    public void Every_check_that_uses_a_model_has_a_definition_and_a_reason()
    {
        var expected = Fixtures.Checklist.Checks.Where(c => c.Kind != "S").Select(c => c.Id).Order();

        Assert.Equal(17, Fixtures.Checklist.ModelParts.Count);
        Assert.Equal(expected, Fixtures.Checklist.ModelParts.Select(p => p.Id).Order());
        Assert.All(Fixtures.Checklist.ModelParts, p => Assert.False(string.IsNullOrWhiteSpace(p.Definition) || string.IsNullOrWhiteSpace(p.Reason)));
    }

    [Fact]
    public void Rejects_a_model_check_without_a_model_part() => Assert.Throws<ChecklistException>(() => ChecklistLoader.Parse(
        """
        version: 1
        criteria: [ { id: SEC, name: Security, weight: 100 } ]
        secretScanCheck: SEC-1
        checks: [ { id: SEC-1, kind: S, priority: P2 }, { id: SEC-4, kind: M, priority: P2 } ]
        """));

    [Theory]
    [InlineData("src/A.cs", "try { Run(); } catch { }")]
    [InlineData("src/A.cs", "try { Run(); } catch (Exception) { }")]
    [InlineData("src/A.cs", "try { Run(); }\ncatch (IOException e) when (e.HResult == 1)\n{\n}\n")]
    public void COD4_fails_on_an_empty_catch_block(string file, string content)
    {
        var outcome = Fixtures.Run("COD-4", (file, content));

        Assert.Equal(CheckResult.Fail, outcome.Result);
        Assert.StartsWith("src/A.cs:", Assert.Single(outcome.Evidence).Location);
    }

    [Theory]
    [InlineData("src/A.cs", "try { Run(); } catch (Exception e) { Log(e); }")]
    [InlineData("src/A.cs", "try { Run(); } catch { throw; }")]
    [InlineData("src/A.cs", "// try { Run(); } catch { }")]
    [InlineData("src/A.cs", "var a = \"try { } catch { }\";")]
    [InlineData("src/A.cs", "[InlineData(\"x\", \"var a = \\\"try { } catch { }\\\";\")]")]
    [InlineData("src/A.cs", "var a = @\"say \"\"hi\"\" and try { } catch { }\";")]
    [InlineData("src/obj/A.cs", "try { Run(); } catch { }")]
    [InlineData("README.md", "try { Run(); } catch { }")]
    public void COD4_is_not_verified_without_an_empty_catch_block(string file, string content) =>
        Assert.Equal(CheckResult.NotVerified, Fixtures.Run("COD-4", (file, content)).Result);

    [Fact]
    public void COD4_reports_the_line_of_the_catch_block()
    {
        var outcome = Fixtures.Run("COD-4", ("src/A.cs", "class A\n{\n    void M()\n    {\n        try { Run(); }\n        catch { }\n    }\n}\n"));

        Assert.Equal("src/A.cs:6", Assert.Single(outcome.Evidence).Location);
    }

    [Fact]
    public void DEC2_fails_for_a_record_without_options()
    {
        var outcome = Fixtures.Run("DEC-2", ("docs/adr/0001-a.md", Adr), ("docs/adr/0002-b.md", "# ADR 0002: Title\n\n## Decision\n"));

        Assert.Equal(CheckResult.Fail, outcome.Result);
        Assert.Equal("docs/adr/0002-b.md", Assert.Single(outcome.Evidence).Location);
    }

    [Fact]
    public void DEC2_is_not_verified_when_every_record_has_options()
    {
        var outcome = Fixtures.Run("DEC-2", ("docs/adr/0001-a.md", Adr), ("docs/adr/0002-b.md", Adr));

        Assert.Equal(CheckResult.NotVerified, outcome.Result);
        Assert.Contains("2 decision records", outcome.Reason);
    }

    [Theory]
    [InlineData("docs/adr/template.md", "# ADR NNNN\n")]
    [InlineData("README.md", "# App\n")]
    public void DEC2_without_numbered_records_is_not_verified_and_has_no_evidence(string file, string content)
    {
        var outcome = Fixtures.Run("DEC-2", (file, content));

        Assert.Equal(CheckResult.NotVerified, outcome.Result);
        Assert.Empty(outcome.Evidence);
    }
}
