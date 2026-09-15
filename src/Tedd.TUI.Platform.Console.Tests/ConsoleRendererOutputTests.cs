using System.Text;
using Tedd.TUI.Platform.Console.Tests.TestInfrastructure;
using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.Console.Tests;

/// <summary>
/// What <see cref="ConsoleRenderer"/> actually sends to the console for a frame: the exact
/// sequence of cursor moves, colour changes and text chunks, as recorded by
/// <see cref="RecordingConsole"/>. Control-tree scenes are checked by replaying the recorded
/// operations, frame by frame, onto a <see cref="ConsoleScreen"/>.
/// </summary>
public class ConsoleRendererOutputTests
{
    private static readonly ConsoleOp Reset = new ResetColorOp();

    /// <summary>Three rows "abcdef" / "ghijkl" / "mnopqr", all white on black.</summary>
    private static VirtualBuffer SixByThree()
    {
        var buffer = new VirtualBuffer(6, 3);
        buffer.DrawString(0, 0, "abcdef", ConsoleColor.White, ConsoleColor.Black);
        buffer.DrawString(0, 1, "ghijkl", ConsoleColor.White, ConsoleColor.Black);
        buffer.DrawString(0, 2, "mnopqr", ConsoleColor.White, ConsoleColor.Black);
        return buffer;
    }

    [Fact]
    public void Constructor_HidesTheCursorAndSwitchesToUtf8()
    {
        var console = new RecordingConsole(6, 3) { CursorVisible = true, OutputEncoding = Encoding.Latin1 };

        _ = new ConsoleRenderer(console);

        Assert.False(console.CursorVisible);
        Assert.Equal(Encoding.UTF8, console.OutputEncoding);
        Assert.Empty(console.Ops);
    }

