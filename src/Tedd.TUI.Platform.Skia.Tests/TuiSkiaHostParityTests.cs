using System;
using SkiaSharp;
using Tedd.TUI;
using Tedd.TUI.Platform.Skia;

namespace Tedd.TUI.Platform.Skia.Tests;

/// <summary>
/// Whole-host parity: what <see cref="TuiSkiaHost"/> rasterizes has to be the frame a
/// terminal would print for the same window, cell for cell and pixel for pixel.
/// </summary>
public class TuiSkiaHostParityTests
{
    /// <summary>
    /// Renders one frame through the host and captures the terminal's view of the same
    /// window. The host has already run a frame by then, so initial focus is settled and
    /// both front ends describe the same window state.
    /// </summary>
    private static void AssertFrameMatchesTerminal(TuiSkiaHost host, int columns, int rows)
    {
        using var image = host.RenderToImage(columns, rows);
        using var surface = new SkiaCellSurface(host.FontFamily, host.FontSize);
        var terminal = TerminalFrame.Capture(host.Window, columns, rows, surface.CreateCapabilities());
        using var pixels = PixelFrame.FromImage(image, surface.CellWidth, surface.CellHeight);

        PixelParity.AssertMatchesTerminal(terminal, surface, pixels, host.Background);
    }

    [Fact]
    public void RenderedFrame_MatchesTheTerminalPixelByPixel()
    {
        using var host = new TuiSkiaHost();
        host.SetContent(ParityScenes.TextAndBorders());

        AssertFrameMatchesTerminal(host, 20, 6);
    }

    [Fact]
    public void ScrolledFrames_MatchTheTerminalPixelByPixel()
    {
        using var host = new TuiSkiaHost();
        var (window, viewer) = ParityScenes.ScrollableText(20);
        host.SetContent(window);

        foreach (int offset in new[] { 0, 6, 13 })
        {
            viewer.ScrollToVerticalOffset(offset);
            AssertFrameMatchesTerminal(host, 20, 8);
        }
    }

    [Theory]
    [InlineData(12f)]
    [InlineData(16f)]
    [InlineData(28f)]
    public void ParityHoldsAtEveryFontSize(float fontSize)
    {
        using var host = new TuiSkiaHost(fontSize: fontSize);
        host.SetContent(ParityScenes.TextAndBorders());

        AssertFrameMatchesTerminal(host, 18, 5);
    }

    [Fact]
    public void HostBackdrop_FillsTheAreaTheCellGridDoesNotCover()
    {
        using var host = new TuiSkiaHost { Background = SKColors.DarkMagenta };
        host.SetContent(ParityScenes.TextAndBorders());

        // A canvas a few pixels larger than a whole number of cells leaves a band that
        // only the backdrop paints — the counterpart of a terminal row the app never wrote.
        var (gridWidth, gridHeight) = host.SizeForCells(16, 4);
        int width = (int)MathF.Ceiling(gridWidth) + 9;
        int height = (int)MathF.Ceiling(gridHeight) + 7;
        using var target = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        host.Render(target.Canvas, width, height);
        target.Canvas.Flush();
        using var image = target.Snapshot();
        using var surface = new SkiaCellSurface(host.FontFamily, host.FontSize);
        using var pixels = PixelFrame.FromImage(image, surface.CellWidth, surface.CellHeight);

        Assert.Equal(16, host.Columns);
        Assert.Equal(4, host.Rows);
        Assert.Equal(SKColors.DarkMagenta, pixels[width - 1, height - 1]);

        var terminal = TerminalFrame.Capture(host.Window, host.Columns, host.Rows, surface.CreateCapabilities());
        using var backgrounds = PixelFrame.Draw(surface, terminal.BackgroundOnly(), host.Background);
        PixelParity.AssertGlyphInk(terminal, backgrounds, pixels);
    }

    [Fact]
    public void RepeatedFrames_OfAnUnchangedWindowAreIdentical()
    {
        using var host = new TuiSkiaHost();
        host.SetContent(ParityScenes.TextAndBorders());

        using var first = host.RenderToImage(20, 6);
        using var second = host.RenderToImage(20, 6);
        using var a = PixelFrame.FromImage(first, host.CellWidth, host.CellHeight);
        using var b = PixelFrame.FromImage(second, host.CellWidth, host.CellHeight);

        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
                Assert.Equal(a[x, y], b[x, y]);
    }

    [Fact]
    public void EncodedPng_CarriesTheSamePixelsAsTheRenderedImage()
    {
        using var host = new TuiSkiaHost();
        host.SetContent(ParityScenes.TextAndBorders());

        using var image = host.RenderToImage(14, 4);
        using var stream = new MemoryStream();
        host.RenderToPng(stream, 14, 4);
        stream.Position = 0;

        using var decoded = SKBitmap.Decode(stream);
        using var rendered = PixelFrame.FromImage(image, host.CellWidth, host.CellHeight);

        Assert.Equal(rendered.Width, decoded.Width);
        Assert.Equal(rendered.Height, decoded.Height);
        for (int y = 0; y < decoded.Height; y++)
            for (int x = 0; x < decoded.Width; x++)
                Assert.Equal(rendered[x, y], decoded.GetPixel(x, y));
    }
}
