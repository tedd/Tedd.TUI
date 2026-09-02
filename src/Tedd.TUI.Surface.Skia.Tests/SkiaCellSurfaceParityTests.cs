using System;
using SkiaSharp;

namespace Tedd.TUI.Surface.Skia.Tests;

/// <summary>
/// Pixel-level parity for the cell surface every GUI host paints through (Avalonia, WPF,
/// WinUI, MAUI, the standalone Skia host and, via that, SDL2). Each test renders a frame
/// to pixels and to a terminal and requires the two to agree.
/// </summary>
public class SkiaCellSurfaceParityTests
{
    private static readonly SKColor Backdrop = SKColors.Black;

    private static SkiaCellSurface CreateSurface() => new(fontSize: 16f);

    [Fact]
    public void ColorPatchwork_MatchesTerminalPixelByPixel()
    {
        using var surface = CreateSurface();
        var terminal = TerminalFrame.Capture(ParityScenes.ColorPatchwork(24, 8));

        using var frame = PixelFrame.Draw(surface, terminal.Buffer, Backdrop);

        PixelParity.AssertMatchesTerminal(terminal, surface, frame, Backdrop);
    }

    [Fact]
    public void WindowWithBordersAndText_MatchesTerminalPixelByPixel()
    {
        using var surface = CreateSurface();
        var terminal = TerminalFrame.Capture(ParityScenes.TextAndBorders(), 20, 6, surface.CreateCapabilities());

        using var frame = PixelFrame.Draw(surface, terminal.Buffer, Backdrop);

        PixelParity.AssertMatchesTerminal(terminal, surface, frame, Backdrop);
    }

    [Fact]
    public void ScrollableText_MatchesTerminalPixelByPixelAtEveryScrollPosition()
    {
        using var surface = CreateSurface();
        var (window, viewer) = ParityScenes.ScrollableText(20);

        foreach (int offset in new[] { 0, 5, 14 })
        {
            viewer.ScrollToVerticalOffset(offset);
            var terminal = TerminalFrame.Capture(window, 20, 8, surface.CreateCapabilities());

            using var frame = PixelFrame.Draw(surface, terminal.Buffer, Backdrop);

            PixelParity.AssertMatchesTerminal(terminal, surface, frame, Backdrop);
        }
    }

