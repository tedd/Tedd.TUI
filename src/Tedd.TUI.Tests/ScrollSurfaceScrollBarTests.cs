using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

/// <summary>
/// A scroll surface's own scrollbar is the primary way to scroll it with a pointer, so a
/// press on it has to reach the bar (not the content behind or beside it), move the offset
/// by the region's step, and show up in the next frame. <see cref="ScrollViewer"/> reserves
/// a row/column for its bars while <see cref="Border"/> rides them on the border line, so
/// both layouts are covered here.
/// </summary>
public class ScrollSurfaceScrollBarTests
{
    private const int Notch = MouseWheelEventArgs.WheelNotch;

    private static StackPanel Lines(int count, int width = 8)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < count; i++)
            panel.AddChild(new TextBlock { Text = "line" + i, Width = width, Height = 1 });
        return panel;
    }

    /// <summary>
    /// A 30x12 viewer over 40 rows: a 12-cell bar (10-cell track) with a 3-cell thumb and
    /// 7 cells of slide over a range of 28.
    /// </summary>
    private static (ScrollViewer Viewer, ControlTestHost Host) TallViewer()
    {
        var viewer = new ScrollViewer
        {
            Content = Lines(40),
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        return (viewer, new ControlTestHost(viewer, 30, 12));
    }

    private static ScrollBar VerticalBarOf(ScrollViewer viewer, ControlTestHost host)
    {
        var hit = host.Window.InputHitTest(viewer.RenderSize.Width - 1, 5);
        return Assert.IsType<ScrollBar>(hit!.Element);
    }

    [Fact]
    public void Viewer_ClickOnItsDownArrow_ScrollsOneLine()
    {
        var (viewer, host) = TallViewer();

        host.Click(29, 11);

        Assert.Equal(1, viewer.VerticalOffset);
    }

    [Fact]
    public void Viewer_ClickOnItsUpArrowAtTheTop_StaysPut()
    {
        var (viewer, host) = TallViewer();

        host.Click(29, 0);

        Assert.Equal(0, viewer.VerticalOffset);
    }

    [Fact]
    public void Viewer_ClickBelowTheThumb_PagesAndTheThumbFollowsThePointer()
    {
        var (viewer, host) = TallViewer();

        // Thumb spans rows 1..3 at offset 0, so row 6 is the page-down region.
        host.Click(29, 6);
        Assert.Equal(10, viewer.VerticalOffset);

        // Offset 10 puts the thumb on track cell 2 (7 * 10 / 28), rows 3..5. Row 4 was
        // track a moment ago and is thumb now, so it has to drag rather than page again.
        host.MouseDown(29, 4);
        Assert.Same(VerticalBarOf(viewer, host), host.Window.CapturedElement);
        Assert.Equal(10, viewer.VerticalOffset);
        host.MouseUp(29, 4);

        // Row 6 is still below the thumb, so it keeps paging.
        host.Click(29, 6);
        Assert.Equal(20, viewer.VerticalOffset);
    }

    [Fact]
    public void Viewer_DragOnItsThumb_ScrollsTheContentAndRedraws()
    {
        var (viewer, host) = TallViewer();

        Assert.Contains("line0", VirtualBufferAssertions.GetText(host.Render()));

        host.MouseDown(29, 2);
        Assert.Same(VerticalBarOf(viewer, host), host.Window.CapturedElement);

        // Two cells of thumb travel over 7 cells of slide across a range of 28 = 8 rows.
        host.MouseMove(29, 4);
        Assert.Equal(8, viewer.VerticalOffset);

        var text = VirtualBufferAssertions.GetText(host.Render());
        Assert.DoesNotContain("line0 ", text);
        Assert.Contains("line8", text);

        host.MouseUp(29, 4);
        Assert.Null(host.Window.CapturedElement);
    }

    [Fact]
    public void Viewer_DragOnItsThumbBeyondTheTrack_StopsAtTheLastPage()
    {
        var (viewer, host) = TallViewer();

        host.MouseDown(29, 2);
        host.MouseMove(29, 200);

        // Extent 40 less a 12-row viewport: the last row must be the bottom of the frame.
        Assert.Equal(28, viewer.VerticalOffset);

        var text = VirtualBufferAssertions.GetText(host.Render());
        Assert.Contains("line39", text);

        host.MouseUp(29, 200);
    }

    [Fact]
    public void Viewer_DragOnItsThumbLeavesTheContentUntouchedUntilTheThumbMoves()
    {
        var (viewer, host) = TallViewer();
        var before = VirtualBufferAssertions.GetText(host.Render());

        host.MouseDown(29, 1);
        host.MouseMove(29, 1);

        Assert.Equal(0, viewer.VerticalOffset);
        Assert.Equal(before, VirtualBufferAssertions.GetText(host.Render()));

        host.MouseUp(29, 1);
    }

    [Fact]
    public void Viewer_WheelOverItsOwnScrollBar_ScrollsTheContent()
    {
        var (viewer, host) = TallViewer();

        host.MouseWheel(29, 5, -Notch);

        Assert.Equal(ScrollViewer.WheelScrollLines, viewer.VerticalOffset);
    }

    [Fact]
    public void Viewer_HorizontalBar_ArrowsAndTrackScrollAlongX()
    {
        var viewer = new ScrollViewer
        {
            Content = new TextBlock { Text = new string('x', 90), Width = 90, Height = 1 },
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 6);

        // The bar spans the full width on the last row; its right arrow is the last cell.
        host.Click(29, 5);
        Assert.Equal(1, viewer.HorizontalOffset);

        host.Click(0, 5);
        Assert.Equal(0, viewer.HorizontalOffset);

        host.Click(20, 5);
        Assert.Equal(10, viewer.HorizontalOffset);
    }

    [Fact]
    public void Viewer_WithBothBars_LeavesTheCornerCellInert()
    {
        var viewer = new ScrollViewer
        {
            Content = Lines(40, width: 90),
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);

        Assert.True(viewer.IsVerticalScrollBarShown);
        Assert.True(viewer.IsHorizontalScrollBarShown);

        // The vertical bar stops above the last row and the horizontal bar stops left of
        // the last column, so the corner belongs to neither and must not scroll anything.
        Assert.Same(viewer, host.Window.InputHitTest(29, 11)!.Element);

        host.Click(29, 11);
        Assert.Equal(0, viewer.VerticalOffset);
        Assert.Equal(0, viewer.HorizontalOffset);
    }

    [Fact]
    public void Viewer_WithBothBars_EachBarOnlyMovesItsOwnAxis()
    {
        var viewer = new ScrollViewer
        {
            Content = Lines(40, width: 90),
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);

        // Vertical bar: last column, one row short of the bottom.
        host.Click(29, 10);
        Assert.Equal(1, viewer.VerticalOffset);
        Assert.Equal(0, viewer.HorizontalOffset);

        // Horizontal bar: last row, one column short of the right edge.
        host.Click(28, 11);
        Assert.Equal(1, viewer.VerticalOffset);
        Assert.Equal(1, viewer.HorizontalOffset);
    }

    [Fact]
    public void Viewer_ReservedScrollBarColumn_NeverForwardsClicksToContent()
    {
        var buttons = new StackPanel { Orientation = Orientation.Vertical };
        var clicks = 0;
        for (int i = 0; i < 40; i++)
        {
            // Full-width buttons so the content genuinely reaches under the reserved column.
            var button = new Button { Content = "b" + i, BoxStyle = BoxStyle.None, Width = 30 };
            button.Click += (_, _) => clicks++;
            buttons.AddChild(button);
        }
        var viewer = new ScrollViewer
        {
            Content = buttons,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);

        for (int y = 0; y < 12; y++)
            host.Click(29, y);

        Assert.Equal(0, clicks);
    }

    [Fact]
    public void Border_OverlayScrollBar_ScrollsFromTheBorderLine()
    {
        var border = new Border
        {
            Child = Lines(40),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var host = new ControlTestHost(border, 30, 12);

        Assert.True(border.IsVerticalScrollBarShown);

        // The bar rides the right border line between the corners: row 1 is its up arrow
        // and row 10 its down arrow.
        Assert.IsType<ScrollBar>(host.Window.InputHitTest(29, 5)!.Element);

        host.Click(29, 10);
        Assert.Equal(1, border.VerticalOffset);

        host.Click(29, 1);
        Assert.Equal(0, border.VerticalOffset);
    }

    [Fact]
    public void Border_OverlayScrollBar_CornersStayWithTheFrame()
    {
        var border = new Border
        {
            Child = Lines(40),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var host = new ControlTestHost(border, 30, 12);

        Assert.Same(border, host.Window.InputHitTest(29, 0)!.Element);
        Assert.Same(border, host.Window.InputHitTest(29, 11)!.Element);

        host.Click(29, 0);
        host.Click(29, 11);
        Assert.Equal(0, border.VerticalOffset);
    }

    [Fact]
    public void Border_DragOnItsOverlayThumb_ScrollsTheContent()
    {
        var border = new Border
        {
            Child = Lines(40),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var host = new ControlTestHost(border, 30, 12);

        // Frame 12 less border and padding leaves an 8-row viewport over 40 rows, so the
        // range is 32. The bar rides the 10 cells between the corners, leaving an 8-cell
        // track with a one-cell thumb and 7 cells of slide: 32/7 units per cell.
        host.MouseDown(29, 2);
        Assert.IsType<ScrollBar>(host.Window.CapturedElement);

        host.MouseMove(29, 4);
        Assert.Equal(9, border.VerticalOffset);

        var text = VirtualBufferAssertions.GetText(host.Render());
        Assert.Contains("line9", text);
        Assert.DoesNotContain("line0 ", text);

        host.MouseUp(29, 4);
        Assert.Null(host.Window.CapturedElement);
    }

    [Fact]
    public void Border_ScrollBarMargins_ShortenTheTrackAndMoveTheArrows()
    {
        var border = new Border
        {
            Child = Lines(40),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarMarginTop = 2,
            VerticalScrollBarMarginBottom = 1
        };
        var host = new ControlTestHost(border, 30, 12);

        // Reserved rows above and below the track belong to the frame, not the bar.
        Assert.Same(border, host.Window.InputHitTest(29, 1)!.Element);
        Assert.Same(border, host.Window.InputHitTest(29, 2)!.Element);
        Assert.Same(border, host.Window.InputHitTest(29, 10)!.Element);

        Assert.IsType<ScrollBar>(host.Window.InputHitTest(29, 3)!.Element);
        Assert.IsType<ScrollBar>(host.Window.InputHitTest(29, 9)!.Element);

        // Row 9 is the shortened bar's last cell, so it is the down arrow now.
        host.Click(29, 9);
        Assert.Equal(1, border.VerticalOffset);
    }

    [Fact]
    public void Border_AutoBarDisappearsOnceTheContentFits_AndTheLineTakesTheClick()
    {
        var content = Lines(40);
        var border = new Border
        {
            Child = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var host = new ControlTestHost(border, 30, 12);
        Assert.True(border.IsVerticalScrollBarShown);

        content.Children.Clear();
        content.AddChild(new TextBlock { Text = "only", Width = 8, Height = 1 });
        host.Window.Measure(new Size(30, 12));
        host.Window.Arrange(new Rect(0, 0, 30, 12));

        Assert.False(border.IsVerticalScrollBarShown);
        Assert.Same(border, host.Window.InputHitTest(29, 5)!.Element);
        Assert.Equal('│', host.Render().GetPixel(29, 5).Character);
    }

    [Fact]
    public void DialogBox_OverlayScrollBar_ScrollsWithoutLeakingToTheBackground()
    {
        var dialog = new DialogBox { Title = "T", Width = 30, Height = 12, Content = Lines(40) };
        var background = new Button { Content = "behind" };
        var backgroundClicks = 0;
        background.Click += (_, _) => backgroundClicks++;
        var host = new ControlTestHost(background, 60, 24);
        host.Window.PushOverlay(dialog);
        dialog.Show();

        Assert.True(dialog.IsVerticalScrollBarShown);

        int barX = dialog.RenderSize.X + dialog.RenderSize.Width - 1;
        int downArrowY = dialog.RenderSize.Y + dialog.RenderSize.Height - 2;

        host.Click(barX, downArrowY);

        Assert.Equal(1, dialog.VerticalOffset);
        Assert.Equal(0, backgroundClicks);
    }
}
