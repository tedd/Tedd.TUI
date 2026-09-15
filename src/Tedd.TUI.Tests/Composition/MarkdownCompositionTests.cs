using System.Text;
using Tedd.TUI.Markdown;
using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests.Composition;

/// <summary>
/// Markdown hosted inside other controls. A fenced code block is itself a scroll surface
/// (a Border with Auto bars and a capped height) and a markdown table wraps a ScrollViewer,
/// so a document nests scroll surfaces two deep inside whatever frames it. These tests
/// scroll such documents through every offset the outer frame allows and check that the
/// frame's own scrollbar column is never overdrawn, that nothing leaks outside the frame,
/// and that the code block's hover affordance works where it is drawn.
/// </summary>
public class MarkdownCompositionTests
{
    /// <summary>The demo application's markdown sample plus a long code line and more prose.</summary>
    private static string Document(bool longCodeLine = true)
    {
        var sb = new StringBuilder();
        sb.Append("# Markdown Demo\n\nThis is a **bold** text and *italic* text.\nHere is a [Link](http://example.com).\n\n");
        sb.Append("## Lists\n\n- Item 1\n- Item 2 with **bold**\n- Item 3\n\n## Code\n\n```csharp\npublic void Hello() {\n    Console.WriteLine(\"World\");\n");
        if (longCodeLine)
            sb.Append("    var veryLongIdentifierName = SomeStaticClass.SomeVeryLongMethodName(argumentNumberOne, argumentNumberTwo, argumentNumberThree);\n");
        sb.Append("}\n```\n\n## Table\n\n| ID | Name |\n|---|---|\n| 1 | Alice |\n| 2 | Bob |\n\n> This is a quote.\n\n");
        for (int i = 0; i < 6; i++)
            sb.Append("Trailing paragraph ").Append(i).Append(".\n\n");
        return sb.ToString();
    }

    private static MarkdownCodeBlock FindCodeBlock(UIElement element)
    {
        if (element is MarkdownCodeBlock block) return block;
        for (int i = 0; i < element.VisualChildrenCount; i++)
        {
            var found = FindCodeBlockOrNull(element.GetVisualChild(i));
            if (found != null) return found;
        }
        throw new InvalidOperationException("No code block in the document.");
    }

    private static MarkdownCodeBlock? FindCodeBlockOrNull(UIElement element)
    {
        if (element is MarkdownCodeBlock block) return block;
        for (int i = 0; i < element.VisualChildrenCount; i++)
        {
            var found = FindCodeBlockOrNull(element.GetVisualChild(i));
            if (found != null) return found;
        }
        return null;
    }

    private static Table FindTable(UIElement element)
    {
        if (element is Table table) return table;
        for (int i = 0; i < element.VisualChildrenCount; i++)
        {
            var child = element.GetVisualChild(i);
            if (child is Table t) return t;
            try { return FindTable(child); } catch (InvalidOperationException) { }
        }
        throw new InvalidOperationException("No table in the document.");
    }

    /// <summary>
    /// Wheels the frame down one notch at a time until the offset stops moving, running
    /// <paramref name="check"/> on every frame including the first and the last.
    /// </summary>
    private static int ScrollThrough(ControlTestHost host, Func<int> offset, int wheelX, int wheelY, Action<VirtualBuffer, int> check)
    {
        int steps = 0;
        check(host.RenderFrame(), offset());
        while (true)
        {
            int before = offset();
            host.MouseWheel(wheelX, wheelY, -MouseWheelEventArgs.WheelNotch);
            if (offset() == before) break;
            steps++;
            check(host.RenderFrame(), offset());
            Assert.True(steps < 200, "the frame never reached the end of its content");
        }
        return steps;
    }

    // ---- Border with Auto bars in both axes ----------------------------------------------

    [Fact]
    public void BorderWithAutoBars_ScrollingTheDocument_NeverOverdrawsTheFrameOrItsScrollBar()
    {
        // With the horizontal axis on Auto the frame offers the document an unbounded
        // width, so paragraph text never wraps either; even without the long code
        // line, a plain prose line is wider than the frame and the border grows a
        // horizontal bar too. That bar is incidental here — this test only cares
        // that the vertical axis behaves, which it does regardless.
        var border = new Border
        {
            Width = 40,
            Height = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Child = new MarkdownView { Text = Document(longCodeLine: false) }
        };
        var host = new ControlTestHost(border, 50, 14);
        var baseline = host.RenderFrame();
        Assert.True(border.IsVerticalScrollBarShown);
        Assert.True(border.IsHorizontalScrollBarShown);

        int steps = ScrollThrough(host, () => border.VerticalOffset, 5, 5, (frame, offset) =>
        {
            // The right border column carries the scrollbar and nothing else.
            for (int y = 1; y < 11; y++)
                Assert.Contains(frame.GetPixel(39, y).Character, "▲▼░█│");
            Assert.Equal('┐', frame.GetPixel(39, 0).Character);
            Assert.Equal('┘', frame.GetPixel(39, 11).Character);
            Assert.Equal('└', frame.GetPixel(0, 11).Character);
            // Nothing outside the border's rectangle changes while it scrolls.
            for (int y = 0; y < 14; y++)
                for (int x = 0; x < 50; x++)
                {
                    if (x < 40 && y < 12) continue;
                    Assert.True(baseline.GetPixel(x, y) == frame.GetPixel(x, y), $"cell ({x},{y}) changed at offset {offset}");
                }
        });

        Assert.True(steps >= 3, $"expected several scroll steps, got {steps}");
        var end = VirtualBufferAssertions.GetText(host.Render());
        Assert.Contains("Trailing paragraph 5.", end);
    }

