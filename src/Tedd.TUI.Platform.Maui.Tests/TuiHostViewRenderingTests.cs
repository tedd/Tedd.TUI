using SkiaSharp;
using Tedd.TUI.Platform.Maui.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.Maui.Tests;

/// <summary>
/// Pixel-level checks of what <see cref="TuiHostView"/> paints through its
/// <c>OnPaintSurface</c> path (the frame it would present in a real app).
/// </summary>
public class TuiHostViewRenderingTests
{
    private static readonly SKColor Red = new(255, 0, 0);

    [Fact]
    public void Paint_ReportsTheCellGridThatFitsTheCanvas()
    {
        var view = new TuiHostView { Window = new TuiWindow() };
        using var host = new HeadlessHost(view, 320, 160);

        host.Paint();

        Assert.Equal(host.Cells.CellsForSize(320, 160), (view.Columns, view.Rows));
        Assert.True(view.Columns > 1 && view.Rows > 1);
    }

    [Fact]
    public void Paint_FillsEveryCellWithTheWindowBackground()
    {
        var view = new TuiHostView { Window = new TuiWindow { Background = TuiColor.FromRgb(255, 0, 0) } };
        using var host = new HeadlessHost(view, 320, 160);
        host.Paint();

        for (int y = 0; y < view.Rows; y++)
            for (int x = 0; x < view.Columns; x++)
                Assert.Equal(Red, host.PixelAtCell(x, y));
    }

    [Fact]
    public void Paint_ClearsTheBandOutsideTheGridToBlack()
    {
        var view = new TuiHostView { Window = new TuiWindow { Background = TuiColor.FromRgb(255, 0, 0) } };
        // A canvas slightly larger than a whole number of cells leaves a right/bottom band.
        using var probe = new HeadlessHost(view, 10, 10);
        var (gridWidth, gridHeight) = probe.Cells.SizeForCells(10, 4);
        using var host = new HeadlessHost(view, (int)MathF.Ceiling(gridWidth) + 7, (int)MathF.Ceiling(gridHeight) + 5);

        var frame = host.Paint();

        Assert.Equal((10, 4), (view.Columns, view.Rows));
        Assert.Equal(Red, host.PixelAtCell(9, 3));
        Assert.Equal(SKColors.Black, frame.GetPixel(frame.Width - 1, frame.Height - 1));
    }

    [Fact]
    public void Paint_DrawsGlyphsForTextAndLeavesBlankCellsUntouched()
    {
        var view = new TuiHostView
        {
            Window = new TuiWindow
            {
                Background = TuiColor.FromRgb(255, 0, 0),
                Content = new TextBlock { Text = "W#", Foreground = TuiColor.FromRgb(0, 0, 255) }
            }
        };
        using var host = new HeadlessHost(view, 320, 160);
        host.Paint();

        Assert.True(host.CellHasInk(0, 0, Red), "cell (0,0) should contain the 'W' glyph");
        Assert.True(host.CellHasInk(1, 0, Red), "cell (1,0) should contain the '#' glyph");
        Assert.False(host.CellHasInk(5, 3, Red), "an empty cell must stay plain background");
    }

    [Fact]
    public void Paint_UsesControlBackgroundsPerCell()
    {
        // Tall/wide enough to have an interior cell: the frame's corner and edge cells are
        // box-drawing glyphs whose ink crosses the exact centre pixel PixelAtCell samples,
        // so only an interior cell reliably shows the control's plain background fill.
        var border = new Border { Background = TuiColor.FromRgb(0, 255, 0), Width = 6, Height = 4 };
        var view = new TuiHostView { Window = new TuiWindow { Background = TuiColor.FromRgb(255, 0, 0), Content = border } };
        using var host = new HeadlessHost(view, 320, 160);
        host.Paint();

        var (x, y) = host.FindCell(border);
        Assert.Equal(new SKColor(0, 255, 0), host.PixelAtCell(x + 1, y + 1));
        Assert.Equal(Red, host.PixelAtCell(view.Columns - 1, view.Rows - 1));
    }

    [Fact]
    public void FontSize_ChangesTheCellGrid()
    {
        var view = new TuiHostView { Window = new TuiWindow() };
        using var small = new HeadlessHost(view, 320, 160);
        small.Paint();
        int rowsAt16 = view.Rows;

        view.FontSize = 32;
        using var large = new HeadlessHost(view, 320, 160);
        large.Paint();

        Assert.True(view.Rows < rowsAt16, $"32px font should fit fewer rows than 16px ({view.Rows} vs {rowsAt16})");
        Assert.Equal(large.Cells.CellsForSize(320, 160), (view.Columns, view.Rows));
    }

    [Fact]
    public void Paint_AfterAControlChanges_ShowsTheNewState()
    {
        var text = new TextBlock { Text = "W", Foreground = TuiColor.FromRgb(0, 0, 255) };
        var view = new TuiHostView { Window = new TuiWindow { Background = TuiColor.FromRgb(255, 0, 0), Content = text } };
        using var host = new HeadlessHost(view, 320, 160);
        host.Paint();
        Assert.True(host.CellHasInk(0, 0, Red));

        text.Text = ""; // invalidates → RenderRequested → dispatcher → InvalidateSurface (no handler: no-op)
        host.Paint();

        Assert.False(host.CellHasInk(0, 0, Red));
    }

    [Fact]
    public void Paint_ProvidesGraphicsCapabilitiesToTheHostedWindow()
    {
        var view = new TuiHostView { Window = new TuiWindow() };
        using var host = new HeadlessHost(view, 320, 160);

        host.Paint();

        var capabilities = view.HostedWindow.Capabilities;
        Assert.True(capabilities.SupportsGraphics);
        Assert.Equal(Math.Max(1, (int)MathF.Round(host.CellWidth)), capabilities.CharPixelWidth);
        Assert.Equal(Math.Max(1, (int)MathF.Round(host.CellHeight)), capabilities.CharPixelHeight);
    }
}
