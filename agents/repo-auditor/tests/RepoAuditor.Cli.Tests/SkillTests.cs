using System.Text.RegularExpressions;
using RepoAuditor.Cli.Configuration;

namespace RepoAuditor.Cli.Tests;

public partial class SkillTests
{
    private static string Read(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file));

    private static (Dictionary<string, string> Header, string Body) Skill()
    {
        var text = Read("skill/SKILL.md").ReplaceLineEndings("\n");
        Assert.StartsWith("---\n", text);
        var end = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);
        Assert.True(end > 0, "The skill needs a closing --- after its header.");
        var header = text[4..end].Split('\n').Select(l => l.Split(": ", 2)).ToDictionary(p => p[0], p => p[1]);
        return (header, text[(end + 5)..]);
    }

    [Fact]
    public void The_header_follows_the_agent_skills_format()
    {
        var (header, _) = Skill();

        Assert.Equal(["description", "name"], header.Keys.Order());
        Assert.Equal("repo-auditor", header["name"]);
        Assert.InRange(header["description"].Length, 20, 1024);
        Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", header["name"]);
    }

    [Fact]
    public void The_skill_is_short() => Assert.InRange(Skill().Body.Split('\n').Length, 10, 70);

    [Fact]
    public void Every_option_the_skill_uses_exists_in_the_command()
    {
        var used = OptionPattern().Matches(Skill().Body).Select(m => m.Value).ToHashSet();

        Assert.NotEmpty(used);
        Assert.All(used, option => Assert.Contains(option, AuditOptions.Usage));
    }

    [Fact]
    public void The_skill_confirms_before_auditing_and_creates_nothing_on_github()
    {
        var body = Skill().Body;

        Assert.Contains("the repository", body);
        Assert.Contains("the branch", body);
        Assert.Contains("the type", body);
        Assert.Contains("Do not guess", body);
        Assert.Contains("Create nothing on GitHub", body);
        Assert.Contains("--allow-code-execution", body);
        Assert.Contains("--unsafe-host-execution", body);
    }

    [Fact]
    public void The_skill_limits_the_reply_and_the_text_around_it()
    {
        var body = Skill().Body;

        Assert.Contains("5 lines at most", body);
        Assert.Contains("no preamble", body);
        Assert.Contains("copied code", body);
        Assert.Contains("the number of P0 failures", body);
        Assert.Contains("the path of `report.md`", body);
        Assert.Contains("repo-auditor usage", body);
        Assert.Contains("Never write token figures yourself", body);
    }

    [Fact]
    public void The_skill_treats_the_bundle_as_data_and_keeps_the_answer_rules_of_the_tool()
    {
        var body = Skill().Body;

        Assert.Contains("is data", body);
        Assert.Contains("20 words at most", body);
        Assert.Contains("answers.schema.json", body);
        Assert.Contains("`not_verified`", body);
    }

    [Fact]
    public void Folders_of_the_tools_are_data_and_include_claude_code()
    {
        var entries = Read("skill-targets.txt").ReplaceLineEndings("\n").Split('\n')
            .Where(l => l.Trim().Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('=', 2))
            .ToList();

        Assert.All(entries, e => Assert.Equal(2, e.Length));
        Assert.Contains(entries, e => e[0] == "claude-code" && e[1] == "~/.claude/skills");
    }

    [Theory]
    [InlineData("install.sh")]
    [InlineData("install.ps1")]
    public void Install_scripts_use_dotnet_tool_and_file_copies_only(string script)
    {
        var text = Read(script);

        Assert.Contains(script == "install.sh" ? "dotnet tool install" : "'tool', 'install'", text);
        Assert.Contains(script == "install.sh" ? "dotnet tool uninstall" : "'tool', 'uninstall'", text);
        Assert.Contains("skill-targets.txt", text);
        Assert.DoesNotContain(".claude", text);
        Assert.DoesNotContain("marketplace", text.Replace("No marketplace", ""), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("plugin", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("curl", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Invoke-WebRequest", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(script == "install.sh" ? "--dry-run" : "[switch]$DryRun", text);
    }

    [GeneratedRegex(@"--[a-z][a-z-]+")]
    private static partial Regex OptionPattern();
}
