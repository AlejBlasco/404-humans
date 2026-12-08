using System.Globalization;
using System.Text;
using System.Text.Json;
using RepoAuditor.Evals;

return EvalProgram.Run(args, Console.Out, Console.Error);

internal static class EvalProgram
{
    private const string Usage = """
        Usage:
          RepoAuditor.Evals run [--cases <folder>] [--runs <folder>] [--output <folder>] [--baseline <metrics.json>] [--strict]
          RepoAuditor.Evals materialize --output <folder> [--cases <folder>]

        run          Audits each case without a model and compares with its expected results (exit code 1 on a difference),
                     then scores the recorded model runs in <runs>/<label>/<case>/<n>/answers.json.
        materialize  Writes each case as a git repository with a fixed commit, for an agent to audit.
        --strict     A secret scan that cannot run is a difference, not a skip. The hosted pipeline uses it.
        """;

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        var options = new Dictionary<string, string>();
        var strict = false;
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == "--strict")
            {
                strict = true;
            }
            else if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length)
            {
                options[args[i]] = args[++i];
            }
            else
            {
                error.WriteLine($"Unknown argument: {args[i]}\n{Usage}");
                return 2;
            }
        }

        var cases = options.GetValueOrDefault("--cases", Path.Combine("evals", "cases"));
        if (args.Length == 0 || args[0] is not ("run" or "materialize") || !Directory.Exists(cases))
        {
            error.WriteLine(Directory.Exists(cases) ? Usage : $"The cases folder does not exist: {cases}");
            return 2;
        }

        var loaded = EvalCase.LoadAll(cases);
        if (args[0] == "materialize")
        {
            if (!options.TryGetValue("--output", out var destination))
            {
                error.WriteLine(Usage);
                return 2;
            }

            foreach (var item in loaded)
            {
                output.WriteLine($"{item.Id}: {item.Materialize(Path.Combine(destination, item.Id))[..12]} {Path.Combine(destination, item.Id)}");
            }

            return 0;
        }

        var work = Directory.CreateTempSubdirectory("repo-auditor-evals-").FullName;
        try
        {
            var report = new EvalRunner(work).Run(loaded, options.GetValueOrDefault("--runs", Path.Combine("evals", "runs")), strict);
            var baseline = options.TryGetValue("--baseline", out var file) ? ReadBaseline(file) : [];
            var text = Report.Markdown(report, baseline);
            var folder = options.GetValueOrDefault("--output", "eval-output");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "metrics.json"), EvalRunner.ToJson(report));
            File.WriteAllText(Path.Combine(folder, "metrics.md"), text);
            output.Write(text);
            return report.Script.Mismatches.Count == 0 && report.Script.Problems.Count == 0 ? 0 : 1;
        }
        finally
        {
            Cleanup(work);
        }
    }

    private static Dictionary<string, double?> ReadBaseline(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        return document.RootElement.GetProperty("models").EnumerateArray().ToDictionary(
            m => m.GetProperty("label").GetString()!,
            m => m.TryGetProperty("outputTokensPerRun", out var value) && value.ValueKind == JsonValueKind.Number ? (double?)value.GetDouble() : null);
    }

    private static void Cleanup(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(folder, recursive: true);
    }
}
