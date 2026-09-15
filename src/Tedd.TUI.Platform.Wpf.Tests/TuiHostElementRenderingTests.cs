using System.Windows.Media;
using Tedd.TUI.Platform.Wpf.Tests.TestInfrastructure;

// Inside the Tedd.TUI.* namespace the TUI types win name lookups; alias the colliding
// WPF types explicitly, as TuiHostElement does.
using WpfColor = System.Windows.Media.Color;

namespace Tedd.TUI.Platform.Wpf.Tests;

/// <summary>
/// Paints real TUI scenes through <see cref="TuiHostElement"/> into a bitmap and checks
/// the pixels cell by cell: background runs, border ink, glyph ink, the margin outside
/// the grid, and repaints triggered by TUI-side changes.
/// </summary>
public class TuiHostElementRenderingTests
{
    // Exact values of the TuiColor console palette entries used below.
    private static readonly WpfColor Blue = WpfColor.FromRgb(0, 0, 255);
    private static readonly WpfColor Yellow = WpfColor.FromRgb(255, 255, 0);
    private static readonly WpfColor White = WpfColor.FromRgb(255, 255, 255);
    private static readonly WpfColor Black = WpfColor.FromRgb(0, 0, 0);

    // Element background: deliberately unlike anything the TUI scenes paint.
    private static readonly WpfColor Backdrop = WpfColor.FromRgb(16, 160, 48);

    private static TuiHostElement BorderScene() => new()
    {
        Background = new SolidColorBrush(Backdrop),
        Window = new TuiWindow
        {
            Content = new Border
            {
                Child = new TextBlock { Text = "Hello", Foreground = TuiColor.White },
                Background = TuiColor.Blue,
                BorderColor = TuiColor.Yellow
            }
        }
    };

    // Border layout in a 20x6 grid: frame on row 0/5 and column 0/19, one cell of
    // padding, so the text starts at cell (2, 2).
    private const int Columns = 20, Rows = 6;
    private const int TextRow = 2, TextColumn = 2;

    [Fact]
    public void BorderScene_InteriorCellsArePaintedWithTheBorderBackground()
    {
        StaTest.Run(() =>
        {
            var frame = HostRender.RenderCells(BorderScene(), Columns, Rows);

            foreach (var (column, row) in new[] { (1, 1), (10, 3), (18, 4), (9, TextRow) })
            {
                var cell = frame.Cell(column, row);
                Assert.Equal(Blue, frame.Dominant(cell));
                Assert.True(frame.Fraction(cell, Blue) > 0.98, $"cell ({column}, {row}) should be solid blue");
            }
        });
    }

    [Fact]
    public void BorderScene_FrameCellsCarryYellowInkOverTheBlueBackground()
    {
        StaTest.Run(() =>
        {
            var frame = HostRender.RenderCells(BorderScene(), Columns, Rows);

            var frameCells = new[]
            {
                (0, 0), (Columns - 1, 0), (0, Rows - 1), (Columns - 1, Rows - 1), // corners
                (10, 0), (10, Rows - 1),                                          // horizontal lines
                (0, 3), (Columns - 1, 3)                                          // vertical lines
            };
            foreach (var (column, row) in frameCells)
            {
                var cell = frame.Cell(column, row);
                Assert.True(frame.PeakCoverage(cell, Blue, Yellow) >= 0.4, $"cell ({column}, {row}) should contain yellow line pixels");
                Assert.True(frame.Coverage(cell, Blue, Yellow) >= 0.02, $"cell ({column}, {row}) should carry yellow ink");
                Assert.Equal(Blue, frame.Dominant(cell)); // the line sits on the border's own background
            }

            // Interior cells have no yellow at all.
            Assert.True(frame.Coverage(frame.Cell(10, 3), Blue, Yellow) < 0.01);
            Assert.True(frame.Coverage(frame.Cell(1, 1), Blue, Yellow) < 0.01);
        });
    }

