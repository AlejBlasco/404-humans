using System.Globalization;
using System.Text.Json;
using RepoAuditor.Cli.Configuration;

namespace RepoAuditor.Cli.Reporting;

/// <summary>The tokens of one model, as the host tool measured them.</summary>
public sealed record ModelTokens(string Model, long Input, long Output, long CacheRead, long CacheCreation)
{
    public long Total => Input + Output + CacheRead + CacheCreation;
}

/// <summary>
/// What a host tool measured for one audit. Only an allow-list of values is ever read from a source, so that
/// nothing else in it, such as an email, an account id or the text of an answer, can reach a file or the output.
/// </summary>
/// <param name="Kind">Where the numbers come from: usage-file, claude-print or claude-otlp.</param>
/// <param name="Attribution">How the tokens are tied to this run, such as one-audit-per-session.</param>
/// <param name="Estimate">The numbers are an estimate and are kept apart from measured tokens.</param>
public sealed record MeasuredUsage(string Kind, string Attribution, bool Estimate, IReadOnlyList<ModelTokens> Models, double? CostUsd)
{
    public long Input => Models.Sum(m => m.Input);

    public long Output => Models.Sum(m => m.Output);

    public long CacheRead => Models.Sum(m => m.CacheRead);

    public long CacheCreation => Models.Sum(m => m.CacheCreation);

    public long Total => Models.Sum(m => m.Total);
}

/// <summary>Reads the tokens of a run from the three sources of ADR 0012. A problem never repeats the content of the source.</summary>
public static class UsageSource
{
    private const string Unknown = "unknown";

    public static MeasuredUsage Read(string file, string? session)
    {
        string text;
        try
        {
            text = File.ReadAllText(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new UsageException("The source of the tokens cannot be read.");
        }

        var documents = new List<JsonDocument>();
        try
        {
            try
            {
                documents.Add(JsonDocument.Parse(text));
            }
            catch (JsonException)
            {
                // An export of a collector can be one JSON document for each line.
                foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    documents.Add(JsonDocument.Parse(line));
                }
            }

            return documents.Count == 1 ? ReadOne(documents[0].RootElement, session) : ReadExport(documents.Select(d => d.RootElement), session);
        }
        catch (JsonException)
        {
            throw new UsageException("The source of the tokens is not valid JSON.");
        }
        finally
        {
            documents.ForEach(d => d.Dispose());
        }
    }

