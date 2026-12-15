namespace RepoAuditor.Cli.Configuration;

public sealed class UsageException(string message) : Exception(message);

public sealed record AuditOptions(
    string Repository,
    string Type,
    string? Branch,
    string? ConfigurationFile,
    string? Output,
    bool AllowCodeExecution,
    bool Quiet = false,
    bool NoModel = false,
    string? AnswersFile = null,
    bool UnsafeHostExecution = false)
{
    public const string NoModelMode = "no-llm";
    public const string BundleMode = "bundle";
    public const string ModelMode = "model";

    /// <summary>no-llm without a model; model with answers; bundle to write the evidence for a model.</summary>
    public string Mode => NoModel ? NoModelMode : AnswersFile is null ? BundleMode : ModelMode;

    public const string Usage = """
        repo-auditor audit <repository> --type <type> [--no-llm | --answers <file>] [options]

          <repository>              Local path or URL that git can clone.
          --type <type>             Repository type, confirmed by you: app, desktop, library-cli or kit-docs.
          --no-llm                  Run without a model: script checks only, partial score.
          --answers <file>          Answers of a model to the evidence bundle, as answers.json. Without --no-llm
                                    and without --answers, the audit writes the evidence bundle for a model.
          --branch <name>           Branch to audit. Default: the default branch.
          --config <file>           Auditor configuration, outside the audited repository.
          --output <folder>         Output folder, outside the audited repository.
          --allow-code-execution    Off by default. Lets the audit build and test the audited code in
                                    containers: no access to your files, variables or network, except the
                                    package hosts for the restore. Needs a running container engine.
          --unsafe-host-execution   With --allow-code-execution, runs the audited code on this machine instead,
                                    without isolation. Use it only on your own repositories.
          --quiet                   No progress. It is only shown on an interactive terminal.

        repo-auditor usage <output folder> --source <file> [--session <id>]
                                    Adds the tokens that the host tool measured to an audit that already ran.
                                    See 'repo-auditor usage --help'.
        repo-auditor compare <earlier output folder> <later output folder>
                                    Compares the tokens, duration and score of two audits.

        Exit codes: 0 audit completed, 2 usage or configuration error,
        3 audit incomplete because the secret scan could not be verified.
        """;

    public static AuditOptions Parse(IReadOnlyList<string> arguments, IEnumerable<string> types)
    {
        if (arguments.Count == 0 || arguments[0] != "audit")
        {
            throw new UsageException("The commands are 'audit', 'usage' and 'compare'.");
        }

        string? repository = null, type = null, branch = null, configuration = null, output = null, answers = null;
        bool noModel = false, allowCodeExecution = false, unsafeHost = false, quiet = false;

        for (var i = 1; i < arguments.Count; i++)
        {
            var argument = arguments[i];
            string Value() => i + 1 < arguments.Count && !arguments[i + 1].StartsWith('-')
                ? arguments[++i]
                : throw new UsageException($"{argument} needs a value.");

            switch (argument)
            {
                case "--type": type = Value(); break;
                case "--branch": branch = Value(); break;
                case "--config": configuration = Value(); break;
                case "--output": output = Value(); break;
                case "--answers": answers = Value(); break;
                case "--no-llm": noModel = true; break;
                case "--allow-code-execution": allowCodeExecution = true; break;
                case "--unsafe-host-execution": unsafeHost = true; break;
                case "--quiet": quiet = true; break;
                default:
                    if (argument.StartsWith('-'))
                    {
                        throw new UsageException($"Unknown option: {argument}");
                    }

                    repository = repository is null ? argument : throw new UsageException("Only one repository can be audited.");
                    break;
            }
        }

        if (string.IsNullOrWhiteSpace(repository))
        {
            throw new UsageException("The repository is missing.");
        }

        var allowedTypes = types.ToList();
        if (type is null || !allowedTypes.Contains(type))
        {
            throw new UsageException($"--type is required and must be one of: {string.Join(", ", allowedTypes)}.");
        }

        if (noModel && answers is not null)
        {
            throw new UsageException("--no-llm and --answers cannot be used together.");
        }

        if (unsafeHost && !allowCodeExecution)
        {
            throw new UsageException("--unsafe-host-execution only changes where --allow-code-execution runs the code, so it needs --allow-code-execution.");
        }

        return new AuditOptions(repository, type, branch, configuration, output, allowCodeExecution, quiet, noModel, answers, unsafeHost);
    }
}
