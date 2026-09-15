using System.Windows.Media;
using Tedd.TUI.Platform.Wpf.Tests.TestInfrastructure;

// Inside the Tedd.TUI.* namespace the TUI types win name lookups; alias the colliding WPF
// type explicitly, as TuiHostElement does.
using WpfColor = System.Windows.Media.Color;

namespace Tedd.TUI.Platform.Wpf.Tests;

/// <summary>
/// Glyphs outside printable ASCII are placed one per cell, and one wider than its cell -- a
/// CJK ideograph from a fallback font -- is squeezed into it, so nothing it draws lands on the
/// neighbouring cell, which may be a frame line or a scrollbar.
/// </summary>
public class TuiHostElementGlyphTests
{
    private static readonly WpfColor White = WpfColor.FromRgb(255, 255, 255);
    private static readonly WpfColor Black = WpfColor.FromRgb(0, 0, 0);

    private static TuiHostElement Scene(string text) => new()
    {
        Background = new SolidColorBrush(Black),
        Window = new TuiWindow
        {
            Content = new TextBlock { Text = text, Foreground = TuiColor.White, Background = TuiColor.Black }
        }
    };

    [Fact]
    public void WideGlyph_LeavesTheNextCellBlank()
    {
        StaTest.Run(() =>
        {
            var frame = HostRender.RenderCells(Scene("\u65e5 |"), 6, 1);

            Assert.True(frame.Coverage(frame.Cell(0, 0), Black, White) > 0.02, "the ideograph should be drawn in its own cell");
            Assert.True(frame.Coverage(frame.Cell(1, 0), Black, White) < 0.005, "nothing may spill onto the blank cell after it");
            Assert.True(frame.Coverage(frame.Cell(2, 0), Black, White) > 0.02, "the bar after it stays in its own cell");
        });
    }

    [Fact]
    public void ControlCharacters_DrawNothing()
    {
        StaTest.Run(() =>
        {
            var frame = HostRender.RenderCells(Scene("\t\u007f\u0085|"), 6, 1);

            for (int x = 0; x < 3; x++)
                Assert.True(frame.Coverage(frame.Cell(x, 0), Black, White) < 0.005, $"cell {x} should be blank");
            Assert.True(frame.Coverage(frame.Cell(3, 0), Black, White) > 0.02, "the bar should be drawn in its own cell");
        });
    }

    [Fact]
    public void FrameLinesMixedWithText_StayOnTheGrid()
    {
        StaTest.Run(() =>
        {
            var frame = HostRender.RenderCells(Scene("a\u2502b\u2502c"), 8, 1);

            for (int x = 0; x < 5; x++)
                Assert.True(frame.Coverage(frame.Cell(x, 0), Black, White) > 0.02, $"cell {x} should carry its own glyph");
            Assert.True(frame.Coverage(frame.Cell(5, 0), Black, White) < 0.005, "nothing may land after the last glyph");
        });
    }
}
