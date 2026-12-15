namespace RepoAuditor.Cli.Checklist;

public sealed class ChecklistDefinition
{
    public int Version { get; set; }

    public List<Criterion> Criteria { get; set; } = [];

    public string SecretScanCheck { get; set; } = "";

    public int SecretScanFailureCap { get; set; }

    public List<RepositoryType> RepositoryTypes { get; set; } = [];

    public ExecutionSettings Execution { get; set; } = new();

    public IssueSettings Issues { get; set; } = new();

    public List<CheckDefinition> Checks { get; set; } = [];

    public List<ModelPart> ModelParts { get; set; } = [];

    public ModelBundleSettings ModelBundle { get; set; } = new();

    public ModelPart ModelPart(string id) =>
        ModelParts.SingleOrDefault(p => p.Id == id)
            ?? throw new ChecklistException($"{id}: the check has no model part in the checklist.");
}

/// <summary>What the model judges in a check, and why a script cannot decide it.</summary>
public sealed class ModelPart
{
    public string Id { get; set; } = "";

    public string Definition { get; set; } = "";

    public string Reason { get; set; } = "";

    public List<ModelSource> Sources { get; set; } = [];
}

public sealed class ExecutionSettings
{
    public List<string> SolutionFiles { get; set; } = [];

    public List<string> ProjectFiles { get; set; } = [];

    public List<string> TestProjectFiles { get; set; } = [];

    public List<string> TestProjectSignals { get; set; } = [];

    public List<string> EnvironmentSignals { get; set; } = [];

    public List<string> ServiceSignals { get; set; } = [];

    public IsolationSettings Isolation { get; set; } = new();
}

/// <summary>How the audited code runs in containers ([ADR 0011](../../../../docs/adr/0011-isolated-execution.md)).</summary>
public sealed class IsolationSettings
{
    /// <summary>The SDK image, pinned by digest. It also runs the proxy, so that no second image is needed.</summary>
    public string Image { get; set; } = "";

    /// <summary>The only hosts that the restore may reach, and only on port 443.</summary>
    public List<string> PackageHosts { get; set; } = [];

    public string Memory { get; set; } = "2g";

    public string Cpus { get; set; } = "2";

    public int Processes { get; set; } = 512;
}

public sealed class IssueSettings
{
    public int Maximum { get; set; }

    public int FrequencyWindowDays { get; set; }
}

public sealed class Criterion
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public int Weight { get; set; }
}

public sealed class RepositoryType
{
    public string Id { get; set; } = "";

    public List<string> NotApplicable { get; set; } = [];
}

public sealed class CheckDefinition
{
    public const string Script = "S";
    public const string Mixed = "S/M";
    public const string Model = "M";

    public string Id { get; set; } = "";

    public string Kind { get; set; } = "";

    public string Priority { get; set; } = "";

    /// <summary>The check cannot pass without building or running the audited code.</summary>
    public bool NeedsExecution { get; set; }

    public string PassesWhen { get; set; } = "";

    public Dictionary<string, List<string>> Lists { get; set; } = [];

    public Dictionary<string, int> Thresholds { get; set; } = [];

    public IssueTemplate? Issue { get; set; }

    public string CriterionId => Id[..Id.LastIndexOf('-')];

    public IReadOnlyList<string> List(string name) =>
        Lists.TryGetValue(name, out var values)
            ? values
            : throw new ChecklistException($"{Id}: the list '{name}' is missing in the checklist.");
}

public sealed class IssueTemplate
{
    public string Form { get; set; } = "";

    public string Title { get; set; } = "";

    public Dictionary<string, string> Fields { get; set; } = [];
}

public sealed class ChecklistException(string message) : Exception(message);

/// <summary>Files that hold the evidence for a check. With <c>around</c>, only the lines that match it and their context.</summary>
public sealed class ModelSource
{
    public List<string> Files { get; set; } = [];

    public string? Around { get; set; }

    /// <summary>Lines of each file of this source, in place of the limit of the bundle.</summary>
    public int? MaximumLines { get; set; }

    /// <summary>Lines around each match of this source, in place of the context of the bundle.</summary>
    public int? ContextLines { get; set; }

    /// <summary>Only the C# files whose types no other code or configuration file names.</summary>
    public bool Unreferenced { get; set; }

    /// <summary>Gives lines only when the sources before it gave none. It goes last.</summary>
    public bool Fallback { get; set; }
}

public sealed class ModelBundleSettings
{
    public int MaximumTreeFiles { get; set; }

    public int MaximumFilesPerCheck { get; set; }

    public int MaximumLinesPerFile { get; set; }

    public int MaximumLinesPerCheck { get; set; }

    public int ContextLines { get; set; }

    public List<string> WithheldFiles { get; set; } = [];
}
