using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

/// <summary>
/// Pins down every region of a <see cref="ScrollBar"/> a pointer can land on: the two arrow
/// cells, the track above and below the thumb, and the thumb itself. Each region has its own
/// step size, and the thumb hit region has to be derived from the same geometry the renderer
/// uses -- otherwise a press that visibly lands on the thumb pages instead of dragging.
/// </summary>
public class ScrollBarMouseTests
{
    private const int Notch = MouseWheelEventArgs.WheelNotch;

    /// <summary>
    /// A bar with a one-cell thumb: height 12 leaves a 10-cell inner track, and
    /// ViewportSize 10 against a range of 100 rounds the thumb down to a single cell,
    /// leaving 9 cells of slide.
    /// </summary>
    private static ScrollBar MakeVertical(int value = 0, int height = 12) => new()
    {
        Orientation = Orientation.Vertical,
        Minimum = 0,
        Maximum = 100,
        Value = value,
        ViewportSize = 10,
        SmallChange = 1,
        LargeChange = 20,
        Width = 1,
        Height = height
    };

    private static ScrollBar MakeHorizontal(int value = 0, int width = 12) => new()
    {
        Orientation = Orientation.Horizontal,
        Minimum = 0,
        Maximum = 100,
        Value = value,
        ViewportSize = 10,
        SmallChange = 1,
        LargeChange = 20,
        Width = width,
        Height = 1
    };

    /// <summary>
    /// Hosts a bar at an offset, with room to spare so nothing else can claim a click and
    /// so element-local coordinates never coincide with window coordinates.
    /// </summary>
    private static ControlTestHost Host(ScrollBar bar)
    {
        var canvas = new Canvas();
        Canvas.SetLeft(bar, 2);
        Canvas.SetTop(bar, 1);
        canvas.AddChild(bar);
        return new ControlTestHost(canvas, bar.Width + 6, bar.Height + 4);
    }

    [Fact]
    public void ClickUpArrow_StepsTowardMinimumBySmallChange()
    {
        var bar = MakeVertical(value: 50);
        var host = Host(bar);

        host.Click(bar, 0, 0);

        Assert.Equal(49, bar.Value);
    }

    [Fact]
    public void ClickDownArrow_StepsTowardMaximumBySmallChange()
    {
        var bar = MakeVertical(value: 50);
        var host = Host(bar);

        host.Click(bar, 0, bar.RenderSize.Height - 1);

        Assert.Equal(51, bar.Value);
    }

    [Fact]
    public void ClickArrowAtTheEndOfTheRange_ClampsInsteadOfOvershooting()
    {
        var bar = MakeVertical(value: 0);
        var host = Host(bar);

        host.Click(bar, 0, 0);
        Assert.Equal(0, bar.Value);

        bar.Value = bar.Maximum;
        host.Click(bar, 0, bar.RenderSize.Height - 1);
        Assert.Equal(100, bar.Value);
    }

    [Fact]
    public void ClickTrackAboveTheThumb_PagesTowardMinimum()
    {
        // Value 50 of 100 over 9 cells of slide puts the thumb on track cell 4, so local
        // Y=5. Anything above that is the "page up" region.
        var bar = MakeVertical(value: 50);
        var host = Host(bar);

        host.Click(bar, 0, 2);

        Assert.Equal(30, bar.Value);
    }

    [Fact]
    public void ClickTrackBelowTheThumb_PagesTowardMaximum()
    {
        var bar = MakeVertical(value: 50);
        var host = Host(bar);

        host.Click(bar, 0, 9);

        Assert.Equal(70, bar.Value);
    }

    [Fact]
    public void RepeatedTrackClicks_WalkOnePageAtATimeAndStopAtTheEnd()
    {
        var bar = MakeVertical(value: 0);
        var host = Host(bar);

        // Each click lands below the thumb, which then moves down under the pointer.
        for (int i = 0; i < 10; i++)
            host.Click(bar, 0, bar.RenderSize.Height - 2);

        Assert.Equal(100, bar.Value);
    }

    [Fact]
    public void ClickOnTheThumb_StartsADragAndLeavesTheValueAlone()
    {
        var bar = MakeVertical(value: 50);
        var host = Host(bar);
        var thumb = bar.PointToScreen(new Point(0, 5));

        host.MouseDown(thumb.X, thumb.Y);

        Assert.Equal(50, bar.Value);
        Assert.Same(bar, host.Window.CapturedElement);

        host.MouseUp(thumb.X, thumb.Y);
        Assert.Null(host.Window.CapturedElement);
    }

    [Fact]
    public void ClickInsideAThumbThatSpansMostOfTheTrack_NeverPages()
    {
        // Range 10 against ViewportSize 90 gives a 9-cell thumb on a 10-cell track: every
        // track cell except the last belongs to the thumb, so no press may page.
        var bar = new ScrollBar
        {
            Orientation = Orientation.Vertical,
            Minimum = 0,
            Maximum = 10,
            Value = 0,
            ViewportSize = 90,
            LargeChange = 5,
            Width = 1,
            Height = 12
        };
        var host = Host(bar);

        for (int y = 1; y <= 9; y++)
        {
            host.MouseDown(bar.PointToScreen(new Point(0, y)).X, bar.PointToScreen(new Point(0, y)).Y);
            Assert.Same(bar, host.Window.CapturedElement);
            Assert.Equal(0, bar.Value);
            host.MouseUp(bar.PointToScreen(new Point(0, y)).X, bar.PointToScreen(new Point(0, y)).Y);
        }
    }

