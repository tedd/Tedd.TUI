// Shared terminal test infrastructure. Tedd.TUI.Platform.WindowsTerminal.Tests and
// Tedd.TUI.Platform.LinuxTerminal.Tests link this file (see their .csproj).
namespace Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

/// <summary>
/// How far a terminal advances its cursor for a printed character. This is the screen models'
/// oracle, written independently of the renderers' own classification: combining and
/// zero-width marks advance nothing, East Asian wide and fullwidth characters advance two
/// columns, everything else one. Each half of a surrogate pair counts as one column, which
/// adds up to the two columns a terminal gives most emoji.
/// </summary>
internal static class TerminalColumns
{
    /// <summary>Marks the right half of a wide character on a modelled screen.</summary>
    public const char WideTail = '\uFFFF';

    public static int Of(char c)
    {
        if (c >= '\u0300' && c <= '\u036f') return 0;   // combining diacritical marks
        if (c >= '\u200b' && c <= '\u200f') return 0;   // zero-width space, joiners, direction marks
        if (c >= '\ufe00' && c <= '\ufe0f') return 0;   // variation selectors
        return IsEastAsianWide(c) ? 2 : 1;
    }

    private static bool IsEastAsianWide(char c) =>
        (c >= '\u1100' && c <= '\u115f') || (c >= '\u2e80' && c <= '\u303e') ||
        (c >= '\u3041' && c <= '\u33ff') || (c >= '\u3400' && c <= '\u4dbf') ||
        (c >= '\u4e00' && c <= '\u9fff') || (c >= '\ua000' && c <= '\ua4cf') ||
        (c >= '\uac00' && c <= '\ud7a3') || (c >= '\uf900' && c <= '\ufaff') ||
        (c >= '\ufe30' && c <= '\ufe4f') || (c >= '\uff00' && c <= '\uff60') ||
        (c >= '\uffe0' && c <= '\uffe6');
}
