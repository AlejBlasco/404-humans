using System.Diagnostics;
using System.Globalization;

namespace RepoAuditor.Cli.Reporting;

/// <summary>
/// Says what a running audit is doing, one line per step, and keeps the elapsed time of the current line
/// moving. It is meant for a person at a terminal, so it writes nothing when there is no writer.
/// </summary>
public sealed class ProgressReporter : IDisposable
{
    private readonly object _gate = new();
    private readonly TextWriter? _writer;
    private readonly Func<TimeSpan> _elapsed;
    private readonly Timer? _timer;
    private string _step = "";
    private string? _line;
    private int _current;
    private int _total;
    private int _length;

    public ProgressReporter(TextWriter? writer, Func<TimeSpan>? elapsed = null, TimeSpan? refresh = null)
    {
        _writer = writer;
        var clock = Stopwatch.StartNew();
        _elapsed = elapsed ?? (() => clock.Elapsed);
        if (writer is not null)
        {
            var period = refresh ?? TimeSpan.FromSeconds(1);
            _timer = new Timer(_ => Refresh(), null, period, period);
        }
    }

    public static ProgressReporter Silent() => new(null);

    /// <summary>
    /// Progress is for a person who is watching. Redirected output, a pipeline or an agent get nothing,
    /// because every line they read has a cost.
    /// </summary>
    public static bool IsInteractive(bool outputRedirected, bool errorRedirected, Func<string, string?> variable) =>
        !outputRedirected
        && !errorRedirected
        && !AutomationVariables.Any(name => !string.IsNullOrEmpty(variable(name)));

    /// <summary>Set by pipelines and by agents, some of which run commands in a pseudo terminal.</summary>
    public static IReadOnlyList<string> AutomationVariables { get; } =
        ["CI", "AI_AGENT", "CLAUDECODE", "CODEX_SANDBOX", "CURSOR_AGENT", "GEMINI_CLI"];

    public void Plan(int steps)
    {
        lock (_gate)
        {
            _total = steps;
            _current = 0;
        }
    }

    public void Step(string name)
    {
        lock (_gate)
        {
            _current++;
            _step = name;
            Start(name);
        }
    }

    /// <summary>A part of the current step, such as one test run.</summary>
    public void Detail(string detail)
    {
        lock (_gate)
        {
            Start($"{_step}: {detail}");
        }
    }

    /// <summary>Ends the current line, so that other text can be written below it.</summary>
    public void End()
    {
        lock (_gate)
        {
            if (_line is null)
            {
                return;
            }

            Draw();
            _writer!.WriteLine();
            _line = null;
            _length = 0;
        }
    }

    public void Refresh()
    {
        lock (_gate)
        {
            if (_line is not null)
            {
                Draw();
            }
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        End();
    }

    private void Start(string text)
    {
        if (_writer is null)
        {
            return;
        }

        End();
        _line = string.Create(CultureInfo.InvariantCulture, $"[{_current}/{_total}] {text}");
        Draw();
    }

    // The line is rewritten in place with a carriage return, which every terminal understands.
    private void Draw()
    {
        var time = _elapsed();
        var text = string.Create(CultureInfo.InvariantCulture, $"{_line}  {(int)time.TotalMinutes:00}:{time.Seconds:00}");
        _writer!.Write('\r' + text.PadRight(_length));
        _writer.Flush();
        _length = text.Length;
    }
}
