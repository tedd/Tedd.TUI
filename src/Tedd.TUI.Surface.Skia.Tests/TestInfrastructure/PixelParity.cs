using System;
using System.Collections.Generic;
using SkiaSharp;

namespace Tedd.TUI.Surface.Skia.Tests.TestInfrastructure;

/// <summary>
/// Checks that a rasterized frame shows exactly what the terminal shows, pixel by pixel.
/// </summary>
/// <remarks>
/// <para>The two front ends can't be compared byte for byte — one emits glyph names, the
/// other emits antialiased ink — so parity is established in three parts. The frame is
/// painted a second time with every glyph blanked, which yields the background layer on
/// its own; that layer must match the terminal's per-cell background exactly. Whatever
/// differs between the real frame and the background layer is glyph ink, and it must
/// appear in precisely the cells where the terminal prints a glyph. Finally every ink
/// pixel must be a blend of the two colors the terminal uses for its cell, so no backend
/// can invent a color the terminal would never show.</para>
/// </remarks>
internal static class PixelParity
{
    /// <summary>
    /// Skia composites in premultiplied 8-bit, so a blended channel can land a step either
    /// side of the arithmetic result.
    /// </summary>
    public const int ChannelTolerance = 2;

    /// <summary>
    /// Asserts a rendered frame agrees with the terminal. <paramref name="clear"/> is the
    /// color the host paints behind the grid.
    /// </summary>
    public static void AssertMatchesTerminal(TerminalFrame terminal, SkiaCellSurface surface, PixelFrame actual, SKColor clear)
    {
        ArgumentNullException.ThrowIfNull(terminal);
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(actual);

        using var backgrounds = PixelFrame.Draw(surface, terminal.BackgroundOnly(), clear);
        Assert.Equal(backgrounds.Width, actual.Width);
        Assert.Equal(backgrounds.Height, actual.Height);

        AssertCellBackgrounds(terminal, backgrounds, clear);
        AssertGlyphInk(terminal, backgrounds, actual);
    }

    /// <summary>
    /// Asserts every pixel of the background layer carries the background color of the
    /// terminal cell it belongs to, and that pixels outside the grid keep the host's own
    /// backdrop.
    /// </summary>
    public static void AssertCellBackgrounds(TerminalFrame terminal, PixelFrame backgrounds, SKColor clear)
    {
        var columnOfPixel = MapPixelsToCells(terminal.Width, backgrounds.Width, cell => backgrounds.CellBounds(cell, 0).Left, cell => backgrounds.CellBounds(cell, 0).Right);
        var rowOfPixel = MapPixelsToCells(terminal.Height, backgrounds.Height, cell => backgrounds.CellBounds(0, cell).Top, cell => backgrounds.CellBounds(0, cell).Bottom);

        for (int y = 0; y < backgrounds.Height; y++)
        {
            for (int x = 0; x < backgrounds.Width; x++)
            {
                int column = columnOfPixel[x];
                int row = rowOfPixel[y];
                bool insideGrid = column >= 0 && row >= 0;

                var expected = insideGrid
                    ? Composite(terminal[column, row].Background, clear)
                    : clear;

                var actual = backgrounds[x, y];
                if (WithinTolerance(actual, expected))
                    continue;

                var where = insideGrid ? $"cell ({column}, {row})" : "the area outside the cell grid";
                Assert.Fail(
                    $"Background parity failed for {where}: the terminal paints " +
                    $"#{expected.Red:X2}{expected.Green:X2}{expected.Blue:X2} but the surface painted {backgrounds.Describe(x, y)}.");
            }
        }
    }

    /// <summary>
    /// Asserts glyph ink lands only in cells the terminal prints a glyph in, that every
    /// such cell actually receives ink, and that the ink is a blend of that cell's colors.
    /// </summary>
    public static void AssertGlyphInk(TerminalFrame terminal, PixelFrame backgrounds, PixelFrame actual)
    {
        for (int row = 0; row < terminal.Height; row++)
        {
            for (int column = 0; column < terminal.Width; column++)
            {
                var bounds = actual.CellBounds(column, row);
                var cell = terminal[column, row];

                if (!AnyGlyphNear(terminal, column, row))
                {
                    AssertCellIsBareBackground(terminal, backgrounds, actual, column, row, bounds);
                    continue;
                }

                int inkPixels = 0;
                for (int y = bounds.Top; y < bounds.Bottom; y++)
                {
                    for (int x = bounds.Left; x < bounds.Right; x++)
                    {
                        if (actual[x, y] == backgrounds[x, y])
                            continue;

                        inkPixels++;
                        AssertInkIsBlendOfCellColors(terminal, actual, column, row, x, y);
                    }
                }

                // A glyph drawn in the background color is invisible in both front ends,
                // so only a contrasting one is required to leave a mark.
                if (terminal.HasGlyph(column, row) && cell.Foreground.Packed != cell.Background.Packed && !cell.Foreground.IsTransparent)
                {
                    Assert.True(inkPixels > 0,
                        $"The terminal prints '{cell.Character}' in cell ({column}, {row}) but the surface left it blank.");
                }
            }
        }
    }

