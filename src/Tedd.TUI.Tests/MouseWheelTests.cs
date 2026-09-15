using System;
using Tedd.TUI;
using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

public class MouseWheelTests
{
    private const int Notch = MouseWheelEventArgs.WheelNotch;

    [Fact]
    public void WheelOverScrollBar_ScrollsBySmallChangeTimesWheelLines()
    {
        var scrollBar = new ScrollBar
        {
            Orientation = Orientation.Vertical,
            Minimum = 0,
            Maximum = 100,
            Value = 50,
            SmallChange = 1,
            Height = 10,
            Width = 1
        };
        var host = new ControlTestHost(new Border { Child = scrollBar }, 5, 14);
        var pos = scrollBar.PointToScreen(new Point(0, 4));

        // Wheel down (negative delta) scrolls toward Maximum, one notch = 3 small changes.
        var args = host.MouseWheel(pos.X, pos.Y, -Notch);
        Assert.True(args.Handled);
        Assert.Equal(53, scrollBar.Value);

        host.MouseWheel(pos.X, pos.Y, Notch);
        Assert.Equal(50, scrollBar.Value);

        // Value stays clamped at the range edges.
        scrollBar.Value = 99;
        host.MouseWheel(pos.X, pos.Y, -Notch);
        Assert.Equal(100, scrollBar.Value);
        host.MouseWheel(pos.X, pos.Y, -Notch);
        Assert.Equal(100, scrollBar.Value);
    }

    [Fact]
    public void WheelOverScrollViewer_ScrollsContentAndScrollBarAlike()
    {
        var stack = new StackPanel();
        for (int i = 0; i < 30; i++)
            stack.AddChild(new TextBlock { Text = $"Line {i}" });
        var sv = new ScrollViewer { Content = stack };
        var host = new ControlTestHost(sv, 20, 8);

        Assert.Equal(0, sv.VerticalOffset);

        // Over the content area.
        host.MouseWheel(5, 4, -Notch);
        Assert.Equal(3, sv.VerticalOffset);

        host.MouseWheel(5, 4, -Notch);
        Assert.Equal(6, sv.VerticalOffset);

        host.MouseWheel(5, 4, Notch);
        Assert.Equal(3, sv.VerticalOffset);

        // Over the vertical scrollbar column (last column) the bar handles the wheel
        // itself; the viewer's offset follows its value.
        host.MouseWheel(19, 4, -Notch);
        Assert.Equal(6, sv.VerticalOffset);
    }

    [Fact]
    public void Wheel_PartialDeltas_AccumulateIntoWholeNotches()
    {
        var stack = new StackPanel();
        for (int i = 0; i < 30; i++)
            stack.AddChild(new TextBlock { Text = $"Line {i}" });
        var sv = new ScrollViewer { Content = stack };
        var host = new ControlTestHost(sv, 20, 8);

        // Trackpads report fractions of a notch; nothing moves until a full notch
        // has accumulated, but the partial events are still consumed (handled).
        var first = host.MouseWheel(5, 4, -40);
        Assert.True(first.Handled);
        Assert.Equal(0, sv.VerticalOffset);

        host.MouseWheel(5, 4, -40);
        Assert.Equal(0, sv.VerticalOffset);

        host.MouseWheel(5, 4, -40);
        Assert.Equal(3, sv.VerticalOffset);
    }

    [Fact]
    public void Wheel_NestedViewerWithoutOverflow_BubblesToOuterViewer()
    {
        var innerStack = new StackPanel();
        innerStack.AddChild(new TextBlock { Text = "inner 1" });
        innerStack.AddChild(new TextBlock { Text = "inner 2" });
        var inner = new ScrollViewer { Content = innerStack, Height = 4 };

        var outerStack = new StackPanel();
        outerStack.AddChild(new TextBlock { Text = "Top" });
        outerStack.AddChild(inner);
        for (int i = 0; i < 20; i++)
            outerStack.AddChild(new TextBlock { Text = $"Row {i}" });
        var outer = new ScrollViewer { Content = outerStack };
        var host = new ControlTestHost(outer, 20, 8);

        // The inner viewer has nothing to scroll, so the wheel bubbles to the outer one.
        host.MouseWheel(3, 2, -Notch);
        Assert.Equal(0, inner.VerticalOffset);
        Assert.Equal(3, outer.VerticalOffset);
    }

    [Fact]
    public void Wheel_NestedViewerWithOverflow_IsHandledByInnerViewer()
    {
        var innerStack = new StackPanel();
        for (int i = 0; i < 10; i++)
            innerStack.AddChild(new TextBlock { Text = $"inner {i}" });
        var inner = new ScrollViewer { Content = innerStack, Height = 4 };

        var outerStack = new StackPanel();
        outerStack.AddChild(new TextBlock { Text = "Top" });
        outerStack.AddChild(inner);
        for (int i = 0; i < 20; i++)
            outerStack.AddChild(new TextBlock { Text = $"Row {i}" });
        var outer = new ScrollViewer { Content = outerStack };
        var host = new ControlTestHost(outer, 20, 8);

        host.MouseWheel(3, 2, -Notch);
        Assert.Equal(3, inner.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);
    }

