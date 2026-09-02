using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

/// <summary>
/// A press set the slider's value and nothing tracked the pointer afterwards, so the gesture the
/// control invites -- hold the thumb and sweep -- did nothing at all, and reaching a value meant
/// clicking each position in turn. A drag now follows the pointer under mouse capture, which it
/// has to: a horizontal track is one row tall, so the pointer leaves it almost immediately.
/// </summary>
public class SliderDragTests
{
    /// <summary>A 21-cell track over a range of 100: one cell is 5 units.</summary>
    private static (Slider Slider, ControlTestHost Host) Horizontal(int value = 0)
    {
        var slider = new Slider
        {
            Orientation = Orientation.Horizontal,
            Minimum = 0,
            Maximum = 100,
            Value = value,
            Width = 21,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.AddChild(new TextBlock { Text = "label", Width = 5, Height = 1 });
        panel.AddChild(slider);
        return (slider, new ControlTestHost(panel, 30, 5));
    }

    private static (Slider Slider, ControlTestHost Host) Vertical(int value = 0)
    {
        var slider = new Slider
        {
            Orientation = Orientation.Vertical,
            Minimum = 0,
            Maximum = 100,
            Value = value,
            Height = 21,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        return (slider, new ControlTestHost(slider, 6, 24));
    }

    [Fact]
    public void PressTakesCaptureAndReleaseGivesItBack()
    {
        var (slider, host) = Horizontal();
        var start = slider.PointToScreen(new Point(0, 0));

        host.MouseDown(start.X, start.Y);
        Assert.Same(slider, host.Window.CapturedElement);

        host.MouseUp(start.X, start.Y);
        Assert.Null(host.Window.CapturedElement);
    }

    [Fact]
    public void DragAlongTheTrack_FollowsThePointer()
    {
        var (slider, host) = Horizontal();
        var start = slider.PointToScreen(new Point(0, 0));

        host.MouseDown(start.X, start.Y);
        Assert.Equal(0, slider.Value);

        host.MouseMove(start.X + 5, start.Y);
        Assert.Equal(25, slider.Value);

        host.MouseMove(start.X + 10, start.Y);
        Assert.Equal(50, slider.Value);

        // Dragging back has to come back down, not latch at the high-water mark.
        host.MouseMove(start.X + 2, start.Y);
        Assert.Equal(10, slider.Value);

        host.MouseUp(start.X + 2, start.Y);
        Assert.Equal(10, slider.Value);
    }

    [Fact]
    public void DragPastEitherEnd_ClampsToTheRange()
    {
        var (slider, host) = Horizontal();
        var start = slider.PointToScreen(new Point(0, 0));

        host.MouseDown(start.X, start.Y);

        host.MouseMove(start.X + 400, start.Y);
        Assert.Equal(100, slider.Value);

        host.MouseMove(start.X - 400, start.Y);
        Assert.Equal(0, slider.Value);

        host.MouseUp(start.X - 400, start.Y);
    }

    [Fact]
    public void DragOffTheOneRowTrack_KeepsTracking()
    {
        // The whole point of capture here: a horizontal slider is one row tall, so a real
        // sweep leaves it on the first vertical wobble.
        var (slider, host) = Horizontal();
        var start = slider.PointToScreen(new Point(0, 0));

        host.MouseDown(start.X, start.Y);
        host.MouseMove(start.X + 8, start.Y + 3);

        Assert.Equal(40, slider.Value);

        host.MouseUp(start.X + 8, start.Y + 3);
    }

    [Fact]
    public void MovesAfterRelease_AreIgnored()
    {
        var (slider, host) = Horizontal();
        var start = slider.PointToScreen(new Point(0, 0));

        host.MouseDown(start.X, start.Y);
        host.MouseMove(start.X + 4, start.Y);
        host.MouseUp(start.X + 4, start.Y);
        int afterRelease = slider.Value;

        host.MouseMove(start.X + 16, start.Y);

        Assert.Equal(afterRelease, slider.Value);
    }

    [Fact]
    public void MoveWithNoPressFirst_DoesNothing()
    {
        var (slider, host) = Horizontal(value: 30);
        var start = slider.PointToScreen(new Point(0, 0));

        host.MouseMove(start.X + 16, start.Y);

        Assert.Equal(30, slider.Value);
    }

    [Fact]
    public void VerticalDrag_FollowsThePointerDownTheTrack()
    {
        var (slider, host) = Vertical();
        var start = slider.PointToScreen(new Point(0, 0));

        host.MouseDown(start.X, start.Y);
        host.MouseMove(start.X, start.Y + 10);
        Assert.Equal(50, slider.Value);

        // Sideways movement must not disturb a vertical track.
        host.MouseMove(start.X + 4, start.Y + 10);
        Assert.Equal(50, slider.Value);

        host.MouseUp(start.X + 4, start.Y + 10);
    }

    [Fact]
    public void DraggedValue_MovesTheRenderedThumb()
    {
        var (slider, host) = Horizontal();
        var start = slider.PointToScreen(new Point(0, 0));

        host.MouseDown(start.X, start.Y);
        host.MouseMove(start.X + 10, start.Y);

        var buffer = host.Render();
        Assert.Equal('O', buffer.GetPixel(start.X + 10, start.Y).Character);
        Assert.Equal('-', buffer.GetPixel(start.X, start.Y).Character);

        host.MouseUp(start.X + 10, start.Y);
    }

    [Fact]
    public void DragRaisesValueChangedOnlyWhenTheValueMoves()
    {
        var (slider, host) = Horizontal();
        var start = slider.PointToScreen(new Point(0, 0));
        int changes = 0;
        slider.ValueChanged += (_, _) => changes++;

        host.MouseDown(start.X, start.Y);
        Assert.Equal(0, changes);

        host.MouseMove(start.X + 5, start.Y);
        Assert.Equal(1, changes);

        // Same cell again: same value, so nothing new to report.
        host.MouseMove(start.X + 5, start.Y);
        Assert.Equal(1, changes);

        host.MouseUp(start.X + 5, start.Y);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void DragOnASliderInsideAScrolledSurface_UsesItsVisiblePosition()
    {
        var slider = new Slider
        {
            Orientation = Orientation.Horizontal,
            Minimum = 0,
            Maximum = 100,
            Width = 21,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < 6; i++)
            stack.AddChild(new TextBlock { Text = "row" + i, Width = 6, Height = 1 });
        stack.AddChild(slider);
        for (int i = 0; i < 20; i++)
            stack.AddChild(new TextBlock { Text = "tail" + i, Width = 6, Height = 1 });

        var viewer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);

        viewer.ScrollToVerticalOffset(4);
        var start = slider.PointToScreen(new Point(0, 0));

        host.MouseDown(start.X, start.Y);
        Assert.Same(slider, host.Window.CapturedElement);

        host.MouseMove(start.X + 10, start.Y);
        Assert.Equal(50, slider.Value);

        host.MouseUp(start.X + 10, start.Y);
    }
}
