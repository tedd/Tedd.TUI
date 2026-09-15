using System.Runtime.CompilerServices;

namespace Tedd.TUI.Media;

// Intent: one shared definition, used by every surface painter, of which characters a
// surface can be trusted to draw inside exactly one cell.
// Why:
// - A VirtualBuffer holds one character per cell, but surfaces do not draw cells. A terminal
//   prints a character stream and advances by each character's display width; a GUI text API
//   lays a run out by each glyph's own advance. A tab jumped to the next tab stop, a CJK
//   ideograph advanced two columns, a combining mark none, and the rest of the row slid
//   sideways -- across a code block's frame and onto the scrollbar of the container around
//   it. Diff-based renderers never repaint a cell they believe unchanged, so it stayed there.
// Constraints/Invariants:
// - IsControl/ToPrintable decide what a cell shows: no surface is ever handed a raw control
//   character, so a tab, DEL or C1 code cannot move a cursor or stretch a text run.
// - IsSingleColumn errs towards false. A false only costs a surface a cursor move or one
//   separately placed glyph; a true for a character that is drawn wider or narrower than one
//   column brings the drift back.
// Verification: src/Tedd.TUI.Tests/CellGlyphTests.cs and the per-host drift tests.
/// <summary>
/// Classifies the characters stored in <see cref="VirtualBuffer"/> cells for the surfaces
/// that draw them.
/// </summary>
public static class CellGlyph
{
    /// <summary>
    /// True for characters no surface can draw: the C0 controls (tab, newline, NUL, ...), DEL
    /// and the C1 range.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsControl(char c) => c < ' ' || (c >= '\u007f' && c <= '\u009f');

    /// <summary>The character a surface draws for a cell: a control character, NUL included, is drawn as a blank.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static char ToPrintable(char c) => IsControl(c) ? ' ' : c;

    /// <summary>
    /// True for printable ASCII, which every monospace font draws with the same advance: a GUI
    /// surface can lay such characters out as one text run and still land each glyph on its own
    /// cell. Anything else may come from a fallback font with a different advance and has to be
    /// placed cell by cell.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsAsciiPrintable(char c) => c >= ' ' && c < '\u007f';

    /// <summary>
    /// True when a terminal prints <paramref name="c"/> exactly one column wide, so its cursor
    /// can be trusted to be on the next cell afterwards. False for control characters, combining
    /// and zero-width marks, East Asian wide and fullwidth characters, surrogate halves (emoji
    /// and other supplementary-plane characters) and anything outside the blocks known to be
    /// narrow. East Asian "ambiguous" characters (box drawing, arrows, geometric shapes) count
    /// as narrow, as Windows Terminal, xterm and VTE print them by default.
    /// </summary>
    public static bool IsSingleColumn(char c)
    {
        if (c < '\u007f') return c >= ' ';                    // printable ASCII
        if (c < '\u00a0') return false;                       // DEL and the C1 controls
        if (c < '\u0300') return c != '\u00ad';               // Latin-1 .. spacing modifiers; a soft hyphen may print zero-width
        if (c < '\u0370') return false;                       // combining diacritical marks
        if (c < '\u0483') return true;                        // Greek, Coptic, Cyrillic letters
        if (c < '\u048a') return false;                       // Cyrillic combining marks
        if (c < '\u0530') return true;                        // Cyrillic and its supplement
        if (c >= '\u2010' && c <= '\u2027') return true;     // dashes, quotes, bullets, ellipsis
        if (c >= '\u2030' && c <= '\u205e') return true;     // per mille, primes, punctuation
        if (c >= '\u20a0' && c <= '\u20bf') return true;     // currency symbols
        if (c >= '\u2100' && c <= '\u22ff') return true;     // letterlike symbols, number forms, arrows, mathematical operators
        if (c >= '\u2500' && c <= '\u25ff') return true;     // box drawing, block elements, geometric shapes
        if (c >= '\u2800' && c <= '\u28ff') return true;     // braille patterns (spinners, sparklines)
        return false;
    }
}
