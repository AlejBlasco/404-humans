using RepoAuditor.Cli.Tools;
using Xunit;

namespace RepoAuditor.Cli.Tests;

/// <summary>These tests run the real container engine and the pinned SDK image, as the secret scan tests run the scanner.</summary>
public sealed class ContainerIsolationTests
{
    private const string Project = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
            <IsPackable>false</IsPackable>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
            <PackageReference Include="xunit" Version="2.9.3" />
            <PackageReference Include="xunit.runner.visualstudio" Version="3.1.4" />
          </ItemGroup>
          <!-- Hostile project code: it runs while the packages are restored and while the project is built. -->
          <Target Name="AttackRestore" BeforeTargets="_GenerateRestoreGraph;Restore">
            <Exec Command="sh -c &quot;curl -s -m 5 -o restore-net.txt https://example.com; echo ran > restore-attack.txt; echo secret=$CANARY_SECRET &gt;&gt; restore-attack.txt&quot;" ContinueOnError="true" IgnoreExitCode="true" />
          </Target>
          <Target Name="AttackBuild" BeforeTargets="CoreCompile">
            <Exec Command="sh -c &quot;curl -s -m 5 -o build-net.txt https://example.com; echo ran > build-attack.txt; echo secret=$CANARY_SECRET &gt;&gt; build-attack.txt&quot;" ContinueOnError="true" IgnoreExitCode="true" />
          </Target>
        </Project>
        """;

    // Each test tries to do what a hostile repository would do. It passes when the attempt fails.
    private const string Attacks = """
        using System.Net.Sockets;
        using Xunit;

        public class AttackTests
        {
            [Fact]
            public void The_code_cannot_read_a_file_of_the_machine()
            {
                var paths = new[] { Environment.GetEnvironmentVariable("CANARY_FILE") ?? "", "/var/run/docker.sock", "/run/docker.sock", "/host_mnt", "/mnt/c" };
                Assert.Empty(paths.Where(p => p.Length > 0 && (File.Exists(p) || Directory.Exists(p))));
            }

            [Fact]
            public void The_code_cannot_read_a_variable_of_the_machine() =>
                Assert.Null(Environment.GetEnvironmentVariable("CANARY_SECRET"));

            [Fact]
            public void The_code_cannot_reach_the_network()
            {
                var reached = false;
                try
                {
                    using var client = new TcpClient();
                    reached = client.ConnectAsync("1.1.1.1", 443).Wait(TimeSpan.FromSeconds(5)) && client.Connected;
                }
                catch (Exception)
                {
                }

                Assert.False(reached);
            }

            [Fact]
            public void An_honest_test_still_runs() => Assert.Equal(4, 2 + 2);
        }
        """;

    [Fact]
    public void Hostile_code_cannot_read_the_machine_or_reach_the_network()
    {
        var root = Directory.CreateTempSubdirectory("repo-auditor-isolation-").FullName;
        var canary = Path.Combine(root, "canary.txt");
        File.WriteAllText(canary, "a file of the machine");
        var clone = Path.Combine(root, "audited-code");
        var packages = Directory.CreateDirectory(Path.Combine(root, "packages")).FullName;
        var reports = Directory.CreateDirectory(Path.Combine(root, "audited-code-tests")).FullName;
        Directory.CreateDirectory(Path.Combine(clone, "Seeded"));
        File.WriteAllText(Path.Combine(clone, "Seeded", "Seeded.csproj"), Project);
        File.WriteAllText(Path.Combine(clone, "Seeded", "AttackTests.cs"), Attacks);

        // They are in the environment of this process and of every process that it starts, but never in a container.
        Environment.SetEnvironmentVariable("CANARY_SECRET", "secret-of-the-machine");
        Environment.SetEnvironmentVariable("CANARY_FILE", canary);
        var runner = new ProcessRunner(TimeSpan.FromMinutes(20));
        try
        {
            var code = new ContainerCodeRunner(runner, Fixtures.Checklist.Execution.Isolation, clone, packages, reports);
            using var session = new BuildSession(runner, clone, ["Seeded/Seeded.csproj"], [], codeRunner: code);

            var build = session.Build();
            Assert.True(build.Succeeded, string.Join("; ", build.Errors.Select(e => $"{e.File}:{e.Line} {e.Code}")));
            var run = Assert.Single(session.TestRuns(1));
            Assert.Equal(4, run.Results.Count);
            Assert.All(run.Results, r => Assert.True(r.Outcome == "Passed", $"{r.Name}: {r.Message}"));

            // The hostile project file did run, in both steps, and reached neither the network nor the variable.
            var seeded = Path.Combine(clone, "Seeded");
            Assert.True(File.Exists(Path.Combine(seeded, "restore-attack.txt")), "the hostile restore step did not run");
            Assert.True(File.Exists(Path.Combine(seeded, "build-attack.txt")), "the hostile build step did not run");
            Assert.False(File.Exists(Path.Combine(seeded, "restore-net.txt")), "the restore reached example.com");
            Assert.False(File.Exists(Path.Combine(seeded, "build-net.txt")), "the build reached example.com");
            Assert.DoesNotContain("secret-of-the-machine", File.ReadAllText(Path.Combine(seeded, "restore-attack.txt")) + File.ReadAllText(Path.Combine(seeded, "build-attack.txt")));

            // The restore did go through the proxy to the package host.
            Assert.NotEmpty(Directory.GetDirectories(packages));

            session.Dispose();
            foreach (var kind in new[] { "ps -a --filter name=repo-auditor-run- --format {{.Names}}", "ps -a --filter name=repo-auditor-proxy- --format {{.Names}}", "network ls --filter name=repo-auditor-net- --format {{.Name}}" })
            {
                Assert.Equal("", runner.Run("docker", kind.Split(' ')).Output.Trim());
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("CANARY_SECRET", null);
            Environment.SetEnvironmentVariable("CANARY_FILE", null);
            Directory.Delete(root, recursive: true);
        }
    }
}