    [Fact]
    public void BorderScene_TextCellsCarryWhiteInk_AndBlankNeighboursDoNot()
    {
        StaTest.Run(() =>
        {
            var frame = HostRender.RenderCells(BorderScene(), Columns, Rows);

            for (int i = 0; i < "Hello".Length; i++)
            {
                var cell = frame.Cell(TextColumn + i, TextRow);
                Assert.True(frame.Coverage(cell, Blue, White) >= 0.05, $"glyph '{"Hello"[i]}' in cell ({TextColumn + i}, {TextRow}) should carry white ink");
                Assert.True(frame.PeakCoverage(cell, Blue, White) >= 0.5, $"glyph '{"Hello"[i]}' should have solid white pixels");
                Assert.Equal(Blue, frame.Dominant(cell));
            }

            foreach (var (column, row) in new[] { (TextColumn - 1, TextRow), (TextColumn + 5, TextRow), (TextColumn, TextRow - 1), (TextColumn, TextRow + 1) })
                Assert.True(frame.Coverage(frame.Cell(column, row), Blue, White) < 0.01, $"cell ({column}, {row}) should be blank");
        });
    }

    [Fact]
    public void PartialCellMarginOutsideTheGrid_ShowsTheElementBackground()
    {
        StaTest.Run(() =>
        {
            var host = BorderScene();
            var frame = HostRender.RenderCells(host, Columns, Rows, extraWidth: 5, extraHeight: 4);

            Assert.Equal(Columns, host.Columns);
            Assert.Equal(Rows, host.Rows);

            // The right/bottom strip is narrower than a cell, so no TUI cell covers it.
            Assert.Equal(1.0, frame.Fraction(HostFrame.Region(frame.Width - 3, 0, 3, frame.Height), Backdrop));
            Assert.Equal(1.0, frame.Fraction(HostFrame.Region(0, frame.Height - 3, frame.Width, 3), Backdrop));

            // ...while the last grid column/row is still the TUI's (blue interior / yellow frame on blue).
            Assert.Equal(Blue, frame.Dominant(frame.Cell(Columns - 1, 3)));
            Assert.Equal(Blue, frame.Dominant(frame.Cell(10, Rows - 1)));
        });
    }

    [Fact]
    public void TransparentTuiBackground_LetsTheElementBackgroundShowThroughTheGrid()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement
            {
                Background = new SolidColorBrush(Backdrop),
                Window = new TuiWindow
                {
                    Background = TuiColor.Transparent,
                    Content = new TextBlock { Text = "X", Foreground = TuiColor.White }
                }
            };
            var frame = HostRender.RenderCells(host, 10, 3);

