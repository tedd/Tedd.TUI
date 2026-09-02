using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

/// <summary>
/// Two scroll surfaces stacked one inside the other, both with something left to scroll.
/// Every press has to reach the bar that owns the cell under it and move only that surface,
/// and the inner bar's screen position moves as the outer one scrolls -- so hit testing and
/// drag capture have to translate through the outer offset the same way rendering does.
/// </summary>
public class NestedScrollBarMouseTests
{
    private const int Notch = MouseWheelEventArgs.WheelNotch;

    private static StackPanel Lines(string prefix, int count)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < count; i++)
            panel.AddChild(new TextBlock { Text = prefix + i, Width = 8, Height = 1 });
        return panel;
    }

    /// <summary>
    /// A 30x12 outer viewer over 27 rows of content, one band of which is a 20x6 inner
    /// viewer over 30 rows. Both bars therefore have room to move, and the inner one sits
    /// one column left of the outer one.
    /// </summary>
    private static (ScrollViewer Outer, ScrollViewer Inner, ControlTestHost Host) Nested()
    {
        var inner = new ScrollViewer
        {
            Content = Lines("in", 30),
            Width = 20,
            Height = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.AddChild(new TextBlock { Text = "header", Width = 8, Height = 1 });
        stack.AddChild(inner);
        foreach (var child in Lines("out", 20).Children)
            stack.AddChild(child);

        var outer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        return (outer, inner, new ControlTestHost(outer, 30, 12));
    }

    private static Point InnerBarCell(ScrollViewer inner, int localY) =>
        inner.PointToScreen(new Point(inner.RenderSize.Width - 1, localY));

    /// <summary>How far the surface can scroll, probed through the public offset API.</summary>
    private static int MaxVerticalOffset(ScrollViewer viewer)
    {
        int restore = viewer.VerticalOffset;
        viewer.ScrollToVerticalOffset(int.MaxValue);
        int max = viewer.VerticalOffset;
        viewer.ScrollToVerticalOffset(restore);
        return max;
    }

    [Fact]
    public void BothSurfacesHaveRoomToScroll()
    {
        var (outer, inner, _) = Nested();

        Assert.True(outer.IsVerticalScrollBarShown);
        Assert.True(inner.IsVerticalScrollBarShown);
        Assert.Equal(6, inner.RenderSize.Height);

        // 30 rows in a 6-row viewport, and 27 rows in a 12-row one.
        Assert.Equal(24, MaxVerticalOffset(inner));
        Assert.Equal(15, MaxVerticalOffset(outer));
    }

    [Fact]
    public void ClickOnTheInnerArrow_ScrollsOnlyTheInnerSurface()
    {
        var (outer, inner, host) = Nested();
        var arrow = InnerBarCell(inner, inner.RenderSize.Height - 1);

        Assert.IsType<ScrollBar>(host.Window.InputHitTest(arrow.X, arrow.Y)!.Element);

        host.Click(arrow.X, arrow.Y);

        Assert.Equal(1, inner.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);
    }

    [Fact]
    public void ClickOnTheOuterArrow_ScrollsOnlyTheOuterSurface()
    {
        var (outer, inner, host) = Nested();

        host.Click(outer.RenderSize.Width - 1, outer.RenderSize.Height - 1);

        Assert.Equal(1, outer.VerticalOffset);
        Assert.Equal(0, inner.VerticalOffset);
    }

    [Fact]
    public void AdjacentBars_AreNotConfusedForEachOther()
    {
        var (outer, inner, host) = Nested();

        // The inner bar's column is immediately left of the outer bar's reserved column,
        // on rows the inner surface occupies. One cell apart, two different surfaces.
        var innerCell = InnerBarCell(inner, 2);
        var innerHit = host.Window.InputHitTest(innerCell.X, innerCell.Y)!.Element;
        var outerHit = host.Window.InputHitTest(outer.RenderSize.Width - 1, innerCell.Y)!.Element;

        Assert.NotSame(innerHit, outerHit);
        Assert.Same(inner, innerHit.Parent);
        Assert.Same(outer, outerHit.Parent);
    }

    [Fact]
    public void OuterScrolled_InnerBarKeepsRespondingAtItsNewScreenRow()
    {
        var (outer, inner, host) = Nested();
        outer.ScrollToVerticalOffset(1);

        // The inner surface moved up a row with the rest of the content; its bar has to
        // move with it rather than stay behind at the unscrolled position.
        var arrow = InnerBarCell(inner, inner.RenderSize.Height - 1);
        Assert.Equal(5, arrow.Y);
        Assert.IsType<ScrollBar>(host.Window.InputHitTest(arrow.X, arrow.Y)!.Element);

        host.Click(arrow.X, arrow.Y);

        Assert.Equal(1, inner.VerticalOffset);
        Assert.Equal(1, outer.VerticalOffset);
    }

    [Fact]
    public void OuterScrolledPastTheInnerSurface_LeavesNoPhantomBarBehind()
    {
        var (outer, inner, host) = Nested();

        // Scroll the inner surface entirely above the viewport. Its bar must not answer
        // clicks at the cell it used to occupy -- that row now shows outer content.
        outer.ScrollToVerticalOffset(10);

        var hit = host.Window.InputHitTest(inner.RenderSize.Width - 1, 0)!.Element;
        Assert.False(ReferenceEquals(hit.Parent, inner));

        host.Click(inner.RenderSize.Width - 1, 0);
        Assert.Equal(0, inner.VerticalOffset);
    }

    [Fact]
    public void DragOnTheInnerThumb_SurvivesThePointerCrossingTheOuterBar()
    {
        var (outer, inner, host) = Nested();
        var thumb = InnerBarCell(inner, 1);

        host.MouseDown(thumb.X, thumb.Y);
        var captured = host.Window.CapturedElement;
        Assert.Same(inner, captured!.Parent);

        // Straight through the outer bar's column and out the far side of the window.
        host.MouseMove(outer.RenderSize.Width - 1, thumb.Y + 1);
        host.MouseMove(outer.RenderSize.Width + 20, thumb.Y + 1);

        // Inner bar: 6 cells, 4-cell track, one-cell thumb, 3 cells of slide over a range
        // of 24, so one cell of travel is 8 rows.
        Assert.Equal(8, inner.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);

        host.MouseUp(outer.RenderSize.Width + 20, thumb.Y + 1);
        Assert.Null(host.Window.CapturedElement);
    }

    [Fact]
    public void DragOnTheInnerThumb_MapsFromTheAnchorEvenWhenTheOuterIsScrolled()
    {
        var (outer, inner, host) = Nested();
        outer.ScrollToVerticalOffset(1);
        var thumb = InnerBarCell(inner, 1);

        host.MouseDown(thumb.X, thumb.Y);
        Assert.Same(inner, host.Window.CapturedElement!.Parent);

        host.MouseMove(thumb.X, thumb.Y + 1);
        Assert.Equal(8, inner.VerticalOffset);

        host.MouseMove(thumb.X, thumb.Y);
        Assert.Equal(0, inner.VerticalOffset);
        Assert.Equal(1, outer.VerticalOffset);

        host.MouseUp(thumb.X, thumb.Y);
    }

    [Fact]
    public void DragOnTheOuterThumb_IsNotStolenByTheInnerSurfacePassingUnderThePointer()
    {
        var (outer, inner, host) = Nested();
        int barX = outer.RenderSize.Width - 1;

        // Outer bar: 12 cells, 10-cell track, ViewportSize 12 over a range of 15 gives a
        // 4-cell thumb and 6 cells of slide.
        host.MouseDown(barX, 1);
        host.MouseMove(barX, 3);

        Assert.Equal(5, outer.VerticalOffset);
        Assert.Equal(0, inner.VerticalOffset);

        // Sideways across the inner surface while still captured.
        host.MouseMove(2, 3);
        Assert.Equal(5, outer.VerticalOffset);
        Assert.Equal(0, inner.VerticalOffset);

        host.MouseUp(2, 3);
    }

    [Fact]
    public void WheelOverTheInnerBar_ScrollsInnerUntilItRunsOutThenTheOuter()
    {
        var (outer, inner, host) = Nested();
        var cell = InnerBarCell(inner, 2);

        host.MouseWheel(cell.X, cell.Y, -Notch);
        Assert.Equal(ScrollViewer.WheelScrollLines, inner.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);

        // Run the inner surface to the bottom of its range.
        inner.ScrollToVerticalOffset(24);
        host.MouseWheel(cell.X, cell.Y, -Notch);

        // A bar clamped at its maximum still owns the wheel; handing it up would scroll
        // two surfaces from one gesture.
        Assert.Equal(24, inner.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);
    }

    [Fact]
    public void WheelOverAnInnerBarWithNothingToScroll_ReachesTheOuterSurface()
    {
        var inner = new ScrollViewer
        {
            Content = new TextBlock { Text = "short", Width = 8, Height = 1 },
            Width = 20,
            Height = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.AddChild(inner);
        foreach (var child in Lines("out", 20).Children)
            stack.AddChild(child);
        var outer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(outer, 30, 12);

        var cell = inner.PointToScreen(new Point(inner.RenderSize.Width - 1, 2));
        host.MouseWheel(cell.X, cell.Y, -Notch);

        Assert.Equal(0, inner.VerticalOffset);
        Assert.Equal(ScrollViewer.WheelScrollLines, outer.VerticalOffset);
    }

    [Fact]
    public void ThreeSurfacesDeep_EachBarMovesOnlyItsOwn()
    {
        var innermost = new ScrollViewer
        {
            Content = Lines("deep", 30),
            Width = 12,
            Height = 4,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var middleStack = new StackPanel { Orientation = Orientation.Vertical };
        middleStack.AddChild(innermost);
        foreach (var child in Lines("mid", 12).Children)
            middleStack.AddChild(child);
        var middle = new ScrollViewer
        {
            Content = middleStack,
            Width = 22,
            Height = 8,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var outerStack = new StackPanel { Orientation = Orientation.Vertical };
        outerStack.AddChild(middle);
        foreach (var child in Lines("out", 20).Children)
            outerStack.AddChild(child);
        var outer = new ScrollViewer
        {
            Content = outerStack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(outer, 30, 14);

        var deepArrow = innermost.PointToScreen(
            new Point(innermost.RenderSize.Width - 1, innermost.RenderSize.Height - 1));
        host.Click(deepArrow.X, deepArrow.Y);
        Assert.Equal(1, innermost.VerticalOffset);
        Assert.Equal(0, middle.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);

        var midArrow = middle.PointToScreen(
            new Point(middle.RenderSize.Width - 1, middle.RenderSize.Height - 1));
        host.Click(midArrow.X, midArrow.Y);
        Assert.Equal(1, innermost.VerticalOffset);
        Assert.Equal(1, middle.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);

        host.Click(outer.RenderSize.Width - 1, outer.RenderSize.Height - 1);
        Assert.Equal(1, innermost.VerticalOffset);
        Assert.Equal(1, middle.VerticalOffset);
        Assert.Equal(1, outer.VerticalOffset);
    }

    [Fact]
    public void NestedBorder_OverlayBarScrollsWhileTheOuterViewerStaysPut()
    {
        var border = new Border
        {
            Child = Lines("code", 30),
            Width = 24,
            Height = 8,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.AddChild(border);
        foreach (var child in Lines("out", 20).Children)
            stack.AddChild(child);
        var outer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(outer, 30, 12);

        Assert.True(border.IsVerticalScrollBarShown);

        // The nested border's bar rides its own right border line, between its corners.
        var arrow = border.PointToScreen(new Point(border.RenderSize.Width - 1, border.RenderSize.Height - 2));
        Assert.IsType<ScrollBar>(host.Window.InputHitTest(arrow.X, arrow.Y)!.Element);

        host.Click(arrow.X, arrow.Y);
        Assert.Equal(1, border.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);
    }

    [Fact]
    public void NestedListBox_InternalBarScrollsWhileTheOuterViewerStaysPut()
    {
        var list = new ListBox { Width = 20, Height = 6 };
        for (int i = 0; i < 30; i++)
            list.Items.Add("item" + i);
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.AddChild(list);
        foreach (var child in Lines("out", 20).Children)
            stack.AddChild(child);
        var outer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(outer, 30, 12);

        var bar = list.PointToScreen(new Point(list.RenderSize.Width - 1, 2));
        var hit = host.Window.InputHitTest(bar.X, bar.Y);
        Assert.IsType<ScrollBar>(hit!.Element);
        Assert.Same(list, hit.Element.Parent);

        host.Click(bar.X, bar.Y);
        Assert.Equal(0, outer.VerticalOffset);
    }
}