    /// <summary>
    /// No glyph in the frame can reach this cell, so every one of its pixels has to be
    /// the background the terminal shows there.
    /// </summary>
    private static void AssertCellIsBareBackground(
        TerminalFrame terminal, PixelFrame backgrounds, PixelFrame actual, int column, int row, SKRectI bounds)
    {
        for (int y = bounds.Top; y < bounds.Bottom; y++)
        {
            for (int x = bounds.Left; x < bounds.Right; x++)
            {
                if (actual[x, y] == backgrounds[x, y])
                    continue;

                Assert.Fail(
                    $"The terminal leaves cell ({column}, {row}) as bare #{terminal[column, row].Background.Packed:X8} background " +
                    $"with no glyph near it, but the surface painted {actual.Describe(x, y)}.");
            }
        }
    }

    /// <summary>Composites a cell color over the host's backdrop the way Skia does.</summary>
    public static SKColor Composite(TuiColor color, SKColor under)
    {
        if (color.A == 255)
            return new SKColor(color.R, color.G, color.B);

        float alpha = color.A / 255f;
        return new SKColor(
            (byte)MathF.Round(color.R * alpha + under.Red * (1 - alpha)),
            (byte)MathF.Round(color.G * alpha + under.Green * (1 - alpha)),
            (byte)MathF.Round(color.B * alpha + under.Blue * (1 - alpha)));
    }

    private static void AssertInkIsBlendOfCellColors(TerminalFrame terminal, PixelFrame actual, int column, int row, int x, int y)
    {
        // Glyphs are positioned per cell but antialiasing (and the odd overhanging
        // glyph) can spill a pixel into a neighbour, so the ink is allowed to mix this
        // cell's background with the foreground of any glyph painted next to it.
        var background = terminal[column, row].Background;
        int lowRed = background.R, highRed = background.R;
        int lowGreen = background.G, highGreen = background.G;
        int lowBlue = background.B, highBlue = background.B;

        foreach (var (nx, ny) in Neighbourhood(terminal, column, row))
        {
            if (!terminal.HasGlyph(nx, ny))
                continue;
            var foreground = terminal[nx, ny].Foreground;
            lowRed = Math.Min(lowRed, foreground.R);
            highRed = Math.Max(highRed, foreground.R);
            lowGreen = Math.Min(lowGreen, foreground.G);
            highGreen = Math.Max(highGreen, foreground.G);
            lowBlue = Math.Min(lowBlue, foreground.B);
            highBlue = Math.Max(highBlue, foreground.B);
        }

        var pixel = actual[x, y];
        bool inRange =
            InRange(pixel.Red, lowRed, highRed) &&
            InRange(pixel.Green, lowGreen, highGreen) &&
            InRange(pixel.Blue, lowBlue, highBlue);

        Assert.True(inRange,
            $"Cell ({column}, {row}) is painted with colors the terminal never uses there: {actual.Describe(x, y)} " +
            $"is outside the range spanned by the cell background and the glyph colors around it " +
            $"(red {lowRed}..{highRed}, green {lowGreen}..{highGreen}, blue {lowBlue}..{highBlue}).");
    }

    private static bool AnyGlyphNear(TerminalFrame terminal, int column, int row)
    {
        foreach (var (x, y) in Neighbourhood(terminal, column, row))
        {
            if (terminal.HasGlyph(x, y))
                return true;
        }
        return false;
    }

    private static IEnumerable<(int X, int Y)> Neighbourhood(TerminalFrame terminal, int column, int row)
    {
        for (int y = Math.Max(0, row - 1); y <= Math.Min(terminal.Height - 1, row + 1); y++)
        {
            for (int x = Math.Max(0, column - 1); x <= Math.Min(terminal.Width - 1, column + 1); x++)
                yield return (x, y);
        }
    }

    private static int[] MapPixelsToCells(int cells, int pixels, Func<int, int> startOf, Func<int, int> endOf)
    {
        var map = new int[pixels];
        Array.Fill(map, -1);

        for (int cell = 0; cell < cells; cell++)
        {
            for (int pixel = startOf(cell); pixel < endOf(cell); pixel++)
            {
                if ((uint)pixel < (uint)pixels)
                    map[pixel] = cell;
            }
        }

        return map;
    }

    private static bool WithinTolerance(SKColor actual, SKColor expected) =>
        Math.Abs(actual.Red - expected.Red) <= ChannelTolerance &&
        Math.Abs(actual.Green - expected.Green) <= ChannelTolerance &&
        Math.Abs(actual.Blue - expected.Blue) <= ChannelTolerance;

    private static bool InRange(int value, int low, int high) =>
        value >= low - ChannelTolerance && value <= high + ChannelTolerance;
}
