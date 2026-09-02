using Tedd.TUI.Markdown;
using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

/// <summary>
/// A scroll surface with an explicit Width/Height is that size no matter what its parent
/// offers, so that -- not the offer -- is the viewport its scrollbars describe. A stacking
/// parent hands out int.MaxValue along its stack axis, and resolving Auto visibility against
/// that made every overflow look like it fitted: the bar never appeared and the content
/// beyond the frame was clipped away with no way to reach it. A fenced markdown code block
/// (capped height, Auto bars, inside a FlowDocument) is the shape this bit in practice.
/// </summary>
public class ScrollBarExplicitExtentTests
{
    private static StackPanel Lines(int count, int width = 8)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < count; i++)
            panel.AddChild(new TextBlock { Text = "line" + i, Width = width, Height = 1 });
        return panel;
    }

    /// <summary>Wraps content in the unbounded stack axis a FlowDocument would give it.</summary>
    private static ControlTestHost InStack(UIElement element, int width = 40, int height = 20)
    {
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.AddChild(element);
        return new ControlTestHost(stack, width, height);
    }

    [Fact]
    public void Viewer_WithExplicitHeightInAStack_ShowsItsAutoBarForOverflow()
    {
        var viewer = new ScrollViewer
        {
            Content = Lines(30),
            Height = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        InStack(viewer);

        Assert.Equal(6, viewer.RenderSize.Height);
        Assert.True(viewer.IsVerticalScrollBarShown);
    }

    [Fact]
    public void Viewer_WithExplicitHeightInAStack_ScrollsTheWholeOverflow()
    {
        var viewer = new ScrollViewer
        {
            Content = Lines(30),
            Height = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var host = InStack(viewer);

        viewer.ScrollToVerticalOffset(int.MaxValue);

        // 30 rows in a 6-row viewport leaves 24 rows of travel, and the last row of the
        // content has to be reachable.
        Assert.Equal(24, viewer.VerticalOffset);
        Assert.Contains("line29", VirtualBufferAssertions.GetText(host.Render()));
    }

    [Fact]
    public void Viewer_WithExplicitWidthInAHorizontalStack_ShowsItsAutoBarForOverflow()
    {
        var viewer = new ScrollViewer
        {
            Content = new TextBlock { Text = new string('x', 60), Width = 60, Height = 1 },
            Width = 10,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        stack.AddChild(viewer);
        new ControlTestHost(stack, 40, 10);

        Assert.True(viewer.IsHorizontalScrollBarShown);

        viewer.ScrollToHorizontalOffset(int.MaxValue);
        Assert.Equal(50, viewer.HorizontalOffset);
    }

    [Fact]
    public void Border_WithExplicitHeightInAStack_ShowsItsAutoBarForOverflow()
    {
        var border = new Border
        {
            Child = Lines(30),
            Height = 8,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        InStack(border);

        Assert.Equal(8, border.RenderSize.Height);
        Assert.True(border.IsVerticalScrollBarShown);

        border.ScrollToVerticalOffset(int.MaxValue);

        // Frame 8 less border line and default padding leaves a 4-row viewport.
        Assert.Equal(26, border.VerticalOffset);
    }

    [Fact]
    public void Border_WithExplicitWidthInAStack_ShowsItsAutoHorizontalBarForOverflow()
    {
        var border = new Border
        {
            Child = new TextBlock { Text = new string('x', 60), Width = 60, Height = 1 },
            Width = 12,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var stack = new StackPanel { Orientation = Orientation.Horizontal };
        stack.AddChild(border);
        new ControlTestHost(stack, 40, 10);

        Assert.True(border.IsHorizontalScrollBarShown);

        border.ScrollToHorizontalOffset(int.MaxValue);
        Assert.Equal(52, border.HorizontalOffset);
    }

    [Fact]
    public void Viewer_WithNoExplicitExtent_StillReportsItsNaturalSizeToTheStack()
    {
        // The substitution must not turn an Auto-sized viewer into a scrolling one: with no
        // explicit extent there is no frame to overflow, so it grows and shows no bar.
        var viewer = new ScrollViewer
        {
            Content = Lines(30),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        InStack(viewer, height: 40);

        Assert.False(viewer.IsVerticalScrollBarShown);
        Assert.Equal(30, viewer.RenderSize.Height);
    }

    /// <summary>
    /// Builds a fenced code block through the real markdown pipeline and hosts the document
    /// the way <see cref="MarkdownView"/> does, so the block gets the unbounded stack axis
    /// that used to hide its scrollbars.
    /// </summary>
    private static (MarkdownCodeBlock Block, ControlTestHost Host) CodeBlock(
        int lines, int maxVisibleLines, int lineWidth = 6, int hostWidth = 40)
    {
        var code = string.Join("\n", Enumerable.Range(0, lines)
            .Select(i => ("row" + i).PadRight(lineWidth, '-')));
        var parser = new MarkdownParser(new MarkdownTheme { MaxVisibleCodeLines = maxVisibleLines });
        var document = parser.Parse("```text\n" + code + "\n```");
        var block = Assert.IsType<MarkdownCodeBlock>(document.Children[0]);
        return (block, new ControlTestHost(document, hostWidth, 30));
    }

    [Fact]
    public void MarkdownCodeBlock_TallerThanItsCap_ShowsAVerticalBar()
    {
        var (block, _) = CodeBlock(lines: 20, maxVisibleLines: 5);

        // Capped at 5 visible lines plus the two border lines.
        Assert.Equal(7, block.RenderSize.Height);
        Assert.True(block.IsVerticalScrollBarShown);
    }

    [Fact]
    public void MarkdownCodeBlock_TallerThanItsCap_ScrollsToItsLastLine()
    {
        var (block, host) = CodeBlock(lines: 20, maxVisibleLines: 5);

        block.ScrollToVerticalOffset(int.MaxValue);

        Assert.Contains("row19", VirtualBufferAssertions.GetText(host.Render()));
    }

    [Fact]
    public void MarkdownCodeBlock_TallerThanItsCap_ScrollsFromItsOwnScrollBar()
    {
        var (block, host) = CodeBlock(lines: 20, maxVisibleLines: 5);

        var arrow = block.PointToScreen(
            new Point(block.RenderSize.Width - 1, block.RenderSize.Height - 2));
        Assert.IsType<ScrollBar>(host.Window.InputHitTest(arrow.X, arrow.Y)!.Element);

        host.Click(arrow.X, arrow.Y);
        Assert.Equal(1, block.VerticalOffset);
    }

    [Fact]
    public void MarkdownCodeBlock_ShorterThanItsCap_ShowsNoVerticalBar()
    {
        var (block, _) = CodeBlock(lines: 3, maxVisibleLines: 20);

        Assert.False(block.IsVerticalScrollBarShown);
    }

    [Fact]
    public void MarkdownCodeBlock_WiderThanItsFrame_ShowsAHorizontalBar()
    {
        var (block, _) = CodeBlock(lines: 3, maxVisibleLines: 20, lineWidth: 80, hostWidth: 30);

        Assert.True(block.IsHorizontalScrollBarShown);
    }
}