    [Fact]
    public void WheelOverListBoxItems_ScrollsWithoutChangingSelection()
    {
        var listBox = new ListBox { Width = 10, Height = 4 };
        for (int i = 0; i < 10; i++)
            listBox.Items.Add($"Item{i}");
        listBox.SelectedIndex = 0;
        // Border frame + 4 content rows so the ListBox is arranged at exactly Height=4
        // (a taller host would stretch it and show more items than the scroll math uses).
        var host = new ControlTestHost(new Border { Child = listBox, Padding = new Thickness(0) }, 14, 6);

        var text = VirtualBufferAssertions.GetText(host.Render());
        Assert.Contains("Item0", text);
        Assert.DoesNotContain("Item4", text);

        var pos = listBox.PointToScreen(new Point(2, 1));
        host.MouseWheel(pos.X, pos.Y, -Notch);

        text = VirtualBufferAssertions.GetText(host.Render());
        Assert.DoesNotContain("Item0", text);
        Assert.Contains("Item3", text);
        Assert.Contains("Item6", text);
        Assert.Equal(0, listBox.SelectedIndex);

        host.MouseWheel(pos.X, pos.Y, Notch);
        text = VirtualBufferAssertions.GetText(host.Render());
        Assert.Contains("Item0", text);
        Assert.DoesNotContain("Item4", text);
    }

    [Fact]
    public void Wheel_HorizontalOnlyViewer_LeavesAPlainWheelToItsAncestors_AndScrollsOnShiftWheel()
    {
        var wide = new TextBlock { Text = new string('x', 30) + "END" };
        var sv = new ScrollViewer
        {
            Content = wide,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(sv, 20, 4);

        // A plain wheel is a vertical gesture; a surface with no vertical range passes it
        // on unhandled so the page around it can scroll instead.
        Assert.Equal(0, sv.HorizontalOffset);
        var plain = host.MouseWheel(5, 1, -Notch);
        Assert.Equal(0, sv.HorizontalOffset);
        Assert.False(plain.Handled);

        // Shift turns the wheel sideways.
        host.MouseWheel(5, 1, -Notch, ConsoleModifiers.Shift);
        Assert.Equal(3, sv.HorizontalOffset);
        host.MouseWheel(5, 1, Notch, ConsoleModifiers.Shift);
        Assert.Equal(0, sv.HorizontalOffset);
    }

    [Fact]
    public void Wheel_HorizontalOnlyViewerInsideAPage_ScrollsThePageNotTheViewer()
    {
        var wide = new ScrollViewer
        {
            Content = new TextBlock { Text = new string('x', 60) + "END" },
            Height = 3,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var page = new StackPanel();
        for (int i = 0; i < 10; i++) page.AddChild(new TextBlock { Text = "line " + i });
        page.AddChild(wide);
        for (int i = 10; i < 20; i++) page.AddChild(new TextBlock { Text = "line " + i });
        var outer = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Visible };
        var host = new ControlTestHost(outer, 30, 12);

        var at = wide.PointToScreen(new Point(0, 0));
        host.MouseWheel(at.X + 3, at.Y + 1, -Notch);

        Assert.Equal(3, outer.VerticalOffset);
        Assert.Equal(0, wide.HorizontalOffset);
    }

    [Fact]
    public void Wheel_OverAHorizontalScrollBar_IsStillAVerticalGestureForThePage()
    {
        var bar = new ScrollBar { Orientation = Orientation.Horizontal, Minimum = 0, Maximum = 100, ViewportSize = 10, Width = 20, Height = 1 };
        var page = new StackPanel();
        for (int i = 0; i < 10; i++) page.AddChild(new TextBlock { Text = "line " + i });
        page.AddChild(bar);
        for (int i = 10; i < 20; i++) page.AddChild(new TextBlock { Text = "line " + i });
        var outer = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Visible };
        var host = new ControlTestHost(outer, 30, 12);

        var at = bar.PointToScreen(new Point(0, 0));
        host.MouseWheel(at.X + 5, at.Y, -Notch);

        Assert.Equal(0, bar.Value);
        Assert.Equal(3, outer.VerticalOffset);

        // Shift+wheel is the sideways gesture, and that one the bar takes.
        at = bar.PointToScreen(new Point(0, 0));
        host.MouseWheel(at.X + 5, at.Y, -Notch, ConsoleModifiers.Shift);

        Assert.Equal(3, bar.Value);
        Assert.Equal(3, outer.VerticalOffset);
    }
}
