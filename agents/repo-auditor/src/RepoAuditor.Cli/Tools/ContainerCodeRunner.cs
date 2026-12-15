using RepoAuditor.Cli.Checklist;

namespace RepoAuditor.Cli.Tools;

/// <summary>
/// Runs the audited code in containers ([ADR 0011](../../../../docs/adr/0011-isolated-execution.md)). The code
/// sees a copy of the repository, a folder of packages and a folder for test reports, and nothing else of
/// this machine: no variable, no home folder, no credentials, no container engine socket. Restore goes through
/// a proxy that allows only the package hosts; every other step has no network.
/// </summary>
public sealed class ContainerCodeRunner(
    IProcessRunner runner, IsolationSettings settings, string folder, string packages, string reports) : ICodeRunner
{
    private const string Prefix = "repo-auditor-";
    private readonly string _id = Guid.NewGuid().ToString("N")[..12];
    private readonly string _work = "/work/" + Path.GetFileName(folder);
    private int _count;
    private string? _user;
    private string? _network;
    private string? _proxy;
    private string? _proxyFolder;
    private bool _proxyReady;

    /// <summary>Whether a container engine answers. Without one the audited code does not run.</summary>
    public static bool EngineAvailable(IProcessRunner runner)
    {
        try
        {
            return runner.Run("docker", ["version", "--format", "{{.Server.Version}}"]).ExitCode == 0;
        }
        catch (ToolUnavailableException)
        {
            return false;
        }
    }

    public string Description => "in containers: restore through a proxy of the package hosts, no network afterwards";

    public ProcessResult Dotnet(CodeNetwork network, IReadOnlyList<string> arguments)
    {
        var name = $"{Prefix}run-{_id}-{Interlocked.Increment(ref _count)}";
        List<string> docker = ["run", "--rm", "--name", name, .. Limits(settings.Memory, settings.Cpus, settings.Processes), .. Identity(), .. Environment("/packages")];
        if (network == CodeNetwork.None)
        {
            docker.AddRange(["--network", "none"]);
        }
        else
        {
            var proxy = StartProxy();
            docker.AddRange(["--network", _network!, "-e", $"HTTPS_PROXY={proxy}", "-e", $"HTTP_PROXY={proxy}"]);
        }

        docker.AddRange(["-v", $"{folder}:{_work}", "-v", $"{packages}:/packages", "-v", $"{reports}:/results", "-w", _work, settings.Image, "dotnet", .. arguments]);
        try
        {
            return Checked(runner.Run("docker", docker));
        }
        catch (ToolUnavailableException)
        {
            // Stopping the docker command does not stop the container.
            Remove(name);
            throw;
        }
    }

    public string ReportsPath(string hostFolder) => "/results/" + Path.GetRelativePath(reports, hostFolder).Replace('\\', '/');

    public void Dispose()
    {
        if (_proxy is not null)
        {
            Remove(_proxy);
        }

        if (_network is not null)
        {
            Try(["network", "rm", _network]);
        }

        if (_proxyFolder is not null && Directory.Exists(_proxyFolder))
        {
            Directory.Delete(_proxyFolder, recursive: true);
        }
    }

    /// <summary>The engine failing is not a finding about the code: the step could not run.</summary>
    private static ProcessResult Checked(ProcessResult result)
    {
        var reason = result.ExitCode switch
        {
            125 => "The container engine could not start the container",
            126 or 127 => "The image has no usable .NET SDK",
            137 => "The code was stopped because it used more than its limits or was killed",
            _ => null,
        };
        if (reason is null)
        {
            return result;
        }

        var detail = result.Error.Trim().Split('\n')[^1].Trim();
        throw new ToolUnavailableException(detail.Length == 0 ? reason + "." : $"{reason}: {detail}");
    }

    private static string[] Limits(string memory, string cpus, int processes) =>
    [
        "--cap-drop", "ALL", "--security-opt", "no-new-privileges",
        "--memory", memory, "--memory-swap", memory, "--cpus", cpus, "--pids-limit", processes.ToString(System.Globalization.CultureInfo.InvariantCulture),
    ];

    /// <summary>On Linux the files of the copy belong to the user of this machine, so the code runs as that user.</summary>
    private string[] Identity()
    {
        if (OperatingSystem.IsWindows())
        {
            return [];
        }

        _user ??= $"{runner.Run("id", ["-u"]).Output.Trim()}:{runner.Run("id", ["-g"]).Output.Trim()}";
        return ["--user", _user];
    }

    // Nothing of this machine is passed: only these. The packages go to a folder that the code can write.
    private static string[] Environment(string packagesFolder) =>
    [
        "-e", "HOME=/tmp", "-e", "DOTNET_CLI_HOME=/tmp", "-e", $"NUGET_PACKAGES={packagesFolder}", "-e", "NUGET_HTTP_CACHE_PATH=/tmp/nuget-http",
        "-e", "DOTNET_NOLOGO=1", "-e", "DOTNET_CLI_TELEMETRY_OPTOUT=1", "-e", "DOTNET_CLI_UI_LANGUAGE=en", "-e", "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1",
        "-e", "MSBUILDDISABLENODEREUSE=1", "-e", "UseSharedCompilation=false",
    ];

    /// <summary>An internal network that holds the code and the proxy, and the proxy alone reaches the package hosts.</summary>
    private string StartProxy()
    {
        if (!_proxyReady)
        {
            Start();
            _proxyReady = true;
        }

        return $"http://{_proxy}:{PackageProxy.Port}";

        void Start()
        {
            var network = $"{Prefix}net-{_id}";
            var proxy = $"{Prefix}proxy-{_id}";
            _proxyFolder = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(folder))!, $"proxy-{_id}")).FullName;
            File.WriteAllText(Path.Combine(_proxyFolder, PackageProxy.FileName), PackageProxy.Source);

            Require(runner.Run("docker", ["network", "create", "--internal", network]), "The network for the restore could not be created");
            _network = network;
            Require(
                runner.Run("docker",
                [
                    "run", "--detach", "--name", proxy, .. Limits("512m", "1", 256), .. Identity(), .. Environment("/tmp/packages"),
                    "-v", $"{_proxyFolder}:/proxy:ro", settings.Image,
                    "dotnet", "run", $"/proxy/{PackageProxy.FileName}", "--", PackageProxy.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), string.Join(',', settings.PackageHosts),
                ]),
                "The proxy for the restore could not be started");
            _proxy = proxy;

            // The proxy has to reach the package hosts and the code has to reach the proxy: it joins both networks.
            Require(runner.Run("docker", ["network", "connect", network, proxy]), "The proxy could not join the network of the restore");
            WaitUntilListening(proxy);
        }
    }

    private void WaitUntilListening(string proxy)
    {
        var limit = DateTime.UtcNow.AddMinutes(2);
        while (DateTime.UtcNow < limit)
        {
            var log = runner.Run("docker", ["logs", proxy]);
            if ((log.Output + log.Error).Contains("listening", StringComparison.Ordinal))
            {
                return;
            }

            if (runner.Run("docker", ["inspect", "--format", "{{.State.Running}}", proxy]).Output.Trim() != "true")
            {
                throw new ToolUnavailableException($"The proxy for the restore stopped: {Tail(log.Output + log.Error)}");
            }

            Thread.Sleep(500);
        }

        throw new ToolUnavailableException("The proxy for the restore did not start within 2 minutes.");
    }

    /// <summary>The last lines of a log: the reason of a failure is rarely the very last line.</summary>
    private static string Tail(string text) =>
        string.Join(" | ", text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(4));

    private static void Require(ProcessResult result, string message)
    {
        if (result.ExitCode != 0)
        {
            var detail = result.Error.Trim().Split('\n')[^1].Trim();
            throw new ToolUnavailableException($"{message}: {detail}");
        }
    }

    private void Remove(string container) => Try(["rm", "--force", container]);

    private void Try(string[] arguments)
    {
        try
        {
            runner.Run("docker", arguments);
        }
        catch (ToolUnavailableException)
        {
            // It is reported next to why the step did not finish.
        }
    }
}
