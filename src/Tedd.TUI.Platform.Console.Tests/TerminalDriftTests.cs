using System.IO;
using System.Text;
using Tedd.TUI.Markdown;
using Tedd.TUI.Platform.Console.Tests.TestInfrastructure;
using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.Console.Tests;

/// <summary>
/// Characters a terminal does not print one column wide must not move anything else on screen.
/// A tab, a CJK ideograph, an emoji or a combining mark inside a markdown code block used to
/// shift the rest of its row -- the block's frame and the scrollbar of the container around it
/// -- and the diff-based renderers never repaired the damage. Every frame here is replayed onto
/// a terminal model that advances its cursor the way a real terminal does.
/// </summary>
public class TerminalDriftTests
{
    private static readonly TuiColor Ink = new(200, 200, 200);
    private static readonly TuiColor Paper = new(10, 10, 40);

    private static bool IsControl(char c) => c < ' ' || (c >= '\u007f' && c <= '\u009f');

    // ---- legacy 16-colour renderer -----------------------------------------------------------

    [Fact]
    public void Legacy_ControlCharacters_AreWrittenAsBlanks()
    {
        var console = new RecordingConsole(8, 1);
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(8, 1);
        buffer.DrawString(0, 0, "a\tb\u007fc\u0085d\0", ConsoleColor.White, ConsoleColor.Black);

        renderer.Render(buffer);

        Assert.DoesNotContain(console.Writes, write => write.Any(IsControl));
        Assert.Equal("a b c d ", string.Concat(console.Writes));
    }

