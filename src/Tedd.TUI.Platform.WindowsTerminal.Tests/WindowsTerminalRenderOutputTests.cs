using Tedd.TUI.Platform.Console;
using Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.WindowsTerminal.Tests;

/// <summary>
/// The VT byte stream <see cref="WindowsTerminalPlatform"/>'s renderer emits for rendered
/// scenes. The shared expectations live in <see cref="AnsiRenderOutputContract"/>; this
/// class adds the Sixel-specific image emission.
/// </summary>
[Collection(ConsoleOutCollection.Name)]
public class WindowsTerminalRenderOutputTests : AnsiRenderOutputContract
{
    protected override ITuiPlatform CreatePlatform(TerminalProfile profile) => new WindowsTerminalPlatform(profile);

    protected override TerminalImageProtocol GraphicsProtocol => TerminalImageProtocol.Sixel;

    [Fact]
    public void GraphicPlacement_IsEmittedAsSixelAtItsCell()
    {
        using var session = Start(TerminalImageProtocol.Sixel);
        var placement = new GraphicPlacement
        {
            CharX = 1,
            CharY = 1,
            CharWidth = 1,
            CharHeight = 1,
            Pixels = new byte[] { 255, 0, 0, 255 },
            PixelWidth = 1,
            PixelHeight = 1,
        };
        var buffer = new VirtualBuffer(3, 2) { Graphics = new List<GraphicPlacement> { placement } };

        session.Renderer.Render(buffer);

        string text = Ansi.Run(0, 0, TuiColor.White, TuiColor.Black, "   ") + Ansi.CursorTo(2, 1) + "   ";
        string sixel = SixelEncoderCore.EncodePixels(placement.Pixels, 1, 1);
        Assert.StartsWith("\eP", sixel);
        Assert.EndsWith("\e\\", sixel);
        Assert.Equal(text + Ansi.CursorTo(2, 2) + sixel, session.Output);
    }
}
