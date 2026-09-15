namespace Tedd.TUI.Platform.Console.Tests;

/// <summary>
/// Clears every variable <see cref="TerminalProbe"/> reads, applies the given overrides,
/// and puts the original values back (and re-probes) when disposed. Use it with
/// <c>using</c> so restoration runs even when an assertion fails.
/// </summary>
internal sealed class TerminalEnvironmentScope : IDisposable
{
    public static readonly string[] Variables =
    {
        "TERM", "COLORTERM", "WT_SESSION", "WT_PROFILE_ID", "LC_TERMINAL", "TERM_PROGRAM", "KITTY_WINDOW_ID",
    };

    private readonly Dictionary<string, string?> _saved = new();

    public TerminalEnvironmentScope(params (string Name, string? Value)[] overrides)
    {
        foreach (var name in Variables)
        {
            _saved[name] = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, null);
        }

        foreach (var (name, value) in overrides)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
    }

    public void Dispose()
    {
        foreach (var (name, value) in _saved)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        // Leave the process-wide cache describing the real terminal again.
        TerminalProbe.Refresh();
    }
}
