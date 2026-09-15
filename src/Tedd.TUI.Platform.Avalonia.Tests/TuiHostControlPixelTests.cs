using Avalonia.Headless.XUnit;
using Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure;
using Tedd.TUI.Surface.Skia;
using static Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure.Scenes;

namespace Tedd.TUI.Platform.Avalonia.Tests;

/// <summary>
/// What Avalonia's headless Skia pipeline actually shows for a hosted TUI, checked cell by
/// cell in captured frames.
/// </summary>
public class TuiHostControlPixelTests
{
    [AvaloniaFact]
    public void Frame_CoversTheHostAtTheRequestedCellGrid()
    {
        var (window, _, _) = BorderScene();
        using var fixture = new HeadlessTuiHost(window, 12, 5);

        var frame = fixture.Capture();

        Assert.Equal(fixture.PixelWidth, frame.Width);
        Assert.Equal(fixture.PixelHeight, frame.Height);
        Assert.Equal(12, fixture.Host.Columns);
        Assert.Equal(5, fixture.Host.Rows);
        Assert.Equal(fixture.Window.ClientSize.Width, fixture.Host.Bounds.Width, 0.001);
        Assert.Equal(fixture.Window.ClientSize.Height, fixture.Host.Bounds.Height, 0.001);
        Assert.Equal(0, frame.OriginX);
        Assert.Equal(0, frame.OriginY);
    }

    [AvaloniaFact]
    public void Border_Interior_IsAUniformRunOfItsBackground()
    {
        var (window, border, _) = BorderScene();
        using var fixture = new HeadlessTuiHost(window, 12, 5);

        var frame = fixture.Capture();
        var o = border.PointToScreen(new Point(0, 0));

        // Row 1 holds "Hi" in columns 1-2; every other content cell is an empty blue run.
        PixelAssert.Blank(frame, o.X + 4, o.Y + 1, Blue);
        PixelAssert.Blank(frame, o.X + 8, o.Y + 1, Blue);
        PixelAssert.Blank(frame, o.X + 1, o.Y + 2, Blue);
        PixelAssert.Blank(frame, o.X + 5, o.Y + 2, Blue);
        PixelAssert.Blank(frame, o.X + 8, o.Y + 2, Blue);
    }

    [AvaloniaFact]
    public void Border_Lines_CarryTheBorderColour()
    {
        var (window, border, _) = BorderScene();
        using var fixture = new HeadlessTuiHost(window, 12, 5);

        var frame = fixture.Capture();
        var o = border.PointToScreen(new Point(0, 0));

        // Corners, both horizontal edges and both vertical edges of the 10x4 box.
        foreach (var (x, y) in new[] { (0, 0), (9, 0), (0, 3), (9, 3), (5, 0), (5, 3), (0, 2), (9, 1) })
        {
            PixelAssert.Background(frame, o.X + x, o.Y + y, Blue);
            PixelAssert.Ink(frame, o.X + x, o.Y + y, Blue, Red);
        }
    }

    [AvaloniaFact]
    public void Text_Cells_CarryTheForegroundColour_AndBlankNeighboursDoNot()
    {
        var (window, border, _) = BorderScene();
        using var fixture = new HeadlessTuiHost(window, 12, 5);

        var frame = fixture.Capture();
        var o = border.PointToScreen(new Point(0, 0));

        PixelAssert.Background(frame, o.X + 1, o.Y + 1, Blue);
        PixelAssert.Ink(frame, o.X + 1, o.Y + 1, Blue, Green); // H
        PixelAssert.Ink(frame, o.X + 2, o.Y + 1, Blue, Green); // i
        PixelAssert.Blank(frame, o.X + 3, o.Y + 1, Blue);

        // Green text must not pass for red ink: a wrong colour leaves a large residual.
        var (coverage, residual, _) = frame.Ink(o.X + 1, o.Y + 1, Blue, Red);
        Assert.True(coverage < 0.3 || residual > 48, "the text cell must not read as red ink");
    }

    [AvaloniaFact]
    public void Pixels_OutsideTheCellGrid_AreBlack()
    {
        var (window, _, _) = BorderScene();
        // 7 px wider and 5 px taller than the 12x5 grid: the bands past the last whole cell
        // are not TUI cells, and the host paints them black.
        using var fixture = new HeadlessTuiHost(window, 12, 5, extraPixelsX: 7, extraPixelsY: 5);

        var frame = fixture.Capture();

        Assert.Equal(12, fixture.Host.Columns);
        Assert.Equal(5, fixture.Host.Rows);
        for (int y = 0; y < frame.Height; y += 3)
        {
            PixelAssert.Pixel(frame, frame.Width - 1, y, Black);
            PixelAssert.Pixel(frame, frame.Width - 4, y, Black);
        }
        for (int x = 0; x < frame.Width; x += 5)
        {
            PixelAssert.Pixel(frame, x, frame.Height - 1, Black);
            PixelAssert.Pixel(frame, x, frame.Height - 3, Black);
        }
        // Inside the grid the empty window cells are the buffer's default black, but the
        // Border cell next to them is not, so the band check above is not vacuous.
        PixelAssert.Blank(frame, 11, 4, Black);
        PixelAssert.Background(frame, 9, 1, Blue);
    }

