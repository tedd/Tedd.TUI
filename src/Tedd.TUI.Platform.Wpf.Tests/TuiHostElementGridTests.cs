using System.Windows.Media;
using Tedd.TUI.Platform.Wpf.Tests.TestInfrastructure;

// Inside the Tedd.TUI.* namespace the TUI types win name lookups; alias the colliding
// WPF types explicitly, as TuiHostElement does.
using WpfSize = System.Windows.Size;

namespace Tedd.TUI.Platform.Wpf.Tests;

/// <summary>Cell grid sizing: how many columns/rows a pixel size yields, and what the element asks for.</summary>
public class TuiHostElementGridTests
{
    [Theory]
    [InlineData(80, 25, 0, 0)]
    [InlineData(40, 12, 3, 2)]
    [InlineData(1, 1, 0, 0)]
    [InlineData(33, 7, 4, 4)]
    public void GridSize_IsTheWholeNumberOfCellsThatFit(int columns, int rows, int extraWidth, int extraHeight)
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Window = new TuiWindow() };
            HostRender.RenderCells(host, columns, rows, extraWidth, extraHeight);

            Assert.Equal(columns, host.Columns);
            Assert.Equal(rows, host.Rows);
        });
    }

    [Theory]
    [InlineData(333, 217)]
    [InlineData(1024, 768)]
    [InlineData(5, 5)]
    public void GridSize_ForArbitraryPixelSizes_IsFloorOfSizeOverCellSize(int width, int height)
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Window = new TuiWindow() };
            var (cellWidth, cellHeight) = HostRender.MeasureCell(host);
            HostRender.Render(host, width, height);

            Assert.Equal(Math.Max(1, (int)(width / cellWidth)), host.Columns);
            Assert.Equal(Math.Max(1, (int)(height / cellHeight)), host.Rows);
        });
    }

    [Fact]
    public void UnconstrainedMeasure_AsksForAn80x25Grid()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement();
            var (cellWidth, cellHeight) = HostRender.MeasureCell(host);

            host.Measure(new WpfSize(double.PositiveInfinity, double.PositiveInfinity));

            Assert.Equal(80 * cellWidth, host.DesiredSize.Width, precision: 6);
            Assert.Equal(25 * cellHeight, host.DesiredSize.Height, precision: 6);
        });
    }

    [Fact]
    public void PartiallyConstrainedMeasure_FillsTheConstrainedAxisAndDefaultsTheOther()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement();
            var (cellWidth, _) = HostRender.MeasureCell(host);

            host.Measure(new WpfSize(double.PositiveInfinity, 200));

            Assert.Equal(80 * cellWidth, host.DesiredSize.Width, precision: 6);
            Assert.Equal(200, host.DesiredSize.Height, precision: 6);
        });
    }

    [Fact]
    public void ConstrainedMeasure_FillsWhateverSpaceIsOffered()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement();
            host.Measure(new WpfSize(301.5, 149.25));

            Assert.Equal(301.5, host.DesiredSize.Width, precision: 6);
            Assert.Equal(149.25, host.DesiredSize.Height, precision: 6);
        });
    }

    [Fact]
    public void Defaults_UseAMonospaceStackAt16PixelsOnBlack()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement();

            Assert.Equal(16.0, host.FontSize);
            Assert.Equal("Cascadia Mono, Consolas, Courier New", host.FontFamily.Source);
            Assert.Same(Brushes.Black, host.Background);
            Assert.True(host.Focusable);
            Assert.Null(host.Window);
            Assert.Null(host.Xaml);
            Assert.Null(host.Source);
            Assert.Null(host.Controller);
        });
    }

    [Fact]
    public void ColumnsAndRows_AreZeroUntilTheFirstRender()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Window = new TuiWindow() };
            Assert.Equal(0, host.Columns);
            Assert.Equal(0, host.Rows);

            HostRender.RenderCells(host, 12, 4);
            Assert.Equal(12, host.Columns);
            Assert.Equal(4, host.Rows);
        });
    }
}
