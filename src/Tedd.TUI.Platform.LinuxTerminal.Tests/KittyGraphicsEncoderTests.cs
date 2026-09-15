namespace Tedd.TUI.Platform.LinuxTerminal.Tests;

public class KittyGraphicsEncoderTests
{
    private const string Apc = "\e_G";
    private const string St = "\e\\";

    private static readonly byte[] PngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03 };

    [Fact]
    public void KittyEncoder_EmitsChunkedBase64()
    {
        var encoder = new KittyGraphicsEncoder();
        var encoded = encoder.Encode(new GraphicPlacement
        {
            ImageData = PngBytes,
            CharWidth = 4,
            CharHeight = 2,
        });

        Assert.StartsWith("\x1b_G", encoded);
        Assert.EndsWith("\x1b\\", encoded);
        Assert.Contains("a=T,f=100", encoded);
        Assert.Contains("c=4", encoded);
        Assert.Contains("r=2", encoded);
        Assert.Contains(System.Convert.ToBase64String(PngBytes), encoded);
        Assert.Equal("kitty", encoder.Protocol);
    }

    [Fact]
    public void KittyEncoder_NoBytes_ReturnsEmpty()
    {
        var encoded = new KittyGraphicsEncoder().Encode(new GraphicPlacement());
        Assert.Equal(string.Empty, encoded);
    }

    [Fact]
    public void SmallImage_IsOneTransmitAndDisplayCommand()
    {
        var encoded = new KittyGraphicsEncoder().Encode(new GraphicPlacement
        {
            ImageData = PngBytes,
            CharWidth = 4,
            CharHeight = 2,
        });

        Assert.Equal(Apc + "a=T,f=100,c=4,r=2,m=0;" + Convert.ToBase64String(PngBytes) + St, encoded);
    }

    [Fact]
    public void ZeroCellSize_OmitsTheColumnAndRowKeys()
    {
        var encoded = new KittyGraphicsEncoder().Encode(new GraphicPlacement { ImageData = PngBytes });

        Assert.Equal(Apc + "a=T,f=100,m=0;" + Convert.ToBase64String(PngBytes) + St, encoded);
    }

    [Fact]
    public void LargeImage_IsSplitInto4096CharacterChunks()
    {
        var data = new byte[4000];
        for (int i = 0; i < data.Length; i++) data[i] = (byte)i;
        var base64 = Convert.ToBase64String(data);
        Assert.Equal(5336, base64.Length); // ceil(4000 / 3) * 4

        var encoded = new KittyGraphicsEncoder().Encode(new GraphicPlacement
        {
            ImageData = data,
            CharWidth = 1,
            CharHeight = 1,
        });

        Assert.Equal(
            Apc + "a=T,f=100,c=1,r=1,m=1;" + base64.Substring(0, 4096) + St +
            Apc + "m=0;" + base64.Substring(4096) + St,
            encoded);
    }
}