    [Fact]
    public void FirstFrame_WritesEveryRowAsOneChunkAndSetsColoursOnce()
    {
        var console = new RecordingConsole(6, 3);
        var renderer = new ConsoleRenderer(console);

        renderer.Render(SixByThree());

        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(0, 0), new ForegroundOp(ConsoleColor.White), new BackgroundOp(ConsoleColor.Black), new WriteOp("abcdef"),
            new CursorOp(0, 1), new WriteOp("ghijkl"),
            new CursorOp(0, 2), new WriteOp("mnopqr"),
            Reset,
        }, console.Ops);
    }

    [Fact]
    public void IdenticalFrame_WritesNoTextAndMovesNothing()
    {
        var console = new RecordingConsole(6, 3);
        var renderer = new ConsoleRenderer(console);
        var buffer = SixByThree();
        renderer.Render(buffer);
        console.Clear();

        renderer.Render(buffer);

        // The colour reset at the end of a frame is unconditional; nothing else is sent.
        Assert.Equal(new[] { Reset }, console.Ops);
    }

    [Fact]
    public void SingleChangedCell_RewritesOnlyThatCell()
    {
        var console = new RecordingConsole(6, 3);
        var renderer = new ConsoleRenderer(console);
        var buffer = SixByThree();
        renderer.Render(buffer);
        console.Clear();

        buffer.SetPixel(3, 1, 'X', ConsoleColor.White, ConsoleColor.Black);
        renderer.Render(buffer);

        // Colours are restated because the renderer does not trust the console's state
        // to have survived between frames.
        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(3, 1), new ForegroundOp(ConsoleColor.White), new BackgroundOp(ConsoleColor.Black), new WriteOp("X"),
            Reset,
        }, console.Ops);
    }

    [Fact]
    public void ColourChange_SplitsTheRowIntoChunksWithoutMovingTheCursor()
    {
        var console = new RecordingConsole(4, 1);
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(4, 1);
        buffer.DrawString(0, 0, "AB", ConsoleColor.Red, ConsoleColor.Black);
        buffer.DrawString(2, 0, "CD", ConsoleColor.Green, ConsoleColor.Black);

        renderer.Render(buffer);

        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(0, 0), new ForegroundOp(ConsoleColor.Red), new BackgroundOp(ConsoleColor.Black), new WriteOp("AB"),
            new ForegroundOp(ConsoleColor.Green), new WriteOp("CD"), // cursor already sits at column 2; background unchanged
            Reset,
        }, console.Ops);
    }

    [Fact]
    public void UnchangedCellsBetweenChanges_SplitTheChunks()
    {
        var console = new RecordingConsole(6, 3);
        var renderer = new ConsoleRenderer(console);
        var buffer = SixByThree();
        renderer.Render(buffer);
        console.Clear();

        buffer.SetPixel(1, 0, 'x', ConsoleColor.White, ConsoleColor.Black);
        buffer.SetPixel(4, 0, 'y', ConsoleColor.White, ConsoleColor.Black);
        renderer.Render(buffer);

        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(1, 0), new ForegroundOp(ConsoleColor.White), new BackgroundOp(ConsoleColor.Black), new WriteOp("x"),
            new CursorOp(4, 0), new WriteOp("y"),
            Reset,
        }, console.Ops);
    }

    [Theory]
    [InlineData(10, 20, 30, ConsoleColor.Black)]
    [InlineData(250, 5, 5, ConsoleColor.Red)]
    [InlineData(120, 0, 0, ConsoleColor.DarkRed)]
    [InlineData(255, 255, 0, ConsoleColor.Yellow)]
    [InlineData(128, 128, 128, ConsoleColor.DarkGray)]
    [InlineData(192, 192, 192, ConsoleColor.Gray)]
    [InlineData(0, 100, 0, ConsoleColor.DarkGreen)]
    [InlineData(0, 0, 139, ConsoleColor.DarkBlue)]
    [InlineData(0, 255, 255, ConsoleColor.Cyan)]
    [InlineData(255, 0, 255, ConsoleColor.Magenta)]
    [InlineData(255, 255, 255, ConsoleColor.White)]
    public void TruecolorForeground_IsQuantizedToTheNearestConsoleColour(int r, int g, int b, ConsoleColor expected)
    {
        var console = new RecordingConsole(1, 1);
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(1, 1);
        buffer.SetPixel(0, 0, '#', new TuiColor((byte)r, (byte)g, (byte)b), TuiColor.Black);

        renderer.Render(buffer);

        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(0, 0), new ForegroundOp(expected), new BackgroundOp(ConsoleColor.Black), new WriteOp("#"),
            Reset,
        }, console.Ops);
    }

    [Fact]
    public void TruecolorBackground_IsQuantizedToo()
    {
        var console = new RecordingConsole(2, 1);
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(2, 1);
        buffer.SetPixel(0, 0, 'a', new TuiColor(255, 255, 255), new TuiColor(10, 10, 10));
        buffer.SetPixel(1, 0, 'b', new TuiColor(0, 0, 0), new TuiColor(200, 200, 200));

        renderer.Render(buffer);

        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(0, 0), new ForegroundOp(ConsoleColor.White), new BackgroundOp(ConsoleColor.Black), new WriteOp("a"),
            new ForegroundOp(ConsoleColor.Black), new BackgroundOp(ConsoleColor.Gray), new WriteOp("b"),
            Reset,
        }, console.Ops);
    }

    [Fact]
    public void BufferLargerThanTheConsoleWindow_IsClippedToTheWindow()
    {
        var console = new RecordingConsole(10, 2);
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(20, 5);
        for (int y = 0; y < 5; y++)
        {
            buffer.DrawString(0, y, new string((char)('0' + y), 20), ConsoleColor.White, ConsoleColor.Black);
        }

        renderer.Render(buffer);

        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(0, 0), new ForegroundOp(ConsoleColor.White), new BackgroundOp(ConsoleColor.Black), new WriteOp("0000000000"),
            new CursorOp(0, 1), new WriteOp("1111111111"),
            Reset,
        }, console.Ops);
    }

    [Fact]
    public void ConsoleBufferSmallerThanTheWindow_ClipsToTheBuffer()
    {
        var console = new RecordingConsole(20, 5) { BufferWidth = 10, BufferHeight = 2 };
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(20, 5);
        for (int y = 0; y < 5; y++)
        {
            buffer.DrawString(0, y, new string((char)('0' + y), 20), ConsoleColor.White, ConsoleColor.Black);
        }

        renderer.Render(buffer);

        Assert.Equal(new[] { "0000000000", "1111111111" }, console.Writes);
        Assert.Equal(new[] { new CursorOp(0, 0), new CursorOp(0, 1) }, console.Ops.OfType<CursorOp>());
    }

    [Fact]
    public void ConsoleResize_ForcesAFullRedrawAtTheNewSize()
    {
        var console = new RecordingConsole(4, 1);
        var renderer = new ConsoleRenderer(console);
        var buffer = new VirtualBuffer(6, 1);
        buffer.DrawString(0, 0, "abcdef", ConsoleColor.White, ConsoleColor.Black);
        renderer.Render(buffer);
        Assert.Equal(new[] { "abcd" }, console.Writes);
        console.Clear();

        console.WindowWidth = console.BufferWidth = 6;
        renderer.Render(buffer);

        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(0, 0), new ForegroundOp(ConsoleColor.White), new BackgroundOp(ConsoleColor.Black), new WriteOp("abcdef"),
            Reset,
        }, console.Ops);
    }

    // ---- real control trees -------------------------------------------------------------

    [Fact]
    public void BorderedTextBlock_FirstFrame_WritesEachRowAsOneChunk()
    {
        var frame = Scenes.BorderedText().Render();
        VirtualBufferAssertions.EqualText(
            Scenes.BorderedTextRow0 + "\n" + Scenes.BorderedTextRow1 + "\n" + Scenes.BorderedTextRow2, frame);
        var console = new RecordingConsole(12, 3);
        var renderer = new ConsoleRenderer(console);

        renderer.Render(frame);

        Assert.Equal(new ConsoleOp[]
        {
            new CursorOp(0, 0), new ForegroundOp(ConsoleColor.White), new BackgroundOp(ConsoleColor.Black), new WriteOp(Scenes.BorderedTextRow0),
            new CursorOp(0, 1), new WriteOp(Scenes.BorderedTextRow1),
            new CursorOp(0, 2), new WriteOp(Scenes.BorderedTextRow2),
            Reset,
        }, console.Ops);
    }

    [Fact]
    public void ScrollViewer_Wheel_RewritesOnlyTheCellsThatChanged()
    {
        var host = Scenes.ScrollableLines();
        var console = new RecordingConsole(host.Width, host.Height);
        var renderer = new ConsoleRenderer(console);
        var screen = new ConsoleScreen(host.Width, host.Height);

        // First frame: the whole (unknown) console must be painted.
        var before = host.Render();
        renderer.Render(before);
        screen.Apply(console.Ops);
        screen.AssertMatches(before);
        Assert.Equal(before.Width * before.Height, screen.PrintedChars);
        console.Clear();
        screen.ResetCounters();

        host.MouseWheel(1, 1, -MouseWheelEventArgs.WheelNotch);
        var after = host.Render();
        Assert.NotEqual(FrameDiff.RowText(before, 0), FrameDiff.RowText(after, 0)); // the content scrolled

        renderer.Render(after);

        screen.Apply(console.Ops);
        screen.AssertMatches(after);
        Assert.Equal(FrameDiff.ChangedCells(before, after), screen.PrintedChars);
        Assert.Equal(FrameDiff.ChangedRows(before, after), screen.TouchedRows);
        Assert.True(screen.PrintedChars < after.Width * after.Height, "scrolling must not repaint the whole screen");
    }

    [Fact]
    public void Button_Click_RewritesOnlyTheButtonRows()
    {
        var (host, button) = Scenes.ButtonUnderHeader();
        var console = new RecordingConsole(host.Width, host.Height);
        var renderer = new ConsoleRenderer(console);
        var screen = new ConsoleScreen(host.Width, host.Height);

        var before = host.Render();
        renderer.Render(before);
        screen.Apply(console.Ops);
        screen.AssertMatches(before);
        console.Clear();
        screen.ResetCounters();

        host.Click(button, 0, 0);
        var after = host.Render();
        var changedRows = FrameDiff.ChangedRows(before, after);
        Assert.NotEmpty(changedRows);
        Assert.DoesNotContain(0, changedRows); // the header row is untouched by the click

        renderer.Render(after);

        screen.Apply(console.Ops);
        screen.AssertMatches(after);
        Assert.Equal(changedRows, screen.TouchedRows);
        Assert.Equal(FrameDiff.ChangedCells(before, after), screen.PrintedChars);
    }
}
