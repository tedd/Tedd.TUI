using SkiaSharp;
using Tedd.TUI.Surface.Skia.Tests.TestInfrastructure;

namespace Tedd.TUI.Surface.Skia.Tests;

/// <summary>
/// Glyphs the shared cell surface draws must stay inside their own cells: control characters
/// draw nothing, and a glyph wider than its cell is squeezed into it rather than spilling over
/// the neighbour, which may be a frame line or a scrollbar.
/// </summary>
public class SkiaCellSurfaceGlyphTests
{
    private static readonly SKColor Backdrop = SKColors.Black;

    [Fact]
    public void ControlCharacters_PaintNoInk()
    {
        using var surface = new SkiaCellSurface(fontSize: 16f);
        var buffer = new VirtualBuffer(5, 1);
        buffer.DrawString(0, 0, "\t\0\u007f\u0085\u001b", TuiColor.White, TuiColor.Black);

        using var frame = PixelFrame.Draw(surface, buffer, Backdrop);

        for (int x = 0; x < 5; x++)
            Assert.True(frame.ForegroundInk(x, 0, TuiColor.White, TuiColor.Black) < 0.001, $"cell {x} should be blank");
    }

    [Fact]
    public void GlyphWiderThanItsCell_IsSqueezedInsideIt()
    {
        // The proportional face a surface falls back to when no monospace font is installed has
        // glyphs wider than the 'W' the cell width is measured from: an em dash spans a full em.
        using var surface = new SkiaCellSurface("Arial", 64f);
        var buffer = new VirtualBuffer(3, 1);
        buffer.SetPixel(0, 0, '\u2014', TuiColor.White, TuiColor.Black);

        using var frame = PixelFrame.Draw(surface, buffer, Backdrop);

        var cell = frame.CellBounds(0, 0);
        int rightmostInk = RightmostInkColumn(frame);
        Assert.True(frame.ForegroundInk(0, 0, TuiColor.White, TuiColor.Black) > 0.01, "the dash should still be drawn");
        Assert.True(rightmostInk <= cell.Right, $"ink reaches pixel column {rightmostInk}, past the cell's right edge at {cell.Right}");
    }

    private static int RightmostInkColumn(PixelFrame frame)
    {
        for (int x = frame.Width - 1; x >= 0; x--)
            for (int y = 0; y < frame.Height; y++)
                if (frame[x, y].Red > 40)
                    return x;
        return -1;
    }
}
