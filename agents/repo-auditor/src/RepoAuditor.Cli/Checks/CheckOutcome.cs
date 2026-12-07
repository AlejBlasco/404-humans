namespace RepoAuditor.Cli.Checks;

public enum CheckResult
{
    Pass,
    Fail,
    NotApplicable,
    NotVerified,
}

public sealed record Evidence(string Location, string Detail);

public sealed record CheckOutcome
{
    private CheckOutcome(CheckResult result, string? reason, IReadOnlyList<Evidence> evidence)
    {
        Result = result;
        Reason = reason;
        Evidence = evidence;
    }

    public CheckResult Result { get; }

    public string? Reason { get; }

    public IReadOnlyList<Evidence> Evidence { get; }

    /// <summary>The script could not run, so a model cannot decide the check in its place.</summary>
    public bool ScriptDidNotRun { get; private init; }

    public static CheckOutcome Pass(params IReadOnlyList<Evidence> evidence) => new(CheckResult.Pass, null, Required(evidence));

    public static CheckOutcome Fail(params IReadOnlyList<Evidence> evidence) => new(CheckResult.Fail, null, Required(evidence));

    public static CheckOutcome NotVerified(string reason, params IReadOnlyList<Evidence> evidence) => new(CheckResult.NotVerified, reason, evidence);

    public static CheckOutcome Blocked(string reason) => new(CheckResult.NotVerified, reason, []) { ScriptDidNotRun = true };

    public static CheckOutcome NotApplicable() => new(CheckResult.NotApplicable, "Not applicable to this repository type.", []);

    // A result without evidence cannot be trusted, so it cannot be built.
    private static IReadOnlyList<Evidence> Required(IReadOnlyList<Evidence> evidence) =>
        evidence.Count > 0 ? evidence : throw new ArgumentException("A pass or a fail needs evidence.", nameof(evidence));
}