    [Fact]
    public void BorderWithAutoBars_WideCodeLine_ScrollsTheWholeDocumentSideways()
    {
        // An unbounded width offer makes the code block report its natural width, so the
        // frame, not the block, grows a horizontal bar; the block itself has nothing to
        // scroll. That is the WPF ScrollViewer contract for a horizontally-Auto viewport.
        var border = new Border
        {
            Width = 40,
            Height = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Child = new MarkdownView { Text = Document() }
        };
        var host = new ControlTestHost(border, 50, 14);
        var frame = host.RenderFrame();
        var block = FindCodeBlock(border.Child);

        Assert.True(border.IsHorizontalScrollBarShown);
        Assert.False(block.IsHorizontalScrollBarShown);
        // The frame's bottom border row carries its horizontal bar.
        Assert.Contains("◄", ControlTestHost.Row(frame, 11));
        Assert.Contains("►", ControlTestHost.Row(frame, 11));

        // Shift+wheel over the document scrolls it sideways; the frame stays put.
        host.MouseWheel(5, 5, -MouseWheelEventArgs.WheelNotch, ConsoleModifiers.Shift);
        Assert.Equal(ScrollViewer.WheelScrollLines, border.HorizontalOffset);
        frame = host.RenderFrame();
        Assert.Equal('┌', frame.GetPixel(0, 0).Character);
        Assert.Equal('┐', frame.GetPixel(39, 0).Character);
        for (int y = 1; y < 11; y++)
            Assert.Equal('│', frame.GetPixel(0, y).Character);
    }

    [Fact]
    public void BorderWithFixedWidth_CodeBlockKeepsItsOwnHorizontalBarInsideTheFrame()
    {
        // With the horizontal axis disabled the frame's width is the document's width, so
        // a code line wider than that scrolls inside its own block.
        var border = new Border
        {
            Width = 40,
            Height = 12,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Child = new MarkdownView { Text = Document() }
        };
        var host = new ControlTestHost(border, 50, 14);
        host.RenderFrame();
        var block = FindCodeBlock(border.Child);
        Assert.True(block.IsHorizontalScrollBarShown);
        Assert.False(block.IsVerticalScrollBarShown);

        // Bring the block fully into view.
        for (int guard = 0; block.PointToScreen(new Point(0, 0)).Y > 2; guard++)
        {
            Assert.True(guard < 50, "the code block never scrolled into view");
            host.MouseWheel(5, 5, -MouseWheelEventArgs.WheelNotch);
        }
        var frame = host.RenderFrame();
        var at = block.PointToScreen(new Point(0, 0));

        // The block's bottom border row hosts its horizontal bar, inside the frame.
        int bottom = at.Y + block.RenderSize.Height - 1;
        string row = ControlTestHost.Row(frame, bottom);
        Assert.Contains("◄", row);
        Assert.Contains("►", row);
        Assert.True(at.X + block.RenderSize.Width <= 39, "the code block reaches into the frame's scrollbar column");
        Assert.Contains(frame.GetPixel(39, bottom).Character, "▲▼░█│");
    }

    // ---- ScrollViewer over markdown (the demo's shape) -----------------------------------

    private const string DemoShapeXaml = @"
<StackPanel xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <TextBlock Text='Demo' />
  <TabControl x:Name='Tabs' Height='20'>
    <TabItem Header='Other'>
      <TextBlock Text='Other page' />
    </TabItem>
    <TabItem Header='Markdown'>
      <StackPanel>
        <TextBlock Text='Markdown View:' />
        <ScrollViewer x:Name='Viewer' Width='70' Height='15' VerticalScrollBarVisibility='Visible'>
          <MarkdownView x:Name='View' />
        </ScrollViewer>
      </StackPanel>
    </TabItem>
  </TabControl>
</StackPanel>";

    private sealed class DemoController
    {
        public TabControl Tabs = null!;
        public ScrollViewer Viewer = null!;
        public MarkdownView View = null!;
    }

    private static (DemoController Controller, ControlTestHost Host) CreateDemoShape()
    {
        var c = new DemoController();
        var root = XamlLoader.Load(DemoShapeXaml, c);
        c.View.Text = Document();
        var host = new ControlTestHost(root, 80, 25);
        host.RenderFrame();
        c.Tabs.SelectedIndex = 1;
        host.RenderFrame();
        return (c, host);
    }

