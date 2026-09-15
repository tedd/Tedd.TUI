using Tedd.TUI.Platform.Console;
using Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.LinuxTerminal.Tests;

/// <summary>
/// Construction-time behaviour of <see cref="LinuxTerminalPlatform"/>. <c>Initialize()</c>
/// is only ever called where it returns immediately (on Windows), because on a unix host it
/// switches the real terminal to raw mode and the alternate screen.
/// </summary>
[Collection(ConsoleOutCollection.Name)] // several tests capture Console.Out
public class LinuxTerminalPlatformTests
{
    private static TerminalProfile Profile(TerminalImageProtocol protocol) => new()
    {
        SupportsTrueColor = true,
        IsUnixTerminal = true,
        ImageProtocol = protocol,
    };

    private static readonly GraphicPlacement SamplePlacement = new()
    {
        CharWidth = 1,
        CharHeight = 1,
        Pixels = new byte[] { 255, 0, 0, 255, 0, 0, 255, 255 },
        PixelWidth = 2,
        PixelHeight = 1,
    };

    [Fact]
    public void NullProfile_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => new LinuxTerminalPlatform(null!));
    }

    [Fact]
    public void KittyProfile_SelectsTheKittyEncoder()
    {
        var profile = Profile(TerminalImageProtocol.Kitty);

        using var platform = new LinuxTerminalPlatform(profile);

        Assert.Same(profile, platform.Profile);
        var encoder = Assert.IsType<KittyGraphicsEncoder>(platform.ImageEncoder);
        Assert.Equal("kitty", encoder.Protocol);
        Assert.True(platform.Capabilities.SupportsGraphics);
    }

    [Fact]
    public void ITerm2Profile_SelectsTheInlineImageEncoder()
    {
        using var platform = new LinuxTerminalPlatform(Profile(TerminalImageProtocol.ITerm2));

        var encoder = Assert.IsType<ITerm2InlineEncoder>(platform.ImageEncoder);
        Assert.Equal("iterm2", encoder.Protocol);
        Assert.True(platform.Capabilities.SupportsGraphics);
    }

    [Fact]
    public void SixelProfile_SelectsAnAdapterOverTheSharedSixelCore()
    {
        using var platform = new LinuxTerminalPlatform(Profile(TerminalImageProtocol.Sixel));

        var encoder = platform.ImageEncoder;
        Assert.NotNull(encoder);
        Assert.Equal("sixel", encoder.Protocol);
        Assert.Equal(SixelEncoderCore.Encode(SamplePlacement), encoder.Encode(SamplePlacement));
        Assert.True(platform.Capabilities.SupportsGraphics);
    }

    [Fact]
    public void NoProtocol_LeavesTheHostTextOnly()
    {
        using var platform = new LinuxTerminalPlatform(Profile(TerminalImageProtocol.None));

        Assert.Null(platform.ImageEncoder);
        Assert.False(platform.Capabilities.SupportsGraphics);
    }

    [Theory]
    [InlineData(TerminalImageProtocol.Kitty)]
    [InlineData(TerminalImageProtocol.None)]
    public void Capabilities_UseUnixCellMetrics(TerminalImageProtocol protocol)
    {
        using var platform = new LinuxTerminalPlatform(Profile(protocol));

        Assert.Equal(8, platform.Capabilities.CharPixelWidth);
        Assert.Equal(16, platform.Capabilities.CharPixelHeight);
    }

    [Fact]
    public void CreateRenderer_ReturnsOneAnsiTrueColorRendererCarryingTheEncoder()
    {
        using var capture = new ConsoleOutCapture();
        using var platform = new LinuxTerminalPlatform(Profile(TerminalImageProtocol.Kitty));

        var renderer = platform.CreateRenderer();

        var ansi = Assert.IsType<AnsiTrueColorRenderer>(renderer);
        Assert.Same(renderer, platform.CreateRenderer());
        Assert.Same(platform.ImageEncoder, ansi.ImageEncoder);
        Assert.Equal(string.Empty, capture.Text); // creating the renderer writes nothing
    }

    [Fact]
    public void Shutdown_WithoutInitialize_WritesNothing()
    {
        using var capture = new ConsoleOutCapture();
        var platform = new LinuxTerminalPlatform(Profile(TerminalImageProtocol.None));

        platform.Shutdown();
        platform.Dispose();

        Assert.Equal(string.Empty, capture.Text);
    }

    [WindowsOnlyFact]
    public void Initialize_OnWindows_IsANoOp()
    {
        using var capture = new ConsoleOutCapture();
        var providerBefore = Clipboard.Provider;
        using var platform = new LinuxTerminalPlatform(Profile(TerminalImageProtocol.Kitty));

        platform.Initialize();
        platform.Shutdown();

        Assert.Same(providerBefore, Clipboard.Provider);
        Assert.Equal(string.Empty, capture.Text);
    }
}
