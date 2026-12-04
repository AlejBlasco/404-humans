using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace RepoAuditor.Cli.Configuration;

public sealed class AuditorConfiguration
{
    public List<string> AllowedEmails { get; set; } = [];

    public SecretScanConfiguration SecretScan { get; set; } = new();

    public List<ValidationScript> ValidationScripts { get; set; } = [];

    public static AuditorConfiguration Load(string path) =>
        File.Exists(path)
            ? Parse(File.ReadAllText(path))
            : throw new UsageException($"Configuration file not found: {path}");

    public static AuditorConfiguration Parse(string yaml)
    {
        var deserializer = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build();
        AuditorConfiguration configuration;
        try
        {
            configuration = deserializer.Deserialize<AuditorConfiguration>(yaml) ?? new AuditorConfiguration();
        }
        catch (YamlException exception)
        {
            throw new UsageException($"Invalid configuration at line {exception.Start.Line}: {exception.Message}");
        }

        var exclusions = configuration.SecretScan?.Exclusions ?? [];
        if (exclusions.Any(e => e is null
            || string.IsNullOrWhiteSpace(e.Repository)
            || string.IsNullOrWhiteSpace(e.Fingerprint)
            || string.IsNullOrWhiteSpace(e.Reason)))
        {
            throw new UsageException("Invalid configuration: every exclusion needs a repository, a fingerprint and a reason.");
        }

        if (configuration.ValidationScripts?.Any(v => v is null
            || string.IsNullOrWhiteSpace(v.Repository)
            || string.IsNullOrWhiteSpace(v.Command)) == true)
        {
            throw new UsageException("Invalid configuration: every validation script needs a repository and a command.");
        }

        configuration.AllowedEmails ??= [];
        configuration.ValidationScripts ??= [];
        configuration.SecretScan ??= new SecretScanConfiguration();
        configuration.SecretScan.Exclusions ??= [];

        return configuration;
    }
}

public sealed class SecretScanConfiguration
{
    public List<SecretExclusion> Exclusions { get; set; } = [];
}

public sealed class SecretExclusion
{
    public string Repository { get; set; } = "";

    public string Fingerprint { get; set; } = "";

    public string Reason { get; set; } = "";
}

/// <summary>A documentation validation script of one repository, which CI-3 accepts in kit-docs.</summary>
public sealed class ValidationScript
{
    public string Repository { get; set; } = "";

    public string Command { get; set; } = "";
}
