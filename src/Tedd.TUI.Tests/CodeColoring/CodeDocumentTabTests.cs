using System.Text;
using Tedd.TUI.CodeColoring;
using Tedd.TUI.Markdown;
using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Tests;

/// <summary>
/// Tab-indented code is laid out on tab stops before it reaches the cell grid, so no surface
/// ever receives a raw tab to expand on its own and push the rest of the line over a code
/// block's frame or the scrollbar beyond it.
/// </summary>
public class CodeDocumentTabTests
{
    private static List<string> Lines(CodeDocument document)
    {
        var lines = new List<string>();
        foreach (var child in document.Children)
        {
            var line = Assert.IsType<StackPanel>(child);
            var text = new StringBuilder();
            foreach (var span in line.Children)
                text.Append(Assert.IsType<TextBlock>(span).Text);
            lines.Add(text.ToString());
        }
        return lines;
    }

    [Fact]
    public void Tabs_AdvanceToTheNextStop_CountedFromTheStartOfTheLine()
    {
        var document = new CodeDocument();

        document.SetCode("a\tb\n\tc\n12345\td\n\t\te", "text");

        Assert.Equal(new[] { "a   b", "    c", "12345   d", "        e" }, Lines(document));
    }

    [Fact]
    public void TabSize_MovesTheStops()
    {
        var document = new CodeDocument { TabSize = 8 };

        document.SetCode("ab\tc", "text");

        Assert.Equal(new[] { "ab      c" }, Lines(document));
    }

    [Fact]
    public void TabSize_BelowOne_IsTreatedAsOne()
    {
        var document = new CodeDocument { TabSize = 0 };

        document.SetCode("a\tb", "text");

        Assert.Equal(1, document.TabSize);
        Assert.Equal(new[] { "a b" }, Lines(document));
    }

    [Fact]
    public void TabsAroundHighlightedTokens_KeepTheirStops()
    {
        var document = new CodeDocument();

        document.SetCode("\tint x = 1;\n\t\treturn x;\nx\t= 2;", "csharp");

        var lines = Lines(document);
        Assert.Equal("    int x = 1;", lines[0]);
        Assert.Equal("        return x;", lines[1]);
        Assert.Equal("x   = 2;", lines[2]);
        Assert.DoesNotContain(lines, line => line.Contains('\t'));
    }

    [Fact]
    public void MarkdownCodeBlock_WithTabIndentation_RendersOnTabStopsInsideItsFrame()
    {
        var view = new MarkdownView { Text = "```\nif (x)\n\tfoo();\n\t\tbar();\n```\n" };
        var host = new ControlTestHost(view, 30, 8);

        var frame = host.RenderFrame();

        var rows = Enumerable.Range(0, frame.Height).Select(y => ControlTestHost.Row(frame, y)).ToList();
        int code = rows.FindIndex(row => row.Contains("if (x)"));
        Assert.True(code >= 0, "the code block should be rendered");
        int left = rows[code].IndexOf("if (x)", StringComparison.Ordinal);
        Assert.Equal(left + 4, rows[code + 1].IndexOf("foo();", StringComparison.Ordinal));
        Assert.Equal(left + 8, rows[code + 2].IndexOf("bar();", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, row => row.Contains('\t'));
    }
}
