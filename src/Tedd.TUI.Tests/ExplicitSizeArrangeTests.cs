using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

/// <summary>
/// An explicit Width/Height is a size, not a preference. Arrange used to hand a stretched
/// element the whole slot regardless, so a control pinned to 24 columns inside a panel
/// arranged over its 120-column content became 120 columns wide. Anything the control draws
/// at its own trailing edge went with it -- a scroll surface's scrollbar most of all, drawn
/// far outside the window where neither the eye nor a click could find it.
/// </summary>
public class ExplicitSizeArrangeTests
{
    private static StackPanel Lines(int count, int width)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < count; i++)
            panel.AddChild(new TextBlock { Text = new string('#', width), Width = width, Height = 1 });
        return panel;
    }

    [Fact]
    public void StretchedChild_IsNotWidenedPastItsExplicitWidth()
    {
        var pinned = new Border { Width = 10, Height = 4 };
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.AddChild(pinned);
        new ControlTestHost(panel, 40, 10);

        Assert.Equal(10, pinned.RenderSize.Width);
        Assert.Equal(4, pinned.RenderSize.Height);
        Assert.Equal(0, pinned.RenderSize.X);
    }

    [Fact]
    public void StretchedChild_IsNotHeightenedPastItsExplicitHeight()
    {
        var pinned = new Border { Width = 10, Height = 4 };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.AddChild(pinned);
        new ControlTestHost(panel, 40, 20);

        Assert.Equal(4, pinned.RenderSize.Height);
        Assert.Equal(0, pinned.RenderSize.Y);
    }

    [Fact]
    public void ChildWithNoExplicitSize_StillStretchesToFillItsSlot()
    {
        var stretched = new Border();
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.AddChild(stretched);
        new ControlTestHost(panel, 40, 10);

        Assert.Equal(40, stretched.RenderSize.Width);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Left)]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void ExplicitWidthIsHonouredUnderEveryAlignment(HorizontalAlignment alignment)
    {
        var pinned = new Border { Width = 10, Height = 4, HorizontalAlignment = alignment };
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.AddChild(pinned);
        new ControlTestHost(panel, 40, 10);

        Assert.Equal(10, pinned.RenderSize.Width);
    }

    [Fact]
    public void PinnedSurfaceInsideAnOversizedPanel_KeepsItsScrollBarOnScreen()
    {
        // The panel is arranged over its widest child, which is far wider than the window.
        // A stretched surface would be dragged out with it and take its scrollbar along.
        var pinned = new Border
        {
            Child = Lines(30, width: 8),
            Width = 24,
            Height = 8,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.AddChild(pinned);
        foreach (var child in Lines(20, width: 120).Children)
            panel.AddChild(child);

        var viewer = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 14);

        Assert.Equal(24, pinned.RenderSize.Width);
        Assert.True(pinned.IsVerticalScrollBarShown);

        var bar = pinned.PointToScreen(new Point(pinned.RenderSize.Width - 1, 2));
        Assert.InRange(bar.X, 0, host.Width - 1);
        Assert.IsType<ScrollBar>(host.Window.InputHitTest(bar.X, bar.Y)!.Element);

        host.Click(bar.X, pinned.PointToScreen(new Point(pinned.RenderSize.Width - 1, pinned.RenderSize.Height - 2)).Y);
        Assert.Equal(1, pinned.VerticalOffset);
    }

    [Fact]
    public void PinnedSurfaceInsideAnOversizedPanel_DrawsItsScrollBarWhereItIsClicked()
    {
        var pinned = new Border
        {
            Child = Lines(30, width: 8),
            Width = 24,
            Height = 8,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.AddChild(pinned);
        foreach (var child in Lines(20, width: 120).Children)
            panel.AddChild(child);

        var viewer = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 14);

        var thumbCell = pinned.PointToScreen(new Point(pinned.RenderSize.Width - 1, 2));
        var buffer = host.Render();

        // The thumb has to be drawn in the cell the hit test routes to.
        Assert.Equal('█', buffer.GetPixel(thumbCell.X, thumbCell.Y).Character);
    }

    [Fact]
    public void PinnedListBoxInsideAnOversizedPanel_KeepsItsScrollBarOnScreen()
    {
        var list = new ListBox { Width = 18, Height = 6 };
        for (int i = 0; i < 30; i++)
            list.Items.Add("item" + i);

        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.AddChild(list);
        foreach (var child in Lines(20, width: 120).Children)
            panel.AddChild(child);

        var viewer = new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 14);

        Assert.Equal(18, list.RenderSize.Width);

        var bar = list.PointToScreen(new Point(list.RenderSize.Width - 1, 2));
        Assert.InRange(bar.X, 0, host.Width - 1);
        Assert.IsType<ScrollBar>(host.Window.InputHitTest(bar.X, bar.Y)!.Element);
    }
}
