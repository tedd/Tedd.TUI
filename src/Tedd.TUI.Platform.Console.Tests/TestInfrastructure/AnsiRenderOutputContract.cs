// Shared terminal test infrastructure. Tedd.TUI.Platform.WindowsTerminal.Tests and
// Tedd.TUI.Platform.LinuxTerminal.Tests link this file (see their .csproj).
using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

/// <summary>
/// The escape stream a truecolor terminal platform must produce for a rendered scene. Both
/// <c>WindowsTerminalPlatform</c> and <c>LinuxTerminalPlatform</c> hand out an
/// <see cref="AnsiTrueColorRenderer"/> bound to <c>System.Console.Out</c>, so each test
/// project subclasses this with its own platform factory and the image protocol its
/// platform turns into a real encoder. Subclasses must live in a collection that
/// serializes <c>Console.Out</c> swaps.
/// </summary>
public abstract class AnsiRenderOutputContract
{
    protected static readonly TuiColor Ink = new(10, 20, 30);
    protected static readonly TuiColor Paper = new(40, 50, 60);
    protected static readonly TuiColor Accent = new(200, 100, 0);

    /// <summary>Constructs the platform under test for <paramref name="profile"/>.</summary>
    protected abstract ITuiPlatform CreatePlatform(TerminalProfile profile);

    /// <summary>An image protocol the platform turns into a real <see cref="IImageProtocolEncoder"/>.</summary>
    protected abstract TerminalImageProtocol GraphicsProtocol { get; }

    /// <summary>
    /// Captures <c>Console.Out</c> and only then asks the platform for its renderer, so the
    /// renderer (which binds <c>Console.Out</c> when constructed) writes into the capture.
    /// </summary>
    protected sealed class RenderSession : IDisposable
    {
        private readonly ConsoleOutCapture _capture;

        public RenderSession(Func<TerminalProfile, ITuiPlatform> createPlatform, TerminalProfile profile)
        {
            _capture = new ConsoleOutCapture();
            Platform = createPlatform(profile);
            Renderer = Platform.CreateRenderer();
        }

        public ITuiPlatform Platform { get; }
        public IRenderer Renderer { get; }

        /// <summary>Everything the renderer wrote since the session started or the last <see cref="ClearOutput"/>.</summary>
        public string Output => _capture.Text;

        public void ClearOutput() => _capture.Clear();

        public void Dispose()
        {
            Platform.Dispose();
            _capture.Dispose();
        }
    }

    protected RenderSession Start(TerminalImageProtocol protocol = TerminalImageProtocol.None) =>
        new(CreatePlatform, new TerminalProfile { SupportsTrueColor = true, ImageProtocol = protocol });

    /// <summary>
    /// <code>
    /// abc   Ink on Paper
    /// def   'd' Ink on Paper, "ef" Accent on Paper
    /// </code>
    /// </summary>
    private static VirtualBuffer ThreeByTwo()
    {
        var buffer = new VirtualBuffer(3, 2);
        buffer.DrawString(0, 0, "abc", Ink, Paper);
        buffer.DrawString(0, 1, "d", Ink, Paper);
        buffer.DrawString(1, 1, "ef", Accent, Paper);
        return buffer;
    }

    [Fact]
    public void Renderer_IsAnAnsiTrueColorRendererWritingToConsoleOut()
    {
        using var session = Start();
        Assert.IsType<AnsiTrueColorRenderer>(session.Renderer);
        Assert.Same(session.Renderer, session.Platform.CreateRenderer());

        var buffer = new VirtualBuffer(1, 1);
        buffer.SetPixel(0, 0, 'x', Ink, Paper);
        session.Renderer.Render(buffer);

        Assert.Equal(Ansi.Run(0, 0, Ink, Paper, "x"), session.Output);
    }

    [Fact]
    public void FirstFrame_EmitsCursorMoveThenTruecolorSgrThenText()
    {
        using var session = Start();

        session.Renderer.Render(ThreeByTwo());

        Assert.Equal(
            Ansi.Run(0, 0, Ink, Paper, "abc") +
            // Same colours as the previous run: a new row still starts with a cursor move, but no SGR.
            Ansi.CursorTo(2, 1) + "d" +
            // Colour change mid-row: new run, and only the foreground is restated.
            Ansi.CursorTo(2, 2) + Ansi.Fg(Accent) + "ef",
            session.Output);
    }

