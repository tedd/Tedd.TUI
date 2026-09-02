using System;

namespace Tedd.TUI.Surface.Skia.Tests;

/// <summary>
/// The parity suites treat the replayed escape stream as the terminal's output, so these
/// tests establish that the replay really does reproduce the frame the renderer was given.
/// </summary>
public class TerminalFrameTests
{
    [Fact]
    public void EscapeStream_ReproducesEveryCellOfTheBuffer()
    {
        var buffer = ParityScenes.ColorPatchwork(24, 8);

        var terminal = TerminalFrame.Capture(buffer);

        for (int y = 0; y < buffer.Height; y++)
        {
            for (int x = 0; x < buffer.Width; x++)
            {
                var expected = buffer.GetPixel(x, y);
                var actual = terminal[x, y];

                Assert.Equal(TerminalFrame.DisplayCharacter(expected.Character), actual.Character);
                Assert.Equal(expected.Foreground.Packed & 0x00FFFFFFu, actual.Foreground.Packed & 0x00FFFFFFu);
                Assert.Equal(expected.Background.Packed & 0x00FFFFFFu, actual.Background.Packed & 0x00FFFFFFu);
            }
        }
    }

    [Fact]
    public void ControlCharacters_AreShownAsSpaces()
    {
        var buffer = new VirtualBuffer(3, 1);
        buffer.SetPixel(0, 0, '\t', TuiColor.White, TuiColor.Black);
        buffer.SetPixel(1, 0, '\0', TuiColor.White, TuiColor.Black);
        buffer.SetPixel(2, 0, 'x', TuiColor.White, TuiColor.Black);

        var terminal = TerminalFrame.Capture(buffer);

        Assert.Equal("  x\n", terminal.ToText());
        Assert.False(terminal.HasGlyph(0, 0));
        Assert.False(terminal.HasGlyph(1, 0));
        Assert.True(terminal.HasGlyph(2, 0));
    }

    [Fact]
    public void BackgroundOnly_KeepsColorsAndDropsGlyphs()
    {
        var buffer = ParityScenes.ColorPatchwork(6, 3);
        var terminal = TerminalFrame.Capture(buffer);

        var blanked = terminal.BackgroundOnly();

        for (int y = 0; y < terminal.Height; y++)
        {
            for (int x = 0; x < terminal.Width; x++)
            {
                Assert.Equal(' ', blanked.GetPixel(x, y).Character);
                Assert.Equal(terminal[x, y].Background.Packed, blanked.GetPixel(x, y).Background.Packed);
            }
        }
    }

    [Fact]
    public void WindowCapture_RendersThroughTheOrdinaryLayoutPasses()
    {
        var window = ParityScenes.TextAndBorders();

        var terminal = TerminalFrame.Capture(window, 20, 6, new SurfaceCapabilities());

        Assert.Contains("Parity", terminal.ToText());
        Assert.Equal(20, terminal.Width);
        Assert.Equal(6, terminal.Height);
    }
}
