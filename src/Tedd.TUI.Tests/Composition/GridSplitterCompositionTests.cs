using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests.Composition;

/// <summary>
/// A two-pane layout declared in XAML: a Grid with a ListBox, a GridSplitter and a Border
/// in three columns. Dragging the splitter through the window pipeline has to move the
/// column boundary in the grid, the arranged panes and the rendered frame together.
/// </summary>
public class GridSplitterCompositionTests
{
    private const string Xaml = @"
<Grid xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' Width='40' Height='10'>
  <Grid.ColumnDefinitions>
    <ColumnDefinition Width='*' />
    <ColumnDefinition Width='Auto' />
    <ColumnDefinition Width='*' />
  </Grid.ColumnDefinitions>
  <ListBox x:Name='Left' Grid.Column='0' />
  <GridSplitter x:Name='Splitter' Grid.Column='1' Width='1' ResizeDirection='Columns' />
  <Border x:Name='Right' Grid.Column='2'>
    <TextBlock Text='Right pane' />
  </Border>
</Grid>";

    private sealed class Controller
    {
        public ListBox Left = null!;
        public GridSplitter Splitter = null!;
        public Border Right = null!;
    }

    private static (Controller Controller, Grid Grid, ControlTestHost Host) Create()
    {
        var c = new Controller();
        var grid = (Grid)XamlLoader.Load(Xaml, c);
        for (int i = 0; i < 5; i++)
            c.Left.Items.Add("row " + i);
        var host = new ControlTestHost(grid, 50, 12);
        host.RenderFrame();
        return (c, grid, host);
    }

    [Fact]
    public void Panes_SplitTheWidthEvenlyAroundTheSplitter()
    {
        var (c, _, host) = Create();

        var frame = host.RenderFrame();

        int left = c.Left.RenderSize.Width;
        int right = c.Right.RenderSize.Width;
        Assert.InRange(left, 19, 20);
        Assert.InRange(right, 19, 20);
        Assert.Equal(1, c.Splitter.RenderSize.Width);
        Assert.Equal(left, c.Splitter.PointToScreen(new Point(0, 0)).X);
        Assert.Equal(left + 1, c.Right.PointToScreen(new Point(0, 0)).X);
        Assert.Equal('┌', frame.GetPixel(left + 1, 0).Character);
        Assert.Contains("row 0", ControlTestHost.Row(frame, 0));
        Assert.Contains("Right pane", VirtualBufferAssertions.GetText(frame));
    }

    [Fact]
    public void DraggingTheSplitterRight_WidensTheLeftPane_AndRedrawsBoth()
    {
        var (c, grid, host) = Create();
        var splitter = c.Splitter.PointToScreen(new Point(0, 0));
        int left = c.Left.RenderSize.Width;
        int right = c.Right.RenderSize.Width;

        host.MouseDown(splitter.X, splitter.Y + 4);
        Assert.Same(c.Splitter, host.Window.CapturedElement);
        host.MouseMove(splitter.X + 5, splitter.Y + 4);
        host.MouseUp(splitter.X + 5, splitter.Y + 4);
        Assert.Null(host.Window.CapturedElement);

        var frame = host.RenderFrame();
        Assert.Equal(left + 5, c.Left.RenderSize.Width);
        Assert.Equal(right - 5, c.Right.RenderSize.Width);
        Assert.Equal(left + 5, c.Splitter.PointToScreen(new Point(0, 0)).X);
        Assert.Equal(left + 6, c.Right.PointToScreen(new Point(0, 0)).X);
        Assert.Equal('┌', frame.GetPixel(left + 6, 0).Character);
        Assert.Equal(GridUnitType.Pixel, grid.ColumnDefinitions[0].Width.GridUnitType);
    }

    [Fact]
    public void DraggingTheSplitterPastTheLeftEdge_StopsAtZeroWidth()
    {
        var (c, _, host) = Create();
        var splitter = c.Splitter.PointToScreen(new Point(0, 0));

        host.MouseDown(splitter.X, splitter.Y + 4);
        host.MouseMove(splitter.X - 40, splitter.Y + 4);
        host.MouseUp(splitter.X - 40, splitter.Y + 4);

        host.RenderFrame();
        Assert.Equal(0, c.Left.RenderSize.Width);
        Assert.Equal(0, c.Splitter.PointToScreen(new Point(0, 0)).X);
        Assert.Equal(1, c.Right.PointToScreen(new Point(0, 0)).X);
    }

    [Fact]
    public void AfterADrag_ClicksLandInTheResizedPanes()
    {
        var (c, _, host) = Create();
        var splitter = c.Splitter.PointToScreen(new Point(0, 0));
        host.MouseDown(splitter.X, splitter.Y + 4);
        host.MouseMove(splitter.X + 5, splitter.Y + 4);
        host.MouseUp(splitter.X + 5, splitter.Y + 4);
        host.RenderFrame();

        // Column 23 used to be the right pane; it is list territory now.
        host.Click(23, 2);

        Assert.True(c.Left.IsFocused);
        Assert.Equal(2, c.Left.SelectedIndex);
    }
}