    [Fact]
    public void Legacy_AfterAWideCharacter_TheNextCellIsPositionedExplicitly()
    {
        var console = new RecordingConsole(5, 1);
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(5, 1);
        buffer.DrawString(0, 0, "x\u65e5yz|", ConsoleColor.White, ConsoleColor.Black);

        renderer.Render(buffer);

        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(0, 0), new ForegroundOp(ConsoleColor.White), new BackgroundOp(ConsoleColor.Black), new WriteOp("x\u65e5"),
            new CursorOp(2, 0), new WriteOp("yz|"),
            new ResetColorOp(),
        }, console.Ops);
    }

    [Fact]
    public void Legacy_SurrogatePair_IsWrittenInOneChunk()
    {
        var console = new RecordingConsole(4, 1);
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(4, 1);
        buffer.DrawString(0, 0, "a\ud83d\ude00b", ConsoleColor.White, ConsoleColor.Black);

        renderer.Render(buffer);

        Assert.Equal(new[] { "a\ud83d\ude00", "b" }, console.Writes);
        Assert.Contains(new CursorOp(3, 0), console.Ops);
    }

    [Fact]
    public void Legacy_ChangingOnlyTheLowHalfOfAnEmoji_ResendsTheWholePair()
    {
        var console = new RecordingConsole(3, 1);
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(3, 1);
        buffer.DrawString(0, 0, "\ud83d\ude00!", ConsoleColor.White, ConsoleColor.Black);
        renderer.Render(buffer);
        console.Clear();

        // U+1F603 shares U+1F600's high surrogate: only the low half of the cell pair changes.
        buffer.DrawString(0, 0, "\ud83d\ude03", ConsoleColor.White, ConsoleColor.Black);
        renderer.Render(buffer);

        Assert.Equal(new[] { "\ud83d\ude03" }, console.Writes);
    }

    // ---- truecolor ANSI renderer -------------------------------------------------------------

    private static string Render(AnsiTrueColorRenderer renderer, StringWriter output, VirtualBuffer buffer)
    {
        output.GetStringBuilder().Clear();
        renderer.Render(buffer);
        return output.ToString();
    }

    [Fact]
    public void Ansi_ControlCharacters_AreSentAsBlanks()
    {
        var output = new StringWriter();
        var buffer = new VirtualBuffer(8, 1);
        buffer.DrawString(0, 0, "a\tb\u007fc\u0085d\0", Ink, Paper);

        string stream = Render(new AnsiTrueColorRenderer(output), output, buffer);

        Assert.Equal(Ansi.Run(0, 0, Ink, Paper, "a b c d "), stream);
    }

    [Fact]
    public void Ansi_AfterAWideCharacter_TheNextCellIsPositionedExplicitly()
    {
        var output = new StringWriter();
        var buffer = new VirtualBuffer(5, 1);
        buffer.DrawString(0, 0, "x\u65e5yz|", Ink, Paper);

        string stream = Render(new AnsiTrueColorRenderer(output), output, buffer);

        Assert.Equal(Ansi.Run(0, 0, Ink, Paper, "x\u65e5") + Ansi.CursorTo(1, 3) + "yz|", stream);
    }

    [Fact]
    public void Ansi_SurrogatePair_GoesOutBackToBack()
    {
        var output = new StringWriter();
        var buffer = new VirtualBuffer(4, 1);
        buffer.DrawString(0, 0, "a\ud83d\ude00b", Ink, Paper);

        string stream = Render(new AnsiTrueColorRenderer(output), output, buffer);

        Assert.Equal(Ansi.Run(0, 0, Ink, Paper, "a\ud83d\ude00") + Ansi.CursorTo(1, 4) + "b", stream);
    }

    [Fact]
    public void Ansi_UnchangedCellAfterAWideCharacter_IsRepaintedOverItsRightHalf()
    {
        var output = new StringWriter();
        var renderer = new AnsiTrueColorRenderer(output);
        var screen = new AnsiScreen(4, 1);
        var buffer = new VirtualBuffer(4, 1);
        buffer.DrawString(0, 0, "ab|.", Ink, Paper);
        screen.Apply(Render(renderer, output, buffer));

        // Only the first cell changes, to a wide ideograph whose right half lands on 'b'.
        buffer.SetPixel(0, 0, '\u65e5', Ink, Paper);
        screen.Apply(Render(renderer, output, buffer));

        Assert.Equal('b', screen[1, 0].Character);
        Assert.Equal('|', screen[2, 0].Character);
        Assert.Equal('.', screen[3, 0].Character);
    }

    // ---- a markdown code block inside a scrolled container -----------------------------------

    private const int Width = 40;
    private const int Height = 12;

    /// <summary>
    /// The demo application's shape: markdown in a fixed-size ScrollViewer with a visible
    /// vertical bar. The fenced code below the fold mixes tab indentation, a CJK comment, an
    /// emoji and a combining accent.
    /// </summary>
    private static (ScrollViewer Viewer, ControlTestHost Host) MarkdownInViewer()
    {
        var markdown = new StringBuilder();
        markdown.Append("# Notes\n\nSome prose before the code.\n\n");
        for (int i = 0; i < 4; i++)
            markdown.Append("Leading line ").Append(i).Append(".\n\n");
        markdown.Append("```csharp\nclass Greeter\n{\n");
        markdown.Append("\tvoid Hi() // \u65e5\u672c\u8a9e\n");
        markdown.Append("\t{\n\t\tSay(\"\ud83d\ude00 cafe\u0301\");\n\t}\n}\n```\n\n");
        for (int i = 0; i < 8; i++)
            markdown.Append("Trailing line ").Append(i).Append(".\n\n");

        var viewer = new ScrollViewer
        {
            Width = Width,
            Height = Height,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            Content = new MarkdownView { Text = markdown.ToString() }
        };
        return (viewer, new ControlTestHost(viewer, Width, Height));
    }

    /// <summary>Renders the first frame, then wheels to the end and back, one notch per frame.</summary>
    private static int ForEachScrollPosition(ScrollViewer viewer, ControlTestHost host, Action<VirtualBuffer> check)
    {
        int frames = 1;
        check(host.RenderFrame());
        foreach (int direction in new[] { -1, 1 })
        {
            for (int guard = 0; guard < 100; guard++)
            {
                int before = viewer.VerticalOffset;
                host.MouseWheel(5, 5, direction * MouseWheelEventArgs.WheelNotch);
                if (viewer.VerticalOffset == before) break;
                check(host.RenderFrame());
                frames++;
            }
        }
        return frames;
    }

    /// <summary>
    /// Every cell must show its own glyph, except a cell holding a character a terminal does
    /// not print one column wide: a wide ideograph gives up its cell to the one after it, and a
    /// combining mark has no column of its own.
    /// </summary>
    private static void AssertScreenShowsFrame(VirtualBuffer frame, Func<int, int, char> shown, int offset)
    {
        for (int y = 0; y < frame.Height; y++)
        {
            for (int x = 0; x < frame.Width; x++)
            {
                char want = frame.GetPixel(x, y).Character;
                if (TerminalColumns.Of(want) != 1) continue;

                char expected = CellGlyph.ToPrintable(want);
                char got = shown(x, y);
                Assert.True(expected == got,
                    $"At scroll offset {offset}, cell ({x},{y}) should show '{expected}' but the terminal shows '{got}'.");
            }
        }
    }

    [Fact]
    public void MarkdownCode_StaysInItsColumns_OnTheTruecolorRenderer()
    {
        var (viewer, host) = MarkdownInViewer();
        var output = new StringWriter();
        var renderer = new AnsiTrueColorRenderer(output);
        var screen = new AnsiScreen(Width, Height);
        bool sawCode = false;

        int frames = ForEachScrollPosition(viewer, host, frame =>
        {
            sawCode |= VirtualBufferAssertions.GetText(frame).Contains("Greeter");
            screen.Apply(Render(renderer, output, frame));
            AssertScreenShowsFrame(frame, (x, y) => screen[x, y].Character, viewer.VerticalOffset);
        });

        Assert.True(sawCode, "the code block never scrolled into view");
        Assert.True(frames > 4, $"expected to scroll through several frames, got {frames}");
    }

    [Fact]
    public void MarkdownCode_StaysInItsColumns_OnTheLegacyRenderer()
    {
        var (viewer, host) = MarkdownInViewer();
        var console = new RecordingConsole(Width, Height);
        var renderer = new ConsoleRenderer(console);
        var screen = new ConsoleScreen(Width, Height);
        bool sawCode = false;

        ForEachScrollPosition(viewer, host, frame =>
        {
            sawCode |= VirtualBufferAssertions.GetText(frame).Contains("Greeter");
            console.Clear();
            renderer.Render(frame);
            screen.Apply(console.Ops);
            AssertScreenShowsFrame(frame, screen.CharAt, viewer.VerticalOffset);
        });

        Assert.True(sawCode, "the code block never scrolled into view");
    }
}