    [Fact]
    public void UnchangedFrame_EmitsNothing()
    {
        using var session = Start();
        var buffer = ThreeByTwo();
        session.Renderer.Render(buffer);
        session.ClearOutput();

        session.Renderer.Render(buffer);

        Assert.Equal(string.Empty, session.Output);
    }

    [Fact]
    public void ChangedCell_EmitsOnlyThatCell()
    {
        using var session = Start();
        var buffer = ThreeByTwo();
        session.Renderer.Render(buffer);
        session.ClearOutput();

        buffer.SetPixel(2, 1, 'X', Ink, Paper); // was 'f' in Accent; the background is unchanged

        session.Renderer.Render(buffer);

        Assert.Equal(Ansi.CursorTo(2, 3) + Ansi.Fg(Ink) + "X", session.Output);
    }

    [Fact]
    public void ChangesOnSeparateRows_EmitOneRunPerRowWithoutRepeatingColours()
    {
        using var session = Start();
        var buffer = ThreeByTwo();
        session.Renderer.Render(buffer);
        session.ClearOutput();

        // The stream's current colours are Accent on Paper after the first frame.
        buffer.SetPixel(0, 0, 'Q', Accent, Paper);
        buffer.SetPixel(2, 1, 'Z', Accent, Paper);

        session.Renderer.Render(buffer);

        Assert.Equal(Ansi.CursorTo(1, 1) + "Q" + Ansi.CursorTo(2, 3) + "Z", session.Output);
    }

    [Fact]
    public void TextBlocks_FirstFrame_IsExact()
    {
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(new TextBlock { Text = "Hello", Foreground = Ink, Background = Paper });
        stack.Children.Add(new TextBlock { Text = "World", Foreground = Accent, Background = Paper });
        var host = new ControlTestHost(stack, 5, 2);
        var frame = host.Render();
        VirtualBufferAssertions.EqualText("Hello\nWorld", frame);

        using var session = Start();
        session.Renderer.Render(frame);

        Assert.Equal(
            Ansi.Run(0, 0, Ink, Paper, "Hello") + Ansi.CursorTo(2, 1) + Ansi.Fg(Accent) + "World",
            session.Output);
    }

    [Fact]
    public void BorderedText_FirstFrame_IsOneRunPerRow()
    {
        var frame = Scenes.BorderedText().Render();
        VirtualBufferAssertions.EqualText(
            Scenes.BorderedTextRow0 + "\n" + Scenes.BorderedTextRow1 + "\n" + Scenes.BorderedTextRow2, frame);

        using var session = Start();
        session.Renderer.Render(frame);

        Assert.Equal(
            Ansi.Run(0, 0, TuiColor.White, TuiColor.Black, Scenes.BorderedTextRow0) +
            Ansi.CursorTo(2, 1) + Scenes.BorderedTextRow1 +
            Ansi.CursorTo(3, 1) + Scenes.BorderedTextRow2,
            session.Output);
    }

    [Fact]
    public void ScrollViewer_Wheel_EmitsOnlyTheCellsThatChanged()
    {
        var host = Scenes.ScrollableLines();
        using var session = Start();
        var screen = new AnsiScreen(host.Width, host.Height);

        // First frame: the whole (unknown) screen must be painted.
        var before = host.Render();
        session.Renderer.Render(before);
        screen.Apply(session.Output);
        screen.AssertMatches(before);
        Assert.Equal(before.Width * before.Height, screen.PrintedChars);
        session.ClearOutput();
        screen.ResetCounters();

        host.MouseWheel(1, 1, -MouseWheelEventArgs.WheelNotch);
        var after = host.Render();
        Assert.NotEqual(FrameDiff.RowText(before, 0), FrameDiff.RowText(after, 0)); // the content scrolled

        session.Renderer.Render(after);

        screen.Apply(session.Output);
        screen.AssertMatches(after);
        Assert.Equal(FrameDiff.ChangedCells(before, after), screen.PrintedChars);
        Assert.Equal(FrameDiff.ChangedRows(before, after), screen.TouchedRows);
        Assert.True(screen.PrintedChars < after.Width * after.Height, "scrolling must not repaint the whole screen");
    }