    [Fact]
    public void DragThumbDown_ScalesTheMoveByTheRangePerTrackCell()
    {
        // 9 cells of slide over a range of 100: one cell of thumb travel is ~11 units.
        var bar = MakeVertical(value: 0);
        var host = Host(bar);
        var thumb = bar.PointToScreen(new Point(0, 1));

        host.MouseDown(thumb.X, thumb.Y);
        host.MouseMove(thumb.X, thumb.Y + 1);

        Assert.Equal(11, bar.Value);
    }

    [Fact]
    public void DragThumbBackToTheAnchor_RestoresTheStartingValue()
    {
        var bar = MakeVertical(value: 33);
        var host = Host(bar);
        // Value 33 puts the thumb on track cell 2 (9 * 33 / 100), so local Y=3.
        var thumb = bar.PointToScreen(new Point(0, 3));

        host.MouseDown(thumb.X, thumb.Y);
        host.MouseMove(thumb.X, thumb.Y + 3);
        Assert.NotEqual(33, bar.Value);

        host.MouseMove(thumb.X, thumb.Y);

        // The drag maps absolute pointer distance from the anchor, so returning to the
        // press point has to return the value too -- an additive mapping would drift.
        Assert.Equal(33, bar.Value);
    }

    [Fact]
    public void DragThumbPastTheTrack_ClampsToTheRangeAndComesBack()
    {
        var bar = MakeVertical(value: 0);
        var host = Host(bar);
        var thumb = bar.PointToScreen(new Point(0, 1));

        host.MouseDown(thumb.X, thumb.Y);
        host.MouseMove(thumb.X, thumb.Y + 400);
        Assert.Equal(100, bar.Value);

        // Dragging back must resume from the anchor mapping rather than from the clamp.
        host.MouseMove(thumb.X, thumb.Y + 1);
        Assert.Equal(11, bar.Value);

        host.MouseMove(thumb.X, thumb.Y - 400);
        Assert.Equal(0, bar.Value);
    }

    [Fact]
    public void DragVerticalThumb_IgnoresHorizontalPointerMovement()
    {
        var bar = MakeVertical(value: 50);
        var host = Host(bar);
        var thumb = bar.PointToScreen(new Point(0, 5));

        host.MouseDown(thumb.X, thumb.Y);
        host.MouseMove(thumb.X + 40, thumb.Y);

        Assert.Equal(50, bar.Value);
    }

    [Fact]
    public void DragHorizontalThumb_IgnoresVerticalPointerMovement()
    {
        var bar = MakeHorizontal(value: 50);
        var host = Host(bar);
        var thumb = bar.PointToScreen(new Point(5, 0));

        host.MouseDown(thumb.X, thumb.Y);
        host.MouseMove(thumb.X, thumb.Y + 40);
        Assert.Equal(50, bar.Value);

        host.MouseMove(thumb.X + 1, thumb.Y + 40);
        Assert.Equal(61, bar.Value);
    }

    [Fact]
    public void HorizontalBar_ArrowsAndTrackUseTheXAxis()
    {
        var bar = MakeHorizontal(value: 50);
        var host = Host(bar);

        host.Click(bar, 0, 0);
        Assert.Equal(49, bar.Value);

        host.Click(bar, bar.RenderSize.Width - 1, 0);
        Assert.Equal(50, bar.Value);

        host.Click(bar, 2, 0);
        Assert.Equal(30, bar.Value);

        host.Click(bar, 9, 0);
        Assert.Equal(50, bar.Value);
    }

    [Fact]
    public void DragReleasedOutsideTheBar_StopsTrackingFurtherMovement()
    {
        var bar = MakeVertical(value: 0);
        var host = Host(bar);
        var thumb = bar.PointToScreen(new Point(0, 1));

        host.MouseDown(thumb.X, thumb.Y);
        host.MouseMove(thumb.X + 12, thumb.Y + 2);
        int atRelease = bar.Value;
        Assert.Equal(22, atRelease);

        host.MouseUp(thumb.X + 12, thumb.Y + 2);
        Assert.Null(host.Window.CapturedElement);

        host.MouseMove(thumb.X, thumb.Y + 6);
        Assert.Equal(atRelease, bar.Value);
    }

    [Fact]
    public void TwoCellBar_IsAllArrowsAndNeverPages()
    {
        // No inner track exists, so both cells have to remain arrows rather than
        // falling into the track branch and paging by LargeChange.
        var bar = MakeVertical(value: 50, height: 2);
        var host = Host(bar);

        host.Click(bar, 0, 0);
        Assert.Equal(49, bar.Value);

        host.Click(bar, 0, 1);
        Assert.Equal(50, bar.Value);
        Assert.Null(host.Window.CapturedElement);
    }

