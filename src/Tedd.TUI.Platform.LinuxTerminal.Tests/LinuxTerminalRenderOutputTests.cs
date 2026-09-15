using Tedd.TUI.Platform.Console;
using Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.LinuxTerminal.Tests;

/// <summary>
/// The VT byte stream <see cref="LinuxTerminalPlatform"/>'s renderer emits for rendered
/// scenes. The shared expectations live in <see cref="AnsiRenderOutputContract"/>; this
/// class adds the Kitty and iTerm2 image emission.
/// </summary>
[Collection(ConsoleOutCollection.Name)]
public class LinuxTerminalRenderOutputTests : AnsiRenderOutputContract
{
    private static readonly byte[] PngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3 };

    protected override ITuiPlatform CreatePlatform(TerminalProfile profile) => new LinuxTerminalPlatform(profile);

    protected override TerminalImageProtocol GraphicsProtocol => TerminalImageProtocol.Kitty;

    private static VirtualBuffer SixByThreeWith(GraphicPlacement placement) =>
        new(6, 3) { Graphics = new List<GraphicPlacement> { placement } };

    /// <summary>The text part of a blank 6x3 first frame: three runs of six spaces, white on black.</summary>
    private static readonly string BlankSixByThree =
        Ansi.Run(0, 0, TuiColor.White, TuiColor.Black, "      ") +
        Ansi.CursorTo(2, 1) + "      " +
        Ansi.CursorTo(3, 1) + "      ";

    private static GraphicPlacement ThreeByTwoImageAt(int charX, int charY) => new()
    {
        CharX = charX,
        CharY = charY,
        CharWidth = 3,
        CharHeight = 2,
        ImageData = PngBytes,
        MediaType = "image/png",
    };

    [Fact]
    public void GraphicPlacement_IsEmittedAsAKittyTransmissionAtItsCell()
    {
        using var session = Start(TerminalImageProtocol.Kitty);

        session.Renderer.Render(SixByThreeWith(ThreeByTwoImageAt(2, 1)));

        string kitty = "\e_Ga=T,f=100,c=3,r=2,m=0;" + Convert.ToBase64String(PngBytes) + "\e\\";
        Assert.Equal(BlankSixByThree + Ansi.CursorTo(2, 3) + kitty, session.Output);
    }

    [Fact]
    public void GraphicPlacement_IsEmittedAsAnITerm2InlineImageAtItsCell()
    {
        using var session = Start(TerminalImageProtocol.ITerm2);

        session.Renderer.Render(SixByThreeWith(ThreeByTwoImageAt(2, 1)));

        string iterm2 = "\e]1337;File=inline=1;width=3;height=2;type=image/png:" + Convert.ToBase64String(PngBytes) + "\a";
        Assert.Equal(BlankSixByThree + Ansi.CursorTo(2, 3) + iterm2, session.Output);
    }
}