    [Fact]
    public void EveryCellIsPaintedWithItsOwnBackground()
    {
        using var surface = CreateSurface();
        var buffer = new VirtualBuffer(4, 2);
        var colors = new[]
        {
            TuiColor.FromRgb(255, 0, 0), TuiColor.FromRgb(0, 255, 0),
            TuiColor.FromRgb(0, 0, 255), TuiColor.FromRgb(255, 255, 0),
            TuiColor.FromRgb(0, 255, 255), TuiColor.FromRgb(255, 0, 255),
            TuiColor.FromRgb(30, 30, 30), TuiColor.FromRgb(200, 200, 200),
        };
        for (int y = 0; y < 2; y++)
            for (int x = 0; x < 4; x++)
                buffer.SetPixel(x, y, ' ', TuiColor.White, colors[y * 4 + x]);

        var terminal = TerminalFrame.Capture(buffer);
        using var frame = PixelFrame.Draw(surface, buffer, Backdrop);

        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                var expected = colors[y * 4 + x];
                var bounds = frame.CellBounds(x, y);
                Assert.True(bounds.Width > 0 && bounds.Height > 0);

                for (int py = bounds.Top; py < bounds.Bottom; py++)
                {
                    for (int px = bounds.Left; px < bounds.Right; px++)
                    {
                        Assert.Equal(
                            new SKColor(expected.R, expected.G, expected.B),
                            frame[px, py]);
                    }
                }
            }
        }

        PixelParity.AssertMatchesTerminal(terminal, surface, frame, Backdrop);
    }

    [Fact]
    public void SolidBlockGlyph_PaintsItsOwnCellAndNoNeighbour()
    {
        using var surface = CreateSurface();
        var foreground = TuiColor.FromRgb(250, 40, 40);
        var background = TuiColor.FromRgb(0, 0, 90);
        var buffer = new VirtualBuffer(3, 1);
        for (int x = 0; x < 3; x++)
            buffer.SetPixel(x, 0, x == 1 ? '█' : ' ', foreground, background);

        using var frame = PixelFrame.Draw(surface, buffer, Backdrop);

        var bounds = frame.CellBounds(1, 0);
        Assert.Equal(
            new SKColor(foreground.R, foreground.G, foreground.B),
            frame[(bounds.Left + bounds.Right) / 2, (bounds.Top + bounds.Bottom) / 2]);

        // Not quite the whole cell: the block glyph's box sits inside the cell height,
        // which also covers the font's line gap.
        Assert.InRange(frame.ForegroundInk(1, 0, foreground, background), 0.85, 1.0);
        Assert.Equal(0.0, frame.ForegroundInk(0, 0, foreground, background));
        Assert.Equal(0.0, frame.ForegroundInk(2, 0, foreground, background));
    }

    [Fact]
    public void ShadeGlyphs_CarryIncreasingInkInTheOrderTheTerminalPrintsThem()
    {
        using var surface = CreateSurface();
        var foreground = TuiColor.FromRgb(255, 255, 255);
        var background = TuiColor.FromRgb(0, 0, 0);
        const string shades = " ░▒▓█";
        var buffer = new VirtualBuffer(shades.Length, 1);
        for (int x = 0; x < shades.Length; x++)
            buffer.SetPixel(x, 0, shades[x], foreground, background);

        using var frame = PixelFrame.Draw(surface, buffer, Backdrop);

        var ink = new double[shades.Length];
        for (int x = 0; x < shades.Length; x++)
            ink[x] = frame.ForegroundInk(x, 0, foreground, background);

        for (int x = 1; x < shades.Length; x++)
        {
            Assert.True(ink[x] > ink[x - 1],
                $"'{shades[x]}' should carry more ink than '{shades[x - 1]}', but measured {ink[x]:F3} against {ink[x - 1]:F3}.");
        }
    }

    [Fact]
    public void TransparentCellBackground_LeavesTheHostBackdropShowing()
    {
        using var surface = CreateSurface();
        var buffer = new VirtualBuffer(2, 1);
        buffer.SetPixel(0, 0, ' ', TuiColor.Transparent, TuiColor.Transparent);
        buffer.SetPixel(1, 0, ' ', TuiColor.White, TuiColor.FromRgb(10, 20, 30));

        using var frame = PixelFrame.Draw(surface, buffer, SKColors.DarkGreen);

        var bounds = frame.CellBounds(0, 0);
        Assert.Equal(SKColors.DarkGreen, frame[bounds.Left, bounds.Top]);
        Assert.Equal(SKColors.DarkGreen, frame[bounds.Right - 1, bounds.Bottom - 1]);
        Assert.Equal(new SKColor(10, 20, 30), frame[frame.CellBounds(1, 0).Left, 0]);
    }

    [Fact]
    public void PixelsOutsideTheCellGridKeepTheHostBackdrop()
    {
        using var surface = CreateSurface();
        var buffer = new VirtualBuffer(3, 2);
        var terminal = TerminalFrame.Capture(buffer);

        // A canvas a few pixels wider and taller than the grid leaves a band that only
        // the host backdrop paints, exactly as the terminal leaves cells it never wrote.
        var (gridWidth, gridHeight) = surface.SizeForCells(3, 2);
        int width = (int)MathF.Ceiling(gridWidth) + 6;
        int height = (int)MathF.Ceiling(gridHeight) + 4;
        using var target = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        target.Canvas.Clear(SKColors.Blue);
        surface.Draw(terminal.Buffer, target.Canvas);
        target.Canvas.Flush();
        using var image = target.Snapshot();
        using var frame = PixelFrame.FromImage(image, surface.CellWidth, surface.CellHeight);

        Assert.Equal(SKColors.Blue, frame[width - 1, height - 1]);
        Assert.Equal(SKColors.Blue, frame[width - 1, 0]);
        Assert.Equal(SKColors.Blue, frame[0, height - 1]);
    }

    [Fact]
    public void DrawOffset_ShiftsTheWholeGridWithoutDisturbingCellParity()
    {
        using var surface = CreateSurface();
        var terminal = TerminalFrame.Capture(ParityScenes.ColorPatchwork(6, 3));

        using var unshifted = PixelFrame.Draw(surface, terminal.Buffer, Backdrop);

        var (gridWidth, gridHeight) = surface.SizeForCells(6, 3);
        int offsetX = 7, offsetY = 5;
        using var target = SKSurface.Create(new SKImageInfo(
            (int)MathF.Ceiling(gridWidth) + offsetX,
            (int)MathF.Ceiling(gridHeight) + offsetY,
            SKColorType.Bgra8888, SKAlphaType.Premul));
        target.Canvas.Clear(Backdrop);
        surface.Draw(terminal.Buffer, target.Canvas, offsetX, offsetY);
        target.Canvas.Flush();
        using var image = target.Snapshot();
        using var shifted = PixelFrame.FromImage(image, surface.CellWidth, surface.CellHeight);

        for (int y = 0; y < unshifted.Height; y++)
            for (int x = 0; x < unshifted.Width; x++)
                Assert.Equal(unshifted[x, y], shifted[x + offsetX, y + offsetY]);
    }
}