    [Fact]
    public void Button_Click_EmitsOnlyTheButtonRows()
    {
        var (host, button) = Scenes.ButtonUnderHeader();
        using var session = Start();
        var screen = new AnsiScreen(host.Width, host.Height);

        var before = host.Render();
        session.Renderer.Render(before);
        screen.Apply(session.Output);
        screen.AssertMatches(before);
        session.ClearOutput();
        screen.ResetCounters();

        host.Click(button, 0, 0);
        var after = host.Render();
        var changedRows = FrameDiff.ChangedRows(before, after);
        Assert.NotEmpty(changedRows);
        Assert.DoesNotContain(0, changedRows); // the header row is untouched by the click

        session.Renderer.Render(after);

        screen.Apply(session.Output);
        screen.AssertMatches(after);
        Assert.Equal(changedRows, screen.TouchedRows);
        Assert.Equal(FrameDiff.ChangedCells(before, after), screen.PrintedChars);
    }

    [Fact]
    public void GraphicPlacement_IsEmittedAtItsCellAfterTheText()
    {
        using var session = Start(GraphicsProtocol);
        var encoder = session.Platform.ImageEncoder;
        Assert.NotNull(encoder);
        Assert.Same(encoder, ((AnsiTrueColorRenderer)session.Renderer).ImageEncoder);

        var placement = SamplePlacement(charX: 1, charY: 0);
        var buffer = new VirtualBuffer(4, 2) { Graphics = new List<GraphicPlacement> { placement } };

        session.Renderer.Render(buffer);

        string text = Ansi.Run(0, 0, TuiColor.White, TuiColor.Black, "    ") + Ansi.CursorTo(2, 1) + "    ";
        string encoded = encoder.Encode(placement);
        Assert.NotEqual(string.Empty, encoded);
        Assert.Equal(text + Ansi.CursorTo(1, 2) + encoded, session.Output);

        // Same placement (same payload references) and no text change: nothing is re-sent.
        session.ClearOutput();
        session.Renderer.Render(buffer);
        Assert.Equal(string.Empty, session.Output);
    }

    private static GraphicPlacement SamplePlacement(int charX, int charY) => new()
    {
        CharX = charX,
        CharY = charY,
        CharWidth = 2,
        CharHeight = 1,
        ImageData = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 },
        MediaType = "image/png",
        Pixels = new byte[] { 255, 0, 0, 255, 0, 0, 255, 255 }, // red, blue
        PixelWidth = 2,
        PixelHeight = 1,
        Source = "sample.png",
    };

    [Fact]
    public void CharactersNotOneColumnWide_LeaveTheRestOfTheRowInItsColumns()
    {
        using var session = Start();
        var buffer = new VirtualBuffer(8, 2);
        buffer.DrawString(0, 0, "a\t\u65e5bcde|", Ink, Paper);  // a tab and a wide ideograph
        buffer.DrawString(0, 1, "ab\u0301cdef|", Ink, Paper);   // a combining accent

        session.Renderer.Render(buffer);
        var screen = new AnsiScreen(8, 2);
        screen.Apply(session.Output);

        // Replayed on a terminal that advances by display width. Without an explicit cursor move
        // the ideograph would push the first row past the right edge and the combining mark would
        // pull the second row one column left.
        Assert.Equal(' ', screen[1, 0].Character);
        foreach (int x in new[] { 0, 3, 4, 5, 6, 7 })
            Assert.Equal(buffer.GetPixel(x, 0).Character, screen[x, 0].Character);
        foreach (int x in new[] { 0, 1, 3, 4, 5, 6, 7 })
            Assert.Equal(buffer.GetPixel(x, 1).Character, screen[x, 1].Character);
    }
}