    [AvaloniaFact]
    public void Frame_AgreesWithTheHostedWindowsCellBuffer()
    {
        var (window, _, _) = BorderScene();
        using var fixture = new HeadlessTuiHost(window, 12, 5);

        var frame = fixture.Capture();
        var buffer = fixture.RenderBuffer();

        for (int y = 0; y < buffer.Height; y++)
        {
            for (int x = 0; x < buffer.Width; x++)
            {
                var cell = buffer.GetPixel(x, y);
                var background = HeadlessTuiHost.CellBackground(buffer, x, y);
                PixelAssert.Background(frame, x, y, background);
                if (cell.Character is ' ' or '\0')
                    PixelAssert.NoInk(frame, x, y, background);
                else
                    PixelAssert.Ink(frame, x, y, background, cell.Foreground, minCoverage: 0.25);
            }
        }
    }

    [AvaloniaFact]
    public void ScrollViewer_VisibleRows_ChangeAfterAProgrammaticScroll()
    {
        var (window, viewer) = ScrollScene();
        using var fixture = new HeadlessTuiHost(window, 12, 6);

        var before = fixture.Capture();
        PixelAssert.Ink(before, 0, 0, Black, RowPalette[0]); // "Row00"
        PixelAssert.Ink(before, 0, 3, Black, RowPalette[3]); // "Row03"

        viewer.ScrollToVerticalOffset(3);
        var after = fixture.Capture();

        Assert.Equal(3, viewer.VerticalOffset);
        AssertRowsShiftedUp(before, after, 3);
    }

    [AvaloniaFact]
    public void ScrollViewer_WheelGesture_RepaintsTheShiftedRows()
    {
        var (window, viewer) = ScrollScene();
        using var fixture = new HeadlessTuiHost(window, 12, 6);
        var before = fixture.Capture();

        fixture.Wheel(fixture.CellCenter(5, 2), -1);
        var after = fixture.Capture();

        int lines = ScrollViewer.WheelScrollLines;
        Assert.Equal(lines, viewer.VerticalOffset);
        AssertRowsShiftedUp(before, after, lines);
    }

    [AvaloniaFact]
    public void RenderScaling2_DoublesThePixelGridButKeepsTheCells()
    {
        var (window, border, _) = BorderScene();
        using var fixture = new HeadlessTuiHost(window, 12, 5, renderScaling: 2.0);

        var frame = fixture.Capture();

        Assert.Equal(2.0, fixture.Scale);
        Assert.Equal(fixture.PixelWidth, frame.Width);
        Assert.Equal(fixture.PixelHeight, frame.Height);
        Assert.Equal(12, fixture.Host.Columns);
        Assert.Equal(5, fixture.Host.Rows);
        using var unscaled = new SkiaCellSurface(null, 16f);
        Assert.True(fixture.Metrics.CellWidth > unscaled.CellWidth * 1.5f, "the surface font should follow the render scaling");

        var o = border.PointToScreen(new Point(0, 0));
        PixelAssert.Blank(frame, o.X + 4, o.Y + 2, Blue);
        PixelAssert.Ink(frame, o.X, o.Y, Blue, Red);
        PixelAssert.Ink(frame, o.X + 1, o.Y + 1, Blue, Green);
        PixelAssert.Blank(frame, 11, 4, Black);
    }

    /// <summary>
    /// After scrolling <paramref name="lines"/> rows, every content column (the scrollbar in
    /// column 11 excluded) of the old row <c>lines</c> is now row 0, pixel for pixel, while
    /// row 0 itself changed.
    /// </summary>
    private static void AssertRowsShiftedUp(PixelFrame before, PixelFrame after, int lines)
    {
        for (int x = 0; x < 11; x++)
        {
            Assert.True(before.CellsIdentical(x, lines, after, x, 0),
                $"column {x}: row {lines} of the first frame should now be row 0");
            Assert.True(before.CellsIdentical(x, lines + 1, after, x, 1),
                $"column {x}: row {lines + 1} of the first frame should now be row 1");
        }
        Assert.False(before.CellsIdentical(4, 0, after, 4, 0), "the top row should show a different label");
    }
}
