// Shared terminal test infrastructure. Tedd.TUI.Platform.WindowsTerminal.Tests and
// Tedd.TUI.Platform.LinuxTerminal.Tests link this file (see their .csproj).
namespace Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

/// <summary>Builders for the exact VT sequences <see cref="AnsiTrueColorRenderer"/> is expected to emit.</summary>
internal static class Ansi
{
    public const string Esc = "\e";

    /// <summary>CUP: absolute cursor move. <paramref name="row"/> and <paramref name="column"/> are 1-based.</summary>
    public static string CursorTo(int row, int column) => $"{Esc}[{row};{column}H";

    /// <summary>SGR 38;2;r;g;b: 24-bit foreground.</summary>
    public static string Fg(TuiColor color) => $"{Esc}[38;2;{color.R};{color.G};{color.B}m";

    /// <summary>SGR 48;2;r;g;b: 24-bit background.</summary>
    public static string Bg(TuiColor color) => $"{Esc}[48;2;{color.R};{color.G};{color.B}m";

    /// <summary>
    /// A run starting at the 0-based cell (<paramref name="x"/>, <paramref name="y"/>) that
    /// restates both colours: what the renderer emits for the first run of a fresh stream.
    /// </summary>
    public static string Run(int x, int y, TuiColor fg, TuiColor bg, string text) =>
        CursorTo(y + 1, x + 1) + Fg(fg) + Bg(bg) + text;
}