    [Fact]
    public void ThreeCellBar_HasASingleTrackCellThatOnlyEverHoldsTheThumb()
    {
        var bar = MakeVertical(value: 50, height: 3);
        var host = Host(bar);

        host.MouseDown(bar.PointToScreen(new Point(0, 1)).X, bar.PointToScreen(new Point(0, 1)).Y);

        Assert.Same(bar, host.Window.CapturedElement);
        Assert.Equal(50, bar.Value);

        // One cell of track means no slide at all, so a drag cannot move the value.
        host.MouseMove(bar.PointToScreen(new Point(0, 1)).X, bar.PointToScreen(new Point(0, 1)).Y + 5);
        Assert.Equal(50, bar.Value);
        host.MouseUp(bar.PointToScreen(new Point(0, 1)).X, bar.PointToScreen(new Point(0, 1)).Y + 5);
    }

    [Fact]
    public void EmptyRange_SwallowsClicksWithoutMovingOrDrifting()
    {
        var bar = new ScrollBar
        {
            Orientation = Orientation.Vertical,
            Minimum = 0,
            Maximum = 0,
            Value = 0,
            ViewportSize = 10,
            LargeChange = 20,
            Width = 1,
            Height = 12
        };
        var host = Host(bar);

        host.Click(bar, 0, 0);
        host.Click(bar, 0, 5);
        host.Click(bar, 0, bar.RenderSize.Height - 1);

        Assert.Equal(0, bar.Value);
    }

    [Fact]
    public void Wheel_StepsWheelScrollLinesPerNotch()
    {
        var bar = MakeVertical(value: 50);
        var host = Host(bar);
        var center = bar.PointToScreen(new Point(0, 5));

        host.MouseWheel(center.X, center.Y, -Notch);
        Assert.Equal(50 + ScrollViewer.WheelScrollLines, bar.Value);

        host.MouseWheel(center.X, center.Y, Notch);
        Assert.Equal(50, bar.Value);
    }

    [Fact]
    public void Wheel_AccumulatesSubNotchDeltasFromTrackpads()
    {
        var bar = MakeVertical(value: 50);
        var host = Host(bar);
        var center = bar.PointToScreen(new Point(0, 5));

        // Four quarter-notches make one notch; nothing may move before the fourth.
        for (int i = 0; i < 3; i++)
        {
            host.MouseWheel(center.X, center.Y, -Notch / 4);
            Assert.Equal(50, bar.Value);
        }

        host.MouseWheel(center.X, center.Y, -Notch / 4);
        Assert.Equal(50 + ScrollViewer.WheelScrollLines, bar.Value);
    }

    [Fact]
    public void Wheel_OverABarWithNothingToScroll_BubblesToTheAncestor()
    {
        var bar = new ScrollBar
        {
            Orientation = Orientation.Vertical,
            Minimum = 0,
            Maximum = 0,
            Width = 1,
            Height = 12
        };
        var host = Host(bar);
        int ancestorNotches = 0;
        host.Window.AddHandler(
            UIElement.MouseWheelEvent,
            new RoutedEventHandler((_, e) => ancestorNotches += ((MouseWheelEventArgs)e).Delta / Notch));

        var center = bar.PointToScreen(new Point(0, 5));
        host.MouseWheel(center.X, center.Y, -Notch);

        Assert.Equal(-1, ancestorNotches);
    }

    [Fact]
    public void ValueChanged_FiresOnlyWhenAGestureActuallyMovesTheValue()
    {
        var bar = MakeVertical(value: 0);
        var host = Host(bar);
        int changes = 0;
        bar.ValueChanged += (_, _) => changes++;

        // Already at the minimum: the up arrow has nothing to report.
        host.Click(bar, 0, 0);
        Assert.Equal(0, changes);

        var thumb = bar.PointToScreen(new Point(0, 1));
        host.MouseDown(thumb.X, thumb.Y);
        Assert.Equal(0, changes);

        host.MouseMove(thumb.X, thumb.Y + 1);
        Assert.Equal(1, changes);

        // Same position again: no new value, so no new notification.
        host.MouseMove(thumb.X, thumb.Y + 1);
        Assert.Equal(1, changes);

        host.MouseUp(thumb.X, thumb.Y + 1);
        Assert.Equal(1, changes);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(50, 5)]
    [InlineData(100, 10)]
    public void RenderedThumbPosition_MatchesTheCellThatStartsADrag(int value, int expectedThumbY)
    {
        var bar = MakeVertical(value: value);
        var host = Host(bar);

        var buffer = host.Render();
        var thumb = bar.PointToScreen(new Point(0, expectedThumbY));
        Assert.Equal(bar.ThumbChar, buffer.GetPixel(thumb.X, thumb.Y).Character);

        // The drawn thumb and the draggable thumb must be the same cell.
        host.MouseDown(thumb.X, thumb.Y);
        Assert.Same(bar, host.Window.CapturedElement);
        Assert.Equal(value, bar.Value);
        host.MouseUp(thumb.X, thumb.Y);
    }
}
