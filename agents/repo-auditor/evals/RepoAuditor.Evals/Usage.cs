using System.Text.Json;

namespace RepoAuditor.Evals;

/// <summary>Tokens, duration and cost of one model run, as noted from what the host tool exposes.</summary>
public sealed record RunUsage(
    bool Available,
    bool Estimate,
    string? Source,
    long Input,
    long Output,
    long CacheRead,
    long CacheCreation,
    long Total,
    double? DurationSeconds,
    double? CostUsd)
{
    public static RunUsage NotAvailable { get; } = new(false, false, null, 0, 0, 0, 0, 0, null, null);

    /// <summary>
    /// Reads usage.json. A missing file, or <c>"available": false</c>, is not available. What a model says about
    /// its own use is rejected, and so are tokens that do not say how they were attributed to the run.
    /// </summary>
    public static (RunUsage Usage, string? Problem) Read(string file)
    {
        if (!File.Exists(file))
        {
            return (NotAvailable, null);
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            var root = document.RootElement;
            if (root.TryGetProperty("available", out var available) && available.ValueKind == JsonValueKind.False)
            {
                return (NotAvailable, null);
            }

            var source = Text(root, "source");
            if (string.IsNullOrWhiteSpace(source) || source.Contains("self", StringComparison.OrdinalIgnoreCase) || source.Contains("model-reported", StringComparison.OrdinalIgnoreCase))
            {
                return (NotAvailable, $"{file}: usage needs a source that is not the model's own report.");
            }

            var estimate = root.TryGetProperty("estimate", out var flag) && flag.ValueKind == JsonValueKind.True;
            if (!estimate && string.IsNullOrWhiteSpace(Text(root, "attribution")))
            {
                return (NotAvailable, $"{file}: measured tokens need an attribution, such as one-audit-per-session.");
            }

            var input = Number(root, "input");
            var output = Number(root, "output");
            var cacheRead = Number(root, "cacheRead");
            var cacheCreation = Number(root, "cacheCreation");
            var total = root.TryGetProperty("total", out _) ? Number(root, "total") : input + output + cacheRead + cacheCreation;
            return (new RunUsage(true, estimate, source, input, output, cacheRead, cacheCreation, total, Optional(root, "durationSeconds"), Optional(root, "costUsd")), null);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
        {
            return (NotAvailable, $"{file}: not a valid usage file ({exception.Message}).");
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long Number(JsonElement root, string name) => root.TryGetProperty(name, out var value) ? value.GetInt64() : 0;

    private static double? Optional(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
}
