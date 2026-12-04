using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace RepoAuditor.Cli.Configuration;

public sealed class AuditorConfiguration
{
    public List<string> AllowedEmails { get; set; } = [];

    public SecretScanConfiguration SecretScan { get; set; } = new();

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
