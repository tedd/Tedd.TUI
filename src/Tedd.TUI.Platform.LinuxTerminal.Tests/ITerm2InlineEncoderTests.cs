namespace Tedd.TUI.Platform.LinuxTerminal.Tests;

public class ITerm2InlineEncoderTests
{
    private const string Osc1337 = "\e]1337;File=inline=1";
    private const string Bel = "\a";

    private static readonly byte[] PngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03 };

    [Fact]
    public void ITerm2Encoder_EmitsInlineEscape()
    {
        var encoder = new ITerm2InlineEncoder();
        var encoded = encoder.Encode(new GraphicPlacement
        {
            ImageData = PngBytes,
            CharWidth = 10,
            CharHeight = 5,
            MediaType = "image/png",
        });

        Assert.StartsWith("\x1b]1337;File=inline=1", encoded);
        Assert.EndsWith("\x07", encoded);
        Assert.Contains("width=10", encoded);
        Assert.Contains("height=5", encoded);
        Assert.Contains("type=image/png", encoded);
        Assert.Contains(System.Convert.ToBase64String(PngBytes), encoded);
        Assert.Equal("iterm2", encoder.Protocol);
    }

    [Fact]
    public void Payload_IsExactlyTheInlineFileSequence()
    {
        var encoded = new ITerm2InlineEncoder().Encode(new GraphicPlacement
        {
            ImageData = PngBytes,
            CharWidth = 10,
            CharHeight = 5,
            MediaType = "image/png",
        });

        Assert.Equal(Osc1337 + ";width=10;height=5;type=image/png:" + Convert.ToBase64String(PngBytes) + Bel, encoded);
    }

    [Fact]
    public void MissingSizeAndType_OmitTheirKeys()
    {
        var encoded = new ITerm2InlineEncoder().Encode(new GraphicPlacement { ImageData = PngBytes });

        Assert.Equal(Osc1337 + ":" + Convert.ToBase64String(PngBytes) + Bel, encoded);
    }

    [Fact]
    public void NoBytes_ReturnsEmpty()
    {
        Assert.Equal(string.Empty, new ITerm2InlineEncoder().Encode(new GraphicPlacement { CharWidth = 3, CharHeight = 3 }));
        Assert.Equal(string.Empty, new ITerm2InlineEncoder().Encode(new GraphicPlacement { ImageData = Array.Empty<byte>() }));
    }
}
