using System;
using SkiaSharp;
using Xunit.Sdk;

namespace Tedd.TUI.Surface.Skia.Tests;

/// <summary>
/// A parity check that never fails proves nothing, so these tests feed the comparison
/// frames that deliberately disagree with the terminal and require each to be rejected.
/// </summary>
public class PixelParityTests
{
    private static readonly SKColor Backdrop = SKColors.Black;

    private static VirtualBuffer Grid(params (char Glyph, TuiColor Foreground, TuiColor Background)[] cells)
    {
        var buffer = new VirtualBuffer(cells.Length, 1);
        for (int x = 0; x < cells.Length; x++)
            buffer.SetPixel(x, 0, cells[x].Glyph, cells[x].Foreground, cells[x].Background);
        return buffer;
    }

    private static void AssertRejected(VirtualBuffer expected, VirtualBuffer painted)
    {
        using var surface = new SkiaCellSurface(fontSize: 16f);
        var terminal = TerminalFrame.Capture(expected);
        using var frame = PixelFrame.Draw(surface, painted, Backdrop);

        Assert.ThrowsAny<XunitException>(() => PixelParity.AssertMatchesTerminal(terminal, surface, frame, Backdrop));
    }

    private static void AssertAccepted(VirtualBuffer buffer)
    {
        using var surface = new SkiaCellSurface(fontSize: 16f);
        var terminal = TerminalFrame.Capture(buffer);
        using var frame = PixelFrame.Draw(surface, buffer, Backdrop);

        PixelParity.AssertMatchesTerminal(terminal, surface, frame, Backdrop);
    }

    private static readonly TuiColor White = TuiColor.FromRgb(255, 255, 255);
    private static readonly TuiColor Red = TuiColor.FromRgb(220, 20, 20);
    private static readonly TuiColor Green = TuiColor.FromRgb(20, 220, 20);

    [Fact]
    public void AFrameThatAgreesWithTheTerminalIsAccepted()
    {
        AssertAccepted(Grid(('A', White, Red), (' ', White, Red), ('B', White, Green)));
    }

    [Fact]
    public void AWrongCellBackgroundIsRejected()
    {
        AssertRejected(
            Grid((' ', White, Red), (' ', White, Red), (' ', White, Red)),
            Grid((' ', White, Red), (' ', White, Green), (' ', White, Red)));
    }

    [Fact]
    public void AMissingGlyphIsRejected()
    {
        AssertRejected(
            Grid((' ', White, Red), ('X', White, Red), (' ', White, Red)),
            Grid((' ', White, Red), (' ', White, Red), (' ', White, Red)));
    }

    [Fact]
    public void AGlyphPaintedIntoABlankCellIsRejected()
    {
        AssertRejected(
            Grid((' ', White, Red), (' ', White, Red), (' ', White, Red), (' ', White, Red), (' ', White, Red)),
            Grid((' ', White, Red), (' ', White, Red), (' ', White, Red), (' ', White, Red), ('X', White, Red)));
    }

    [Fact]
    public void AGlyphInTheWrongForegroundColorIsRejected()
    {
        AssertRejected(
            Grid((' ', White, Red), ('X', White, Red), (' ', White, Red)),
            Grid((' ', White, Red), ('X', Green, Red), (' ', White, Red)));
    }

    [Fact]
    public void AGridShiftedByOneCellIsRejected()
    {
        AssertRejected(
            Grid(('X', White, Red), (' ', White, Red), (' ', White, Red), (' ', White, Red), (' ', White, Red)),
            Grid((' ', White, Red), (' ', White, Red), (' ', White, Red), (' ', White, Red), ('X', White, Red)));
    }
}
