using System;
using SkiaSharp;
using Tedd.TUI;
using Tedd.TUI.Platform.Sdl2;

namespace Tedd.TUI.Platform.Sdl2.Tests;

/// <summary>
/// Pixel parity for the SDL2 backend. Frames take the full path — Skia paints into a
/// locked streaming texture, SDL copies it to the render target — and are then read back
/// out of the renderer and compared against the frame a terminal would print.
/// </summary>
/// <remarks>Skipped silently where SDL cannot open a window.</remarks>
[Collection("sdl-dummy")]
public class TuiSdl2HostParityTests
{
    private readonly SdlDummyFixture _sdl;

    public TuiSdl2HostParityTests(SdlDummyFixture sdl) => _sdl = sdl;

    [Theory]
    [InlineData(12, 4)]
    [InlineData(20, 6)]
    [InlineData(40, 12)]
    public void TexturePixels_MatchTheTerminalPixelByPixel(int columns, int rows)
    {
        using var host = new TuiSdl2Host();
        host.SetContent(ParityScenes.TextAndBorders());

        using var target = SdlFrame.TryAttach(_sdl, host, columns, rows);
        if (target == null) return;

        host.RenderFrame(present: false);

        using var surface = new SkiaCellSurface(host.FontFamily, host.FontSize);
        using var pixels = target.ReadPixels(surface.CellWidth, surface.CellHeight);
        var terminal = TerminalFrame.Capture(host.Window, host.Columns, host.Rows, surface.CreateCapabilities());

        Assert.Equal(columns, host.Columns);
        Assert.Equal(rows, host.Rows);
        PixelParity.AssertMatchesTerminal(terminal, surface, pixels, host.Background);
    }

    [Fact]
    public void ScrolledFrames_MatchTheTerminalPixelByPixel()
    {
        using var host = new TuiSdl2Host();
        var (window, viewer) = ParityScenes.ScrollableText(20);
        host.SetContent(window);

        using var target = SdlFrame.TryAttach(_sdl, host, 20, 8);
        if (target == null) return;

        using var surface = new SkiaCellSurface(host.FontFamily, host.FontSize);

        foreach (int offset in new[] { 0, 6, 13 })
        {
            viewer.ScrollToVerticalOffset(offset);
            host.RenderFrame(present: false);

            using var pixels = target.ReadPixels(surface.CellWidth, surface.CellHeight);
            var terminal = TerminalFrame.Capture(host.Window, host.Columns, host.Rows, surface.CreateCapabilities());

            PixelParity.AssertMatchesTerminal(terminal, surface, pixels, host.Background);
        }
    }

    [Fact]
    public void TexturePixels_AreIdenticalToWhatTheSkiaHostRendersOnItsOwn()
    {
        using var host = new TuiSdl2Host();
        host.SetContent(ParityScenes.TextAndBorders());

        using var target = SdlFrame.TryAttach(_sdl, host, 18, 5);
        if (target == null) return;

        host.RenderFrame(present: false);

        using var pixels = target.ReadPixels(host.Skia.CellWidth, host.Skia.CellHeight);
        using var image = host.Skia.RenderToImage(18, 5);
        using var direct = PixelFrame.FromImage(image, host.Skia.CellWidth, host.Skia.CellHeight);

        // The SDL window is sized to whole cells, so the texture and the offscreen render
        // cover exactly the same pixels; the texture round-trip must not change any of them.
        Assert.Equal(direct.Width, pixels.Width);
        Assert.Equal(direct.Height, pixels.Height);
        for (int y = 0; y < direct.Height; y++)
            for (int x = 0; x < direct.Width; x++)
                Assert.Equal(direct[x, y], pixels[x, y]);
    }

    [Fact]
    public void PixelsBeyondTheLastWholeCell_KeepTheHostBackdrop()
    {
        using var host = new TuiSdl2Host { Background = SKColors.DarkSlateBlue };
        host.SetContent(ParityScenes.TextAndBorders());

        using var target = SdlFrame.TryAttach(_sdl, host, 16, 4, extraWidth: 9, extraHeight: 7);
        if (target == null) return;

        host.RenderFrame(present: false);

        using var surface = new SkiaCellSurface(host.FontFamily, host.FontSize);
        using var pixels = target.ReadPixels(surface.CellWidth, surface.CellHeight);

        Assert.Equal(16, host.Columns);
        Assert.Equal(4, host.Rows);
        Assert.Equal(SKColors.DarkSlateBlue, pixels[target.Width - 1, target.Height - 1]);
        Assert.Equal(SKColors.DarkSlateBlue, pixels[target.Width - 1, 0]);
        Assert.Equal(SKColors.DarkSlateBlue, pixels[0, target.Height - 1]);
    }
}