    private static MeasuredUsage ReadOne(JsonElement root, string? session)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            // The output of claude with stream-json is a list; the result is its last element with usage.
            var result = root.EnumerateArray().LastOrDefault(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("usage", out _));
            return result.ValueKind == JsonValueKind.Object ? ReadPrint(result, session) : throw Unrecognised();
        }

        if (root.ValueKind != JsonValueKind.Object)
        {
            throw Unrecognised();
        }

        if (root.TryGetProperty("resourceMetrics", out _))
        {
            return ReadExport([root], session);
        }

        if (root.TryGetProperty("usage", out _) || root.TryGetProperty("modelUsage", out _))
        {
            return ReadPrint(root, session);
        }

        return root.TryGetProperty("source", out _) ? ReadUsageFile(root) : throw Unrecognised();
    }

    private static UsageException Unrecognised() =>
        new("The source of the tokens is not a usage.json, the output of 'claude -p --output-format json' or an OTLP metrics export.");

    /// <summary>The usage.json that the evals note by hand. What a model says about itself is not a source.</summary>
    private static MeasuredUsage ReadUsageFile(JsonElement root)
    {
        if (root.TryGetProperty("available", out var available) && available.ValueKind == JsonValueKind.False)
        {
            throw new UsageException("The usage file says that the tokens are not available.");
        }

        var source = Text(root, "source");
        if (string.IsNullOrWhiteSpace(source) || source.Contains("self", StringComparison.OrdinalIgnoreCase)
            || source.Contains("model-reported", StringComparison.OrdinalIgnoreCase))
        {
            throw new UsageException("The usage file needs a source that is not the model's own report.");
        }

        var estimate = root.TryGetProperty("estimate", out var flag) && flag.ValueKind == JsonValueKind.True;
        var attribution = Label(Text(root, "attribution"));
        if (!estimate && attribution is null)
        {
            throw new UsageException("Measured tokens need an attribution, such as one-audit-per-session.");
        }

        var models = new[] { new ModelTokens(Unknown, Number(root, "input"), Number(root, "output"), Number(root, "cacheRead"), Number(root, "cacheCreation")) };
        return new MeasuredUsage("usage-file", attribution ?? "estimate", estimate, models, Cost(root, "costUsd"));
    }

    /// <summary>The output of <c>claude -p --output-format json</c>: one session, so one audit.</summary>
    private static MeasuredUsage ReadPrint(JsonElement root, string? session)
    {
        if (session is not null && Text(root, "session_id") != session)
        {
            throw new UsageException("The output does not belong to the session that was asked for.");
        }

        var models = new List<ModelTokens>();
        double? cost = null;
        if (root.TryGetProperty("modelUsage", out var perModel) && perModel.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in perModel.EnumerateObject().Where(e => e.Value.ValueKind == JsonValueKind.Object))
            {
                models.Add(new ModelTokens(
                    Telemetry.Model(entry.Name) is var name and not "none" ? name : Unknown,
                    Number(entry.Value, "inputTokens"), Number(entry.Value, "outputTokens"),
                    Number(entry.Value, "cacheReadInputTokens"), Number(entry.Value, "cacheCreationInputTokens")));
                cost = (cost ?? 0) + (Cost(entry.Value, "costUSD") ?? 0);
            }
        }

        if (models.Count == 0 && root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
        {
            models.Add(new ModelTokens(
                Unknown, Number(usage, "input_tokens"), Number(usage, "output_tokens"),
                Number(usage, "cache_read_input_tokens"), Number(usage, "cache_creation_input_tokens")));
        }

        return models.Count == 0
            ? throw new UsageException("The output has no usage.")
            : new MeasuredUsage("claude-print", "one-audit-per-session", false, models, Cost(root, "total_cost_usd") ?? cost);
    }

    private sealed record Point(string Session, string Type, string Model, long Time, bool Delta, double Value);

    /// <summary>
    /// An OTLP metrics export of Claude Code. Every attribute but <c>type</c>, <c>model</c> and <c>session.id</c> is
    /// ignored when it is read: the default ones hold the email, the user, the account and the organization.
    /// </summary>
    private static MeasuredUsage ReadExport(IEnumerable<JsonElement> exports, string? session)
    {
        var tokens = new List<Point>();
        var costs = new List<Point>();
        foreach (var export in exports)
        {
            foreach (var metric in Items(export, "resourceMetrics").SelectMany(r => Items(r, "scopeMetrics")).SelectMany(s => Items(s, "metrics")))
            {
                var name = Text(metric, "name");
                var target = name == "claude_code.token.usage" ? tokens : name == "claude_code.cost.usage" ? costs : null;
                if (target is null)
                {
                    continue;
                }

                var series = metric.TryGetProperty("sum", out var sum) ? sum : metric.TryGetProperty("gauge", out var gauge) ? gauge : default;
                if (series.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var delta = series.TryGetProperty("aggregationTemporality", out var temporality) && temporality.ValueKind == JsonValueKind.Number
                    && temporality.GetInt32() == 1;
                foreach (var point in Items(series, "dataPoints"))
                {
                    var attributes = Attributes(point);
                    target.Add(new Point(
                        attributes.GetValueOrDefault("session.id") ?? "", attributes.GetValueOrDefault("type") ?? "",
                        attributes.GetValueOrDefault("model") ?? "", PointTime(point), delta, PointValue(point)));
                }
            }
        }

        var sessions = tokens.Select(p => p.Session).Distinct().ToList();
        if (session is null && sessions.Count > 1)
        {
            throw new UsageException($"The export holds {sessions.Count} sessions. Pass --session with the one of this audit.");
        }

        if (session is not null)
        {
            tokens = tokens.Where(p => p.Session == session).ToList();
            costs = costs.Where(p => p.Session == session).ToList();
        }

        var models = tokens.GroupBy(p => p.Model).Select(group =>
        {
            long Of(string type) => (long)Math.Round(Combine(group.Where(p => p.Type == type)));
            return new ModelTokens(
                Telemetry.Model(group.Key) is var name and not "none" ? name : Unknown, Of("input"), Of("output"), Of("cacheRead"), Of("cacheCreation"));
        }).Where(m => m.Total > 0).ToList();
        return models.Count == 0
            ? throw new UsageException(session is null ? "The export has no token usage." : "The export has no token usage for that session.")
            : new MeasuredUsage("claude-otlp", "session-filter", false, models, costs.Count == 0 ? null : Combine(costs));
    }

    /// <summary>Points of one series are cumulative, so the last one counts, unless they are deltas, which add up.</summary>
    private static double Combine(IEnumerable<Point> points) =>
        points.GroupBy(p => (p.Session, p.Model, p.Type)).Sum(series =>
            series.First().Delta ? series.Sum(p => p.Value) : series.OrderBy(p => p.Time).Last().Value);

    private static IEnumerable<JsonElement> Items(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object)
            : [];

    private static Dictionary<string, string> Attributes(JsonElement point)
    {
        var allowed = new HashSet<string> { "type", "model", "session.id" };
        var result = new Dictionary<string, string>();
        foreach (var attribute in Items(point, "attributes"))
        {
            var key = Text(attribute, "key");
            if (key is not null && allowed.Contains(key) && attribute.TryGetProperty("value", out var value))
            {
                result[key] = Text(value, "stringValue") ?? "";
            }
        }

        return result;
    }

    private static long PointTime(JsonElement point) =>
        point.TryGetProperty("timeUnixNano", out var time) && long.TryParse(time.ValueKind == JsonValueKind.String ? time.GetString() : time.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var nano)
            ? nano
            : 0;

    private static double PointValue(JsonElement point)
    {
        if (point.TryGetProperty("asInt", out var integer)
            && double.TryParse(integer.ValueKind == JsonValueKind.String ? integer.GetString() : integer.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var whole))
        {
            return Math.Max(0, whole);
        }

        return point.TryGetProperty("asDouble", out var real) && real.ValueKind == JsonValueKind.Number ? Math.Max(0, real.GetDouble()) : 0;
    }

    private static string? Text(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long Number(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) && number >= 0 ? number : 0;

    private static double? Cost(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var cost) && cost >= 0 ? cost : null;

    /// <summary>An attribution is a short label. Anything else is not written.</summary>
    private static string? Label(string? text) =>
        text is not null && System.Text.RegularExpressions.Regex.IsMatch(text, "^[a-z0-9][a-z0-9-]{0,39}$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1))
            ? text
            : null;
}
