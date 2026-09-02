using System.Text;
using Tedd.TUI.Markdown;
using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

/// <summary>
/// A scrollbar is chrome: it is the last thing drawn in the cells it occupies, and nothing
/// nested inside the surface may reach them. Overflowing content is precisely the content
/// that tries -- a code block wider than its frame, an absolutely positioned child past the
/// viewport, a nested surface with bars of its own -- so each case here renders the whole
/// tree and compares the bar's cells against the same bar drawn on its own.
/// </summary>
public class ScrollBarPaintOrderTests
{
    private static ScrollBar BarOf(ScrollViewer surface, Orientation orientation)
    {
        for (int i = 0; i < surface.VisualChildrenCount; i++)
        {
            if (surface.GetVisualChild(i) is ScrollBar bar && bar.Orientation == orientation)
                return bar;
        }

        throw new InvalidOperationException($"{surface.GetType().Name} shows no {orientation} scrollbar.");
    }

    private static string CellsAlong(VirtualBuffer buffer, ScrollBar bar, Point origin)
    {
        bool vertical = bar.Orientation == Orientation.Vertical;
        int length = vertical ? bar.RenderSize.Height : bar.RenderSize.Width;
        var cells = new StringBuilder(length);

        for (int i = 0; i < length; i++)
        {
            int x = vertical ? origin.X : origin.X + i;
            int y = vertical ? origin.Y + i : origin.Y;
            cells.Append(buffer.GetPixel(x, y).Character);
        }

        return cells.ToString();
    }

    /// <summary>
    /// Renders the whole tree, then the bar alone at the same absolute position, and
    /// compares the cells the bar owns. Any difference is something else painting there.
    /// </summary>
    private static void AssertBarSurvivesTheFrame(ControlTestHost host, ScrollBar bar)
    {
        var origin = bar.PointToScreen(new Point(0, 0));

        var alone = new VirtualBuffer(host.Width, host.Height);
        bar.Render(alone, origin.X - bar.RenderSize.X, origin.Y - bar.RenderSize.Y);

        var frame = host.Render();

        Assert.Equal(CellsAlong(alone, bar, origin), CellsAlong(frame, bar, origin));
    }

    private static void AssertBothBarsSurviveTheFrame(ControlTestHost host, ScrollViewer surface)
    {
        if (surface.IsVerticalScrollBarShown)
            AssertBarSurvivesTheFrame(host, BarOf(surface, Orientation.Vertical));
        if (surface.IsHorizontalScrollBarShown)
            AssertBarSurvivesTheFrame(host, BarOf(surface, Orientation.Horizontal));
    }