            // Cells with an alpha-0 TUI background are not painted at all.
            Assert.Equal(1.0, frame.Fraction(frame.Cell(5, 1), Backdrop));
            // The glyph is drawn straight onto the element background.
            Assert.Equal(Backdrop, frame.Dominant(frame.Cell(0, 0)));
            Assert.True(frame.Coverage(frame.Cell(0, 0), Backdrop, White) >= 0.05);
        });
    }

    private static TuiColor LineColor(int line) => TuiColor.FromRgb((byte)(30 + line * 5), 40, (byte)(220 - line * 4));
    private static WpfColor ToWpf(TuiColor color) => WpfColor.FromRgb(color.R, color.G, color.B);

    [Fact]
    public void MouseWheelThroughTheHostedWindow_ScrollsNewRowsIntoView()
    {
        StaTest.Run(() =>
        {
            // 40 one-row lines, each with its own background colour, in an 8-row viewport.
            var stack = new StackPanel();
            for (int i = 0; i < 40; i++)
                stack.Children.Add(new TextBlock { Text = $"Line {i:00}      ", Foreground = TuiColor.White, Background = LineColor(i) });
            var viewer = new ScrollViewer { Content = stack };
            var host = new TuiHostElement { Window = new TuiWindow { Content = viewer, Background = TuiColor.Black } };

            var before = HostRender.RenderCells(host, 20, 8);
            for (int row = 0; row < 8; row++)
                Assert.Equal(ToWpf(LineColor(row)), before.Dominant(before.Cell(9, row))); // column 9 is a space: pure line background
            Assert.True(before.Coverage(before.Cell(0, 0), ToWpf(LineColor(0)), White) >= 0.05, "the 'L' glyph should be visible");

            // One notch towards the user = ScrollViewer.WheelScrollLines (3) rows down.
            host.HostedWindow.ProcessMouse(new MouseWheelEventArgs { GlobalX = 3, GlobalY = 2, Delta = -120 });
            Assert.Equal(3, viewer.VerticalOffset);

            var after = HostRender.Rerender(host);
            for (int row = 0; row < 8; row++)
                Assert.Equal(ToWpf(LineColor(row + 3)), after.Dominant(after.Cell(9, row)));

            // And back up again.
            host.HostedWindow.ProcessMouse(new MouseWheelEventArgs { GlobalX = 3, GlobalY = 2, Delta = 120 });
            Assert.Equal(0, viewer.VerticalOffset);

            var restored = HostRender.Rerender(host);
            for (int row = 0; row < 8; row++)
                Assert.Equal(ToWpf(LineColor(row)), restored.Dominant(restored.Cell(9, row)));
        });
    }

    [Fact]
    public void ChangingHostedText_RepaintsOnTheNextDispatcherPass()
    {
        StaTest.Run(() =>
        {
            var text = new TextBlock { Text = "", Foreground = TuiColor.White };
            var host = new TuiHostElement { Window = new TuiWindow { Content = text, Background = TuiColor.Black } };

            var before = HostRender.RenderCells(host, 12, 3);
            Assert.True(before.Coverage(before.Cell(0, 0), Black, White) < 0.005, "nothing is drawn before the text is set");

            text.Text = "WWWWWW";

            // TuiWindow.VisualChanged is coalesced into a dispatcher callback: nothing
            // has been invalidated synchronously.
            Assert.True(host.IsArrangeValid);

            var after = HostRender.Rerender(host);
            for (int column = 0; column < 6; column++)
                Assert.True(after.Coverage(after.Cell(column, 0), Black, White) >= 0.1, $"cell ({column}, 0) should now show a 'W'");
            Assert.True(after.Coverage(after.Cell(6, 0), Black, White) < 0.02, "the cell after the text stays blank");
            Assert.True(after.Coverage(after.Cell(0, 1), Black, White) < 0.02, "the row below stays blank");
        });
    }

    [Fact]
    public void ChangingTheFontSize_RemeasuresCellsAndTheGrid()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Window = new TuiWindow { Background = TuiColor.Black } };
            var (width16, height16) = HostRender.MeasureCell(host);

            HostRender.Render(host, 400, 200);
            Assert.Equal((int)(400 / width16), host.Columns);
            Assert.Equal((int)(200 / height16), host.Rows);

            host.FontSize = 32;
            var (width32, height32) = HostRender.MeasureCell(host);
            Assert.InRange(width32 / width16, 1.9, 2.1);
            Assert.InRange(height32 / height16, 1.9, 2.1);

            // The font change invalidated the visual; the same pixel size now holds fewer cells.
            HostRender.Render(host, 400, 200);
            Assert.Equal((int)(400 / width32), host.Columns);
            Assert.Equal((int)(200 / height32), host.Rows);
        });
    }

    [Fact]
    public void Rendering_PublishesGraphicsCapabilitiesMatchingTheCellSize()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Window = new TuiWindow() };
            HostRender.RenderCells(host, 10, 3);

            var (cellWidth, cellHeight) = HostRender.MeasureCell(host);
            var capabilities = host.HostedWindow.Capabilities;
            Assert.True(capabilities.SupportsGraphics);
            Assert.Equal((int)Math.Round(cellWidth), capabilities.CharPixelWidth);
            Assert.Equal((int)Math.Round(cellHeight), capabilities.CharPixelHeight);
        });
    }
}