    [Fact]
    public void ViewerInsideTabInsideStack_ScrollingTheDocument_KeepsTheScrollBarColumnIntact()
    {
        var (c, host) = CreateDemoShape();
        var viewer = c.Viewer.PointToScreen(new Point(0, 0));
        int barX = viewer.X + 69;
        var baseline = host.RenderFrame();

        int steps = ScrollThrough(host, () => c.Viewer.VerticalOffset, viewer.X + 10, viewer.Y + 5, (frame, offset) =>
        {
            for (int y = 0; y < 15; y++)
                Assert.Contains(frame.GetPixel(barX, viewer.Y + y).Character, "▲▼░█");
            // Rows above the viewer (title, tab strip, page label) never change.
            for (int y = 0; y < viewer.Y; y++)
                Assert.Equal(ControlTestHost.Row(baseline, y), ControlTestHost.Row(frame, y));
            // Nothing right of the viewer changes either.
            for (int y = viewer.Y; y < viewer.Y + 15; y++)
                for (int x = barX + 1; x < 80; x++)
                    Assert.Equal(baseline.GetPixel(x, y), frame.GetPixel(x, y));
        });

        Assert.True(steps >= 5, $"expected several scroll steps, got {steps}");
    }

    [Fact]
    public void ViewerInsideTab_TheCodeBlockAndTableStayLeftOfTheScrollBar()
    {
        var (c, host) = CreateDemoShape();
        var viewer = c.Viewer.PointToScreen(new Point(0, 0));
        int barX = viewer.X + 69;
        var block = FindCodeBlock(c.View);
        var table = FindTable(c.View);

        // Scroll until the code block is at the top of the viewer.
        for (int guard = 0; block.PointToScreen(new Point(0, 0)).Y > viewer.Y; guard++)
        {
            Assert.True(guard < 50, "the code block never scrolled into view");
            host.MouseWheel(viewer.X + 10, viewer.Y + 5, -MouseWheelEventArgs.WheelNotch);
        }
        var frame = host.RenderFrame();

        var blockAt = block.PointToScreen(new Point(0, 0));
        Assert.True(blockAt.X + block.RenderSize.Width <= barX);
        Assert.Equal('┐', frame.GetPixel(blockAt.X + block.RenderSize.Width - 1, blockAt.Y).Character);
        Assert.Contains(frame.GetPixel(barX, blockAt.Y).Character, "▲▼░█");

        var tableAt = table.PointToScreen(new Point(0, 0));
        Assert.True(tableAt.X + table.RenderSize.Width <= barX);
    }

    [Fact]
    public void ViewerInsideTab_WheelOverTheCodeBlock_ScrollsTheDocumentNotTheBlock()
    {
        var (c, host) = CreateDemoShape();
        var viewer = c.Viewer.PointToScreen(new Point(0, 0));
        var block = FindCodeBlock(c.View);
        for (int guard = 0; block.PointToScreen(new Point(0, 0)).Y > viewer.Y + 2; guard++)
        {
            Assert.True(guard < 50, "the code block never scrolled into view");
            host.MouseWheel(viewer.X + 10, viewer.Y + 5, -MouseWheelEventArgs.WheelNotch);
        }
        int offset = c.Viewer.VerticalOffset;
        var blockAt = block.PointToScreen(new Point(0, 0));

        // The block has nothing to scroll vertically, so the wheel belongs to the page.
        host.MouseWheel(blockAt.X + 3, blockAt.Y + 1, -MouseWheelEventArgs.WheelNotch);

        Assert.Equal(offset + ScrollViewer.WheelScrollLines, c.Viewer.VerticalOffset);
        Assert.Equal(0, block.VerticalOffset);
    }

    // ---- Code block hover affordance ----------------------------------------------------

    [Fact]
    public void CodeBlock_ShowsCopyOnHover_AndClickingItCopiesTheCode()
    {
        var viewer = new ScrollViewer
        {
            Width = 60,
            Height = 15,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            Content = new MarkdownView { Text = "# Title\n\n```csharp\nint answer = 42;\n```\n\nAfter.\n" }
        };
        var host = new ControlTestHost(viewer, 70, 18);
        host.RenderFrame();
        var block = FindCodeBlock(viewer.Content!);
        var at = block.PointToScreen(new Point(0, 0));
        Clipboard.SetText(string.Empty);

        string idle = ControlTestHost.Row(host.Render(), at.Y);
        Assert.DoesNotContain("Copy", idle);

        host.MouseMove(at.X + 3, at.Y + 1);
        Assert.True(block.IsMouseOver);
        string hovered = ControlTestHost.Row(host.Render(), at.Y);
        Assert.Contains(" Copy ", hovered);

        // The label is right-aligned on the top border, ending one cell before the corner.
        int labelStart = at.X + block.RenderSize.Width - 1 - " Copy ".Length;
        host.Click(labelStart + 1, at.Y);

        Assert.Equal("int answer = 42;", Clipboard.GetText());
        Assert.Contains(" Copied ", ControlTestHost.Row(host.Render(), at.Y));

        host.MouseMove(at.X + 3, at.Y + 20);
        Assert.False(block.IsMouseOver);
        Assert.DoesNotContain("Cop", ControlTestHost.Row(host.Render(), at.Y));
    }
}