    private static StackPanel Lines(int count, int width)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < count; i++)
            panel.AddChild(new TextBlock { Text = new string('#', width), Width = width, Height = 1 });
        return panel;
    }

    [Fact]
    public void ContentWiderThanTheViewport_DoesNotReachTheVerticalBar()
    {
        var viewer = new ScrollViewer
        {
            Content = Lines(40, width: 200),
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var host = new ControlTestHost(viewer, 30, 12);

        AssertBarSurvivesTheFrame(host, BarOf(viewer, Orientation.Vertical));
    }

    [Fact]
    public void ContentTallerThanTheViewport_DoesNotReachTheHorizontalBar()
    {
        var viewer = new ScrollViewer
        {
            Content = Lines(40, width: 200),
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);

        AssertBarSurvivesTheFrame(host, BarOf(viewer, Orientation.Horizontal));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 14)]
    [InlineData(80, 0)]
    [InlineData(80, 14)]
    public void ContentOverflowingBothAxes_DoesNotReachEitherBarAtAnyOffset(int hOffset, int vOffset)
    {
        var viewer = new ScrollViewer
        {
            Content = Lines(40, width: 200),
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);

        viewer.ScrollToHorizontalOffset(hOffset);
        viewer.ScrollToVerticalOffset(vOffset);

        AssertBothBarsSurviveTheFrame(host, viewer);
    }

    [Fact]
    public void AbsolutelyPositionedChildPastTheViewport_DoesNotReachTheBars()
    {
        // A Canvas child is placed at a coordinate of its own choosing, so nothing about
        // the layout keeps it inside the viewport -- only the clip does.
        var canvas = new Canvas { Width = 200, Height = 40 };
        for (int i = 0; i < 40; i++)
        {
            var block = new TextBlock { Text = new string('@', 200), Width = 200, Height = 1 };
            Canvas.SetLeft(block, 0);
            Canvas.SetTop(block, i);
            canvas.AddChild(block);
        }

        var viewer = new ScrollViewer
        {
            Content = canvas,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);

        AssertBothBarsSurviveTheFrame(host, viewer);
    }

    [Fact]
    public void NestedSurfaceWithItsOwnBars_ReachesNeitherItsOwnNorTheOuterBars()
    {
        var inner = new Border
        {
            Child = Lines(30, width: 120),
            Width = 24,
            Height = 8,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.AddChild(inner);
        foreach (var child in Lines(20, width: 120).Children)
            stack.AddChild(child);

        var outer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(outer, 30, 14);

        Assert.True(inner.IsVerticalScrollBarShown);
        Assert.True(inner.IsHorizontalScrollBarShown);

        AssertBothBarsSurviveTheFrame(host, inner);
        AssertBothBarsSurviveTheFrame(host, outer);
    }

    [Fact]
    public void NestedSurfaceScrolledToItsEnd_StillLeavesEveryBarIntact()
    {
        var inner = new ScrollViewer
        {
            Content = Lines(30, width: 120),
            Width = 24,
            Height = 8,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.AddChild(inner);
        foreach (var child in Lines(20, width: 120).Children)
            stack.AddChild(child);

        var outer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(outer, 30, 14);

        inner.ScrollToVerticalOffset(int.MaxValue);
        inner.ScrollToHorizontalOffset(int.MaxValue);
        outer.ScrollToVerticalOffset(3);
        outer.ScrollToHorizontalOffset(40);

        AssertBothBarsSurviveTheFrame(host, inner);
        AssertBothBarsSurviveTheFrame(host, outer);
    }

    [Fact]
    public void MarkdownCodeBlock_WideCode_DoesNotReachItsOwnBars()
    {
        var code = string.Join("\n", Enumerable.Range(0, 20)
            .Select(i => ("row" + i).PadRight(120, '=')));
        var parser = new MarkdownParser(new MarkdownTheme { MaxVisibleCodeLines = 5 });
        var document = parser.Parse("```text\n" + code + "\n```");
        var block = Assert.IsType<MarkdownCodeBlock>(document.Children[0]);
        var host = new ControlTestHost(document, 30, 20);

        Assert.True(block.IsVerticalScrollBarShown);
        Assert.True(block.IsHorizontalScrollBarShown);

        AssertBothBarsSurviveTheFrame(host, block);
    }

    [Fact]
    public void MarkdownCodeBlock_InsideAScrollingView_ReachesNeitherItsOwnNorTheViewBars()
    {
        var code = string.Join("\n", Enumerable.Range(0, 20)
            .Select(i => ("row" + i).PadRight(120, '=')));
        var view = new MarkdownView
        {
            Theme = new MarkdownTheme { MaxVisibleCodeLines = 5 },
            Text = "# Heading\n\nSome prose before the fence.\n\n```text\n" + code + "\n```\n\nAnd after.\n"
        };
        var viewer = new ScrollViewer
        {
            Content = view,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var host = new ControlTestHost(viewer, 30, 14);

        var block = Assert.IsType<MarkdownCodeBlock>(
            Assert.IsType<FlowDocument>(view.GetVisualChild(0)).Children
                .First(c => c is MarkdownCodeBlock));

        AssertBothBarsSurviveTheFrame(host, block);
        AssertBarSurvivesTheFrame(host, BarOf(viewer, Orientation.Vertical));

        // And again with the fence pushed against the top edge of the viewport, where the
        // block's own top border and the view's chrome share rows.
        viewer.ScrollToVerticalOffset(4);
        AssertBarSurvivesTheFrame(host, BarOf(viewer, Orientation.Vertical));
    }

    [Fact]
    public void MarkdownCodeBlock_HoverCopyButton_StaysOffTheVerticalBar()
    {
        // The copy affordance is drawn after the frame, directly to the buffer, so it is
        // the one thing in the block that could legitimately reach the bar's column.
        var code = string.Join("\n", Enumerable.Range(0, 20).Select(i => "row" + i));
        var parser = new MarkdownParser(new MarkdownTheme { MaxVisibleCodeLines = 5 });
        var document = parser.Parse("```text\n" + code + "\n```");
        var block = Assert.IsType<MarkdownCodeBlock>(document.Children[0]);
        var host = new ControlTestHost(document, 40, 20);

        block.IsMouseOver = true;

        Assert.Contains("Copy", VirtualBufferAssertions.GetText(host.Render()));
        AssertBarSurvivesTheFrame(host, BarOf(block, Orientation.Vertical));
    }

    [Fact]
    public void TableInsideAScrollingViewer_DoesNotReachTheOuterBar()
    {
        var table = new Table { ShowBorder = true };
        table.Columns.Add(new TableColumn { Header = "Name", Width = new GridLength(40, GridUnitType.Pixel) });
        table.Columns.Add(new TableColumn { Header = "Value", Width = new GridLength(40, GridUnitType.Pixel) });
        for (int i = 0; i < 40; i++)
        {
            var row = new TableRow();
            row.AddCell("name" + i);
            row.AddCell("value" + i);
            table.Rows.Add(row);
        }

        var viewer = new ScrollViewer
        {
            Content = table,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);

        AssertBothBarsSurviveTheFrame(host, viewer);
    }

    [Fact]
    public void ListBoxInsideAScrollingViewer_DoesNotReachTheOuterBar()
    {
        var list = new ListBox { Width = 40, Height = 6 };
        for (int i = 0; i < 40; i++)
            list.Items.Add(new string('L', 40) + i);

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.AddChild(list);
        foreach (var child in Lines(20, width: 60).Children)
            stack.AddChild(child);

        var viewer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);

        AssertBothBarsSurviveTheFrame(host, viewer);
    }

    [Fact]
    public void DialogOverContent_KeepsItsOwnBarClearOfItsContent()
    {
        var dialog = new DialogBox
        {
            Title = "T",
            Width = 30,
            Height = 12,
            Content = Lines(40, width: 120),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var host = new ControlTestHost(new TextBlock { Text = "background" }, 60, 24);
        host.Window.PushOverlay(dialog);
        dialog.Show();

        dialog.ScrollToVerticalOffset(5);

        AssertBothBarsSurviveTheFrame(host, dialog);
    }

    [Fact]
    public void SurfaceScrolledOneCellAtATime_NeverLetsContentTouchTheBar()
    {
        var viewer = new ScrollViewer
        {
            Content = Lines(40, width: 200),
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var host = new ControlTestHost(viewer, 30, 12);
        var vertical = BarOf(viewer, Orientation.Vertical);
        var horizontal = BarOf(viewer, Orientation.Horizontal);

        for (int offset = 0; offset <= 30; offset++)
        {
            viewer.ScrollToVerticalOffset(offset);
            viewer.ScrollToHorizontalOffset(offset * 3);

            AssertBarSurvivesTheFrame(host, vertical);
            AssertBarSurvivesTheFrame(host, horizontal);
        }
    }
}
