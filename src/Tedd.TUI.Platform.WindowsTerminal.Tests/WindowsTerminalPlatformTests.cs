using Tedd.TUI.Platform.Console;
using Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.WindowsTerminal.Tests;

/// <summary>
/// Construction-time behaviour of <see cref="WindowsTerminalPlatform"/>. <c>Initialize()</c>
/// is deliberately never called on Windows: it patches the real console mode.
/// </summary>
[Collection(ConsoleOutCollection.Name)] // several tests capture Console.Out
public class WindowsTerminalPlatformTests
{
    private static TerminalProfile Profile(TerminalImageProtocol protocol) => new()
    {
        SupportsTrueColor = true,
        IsWindowsTerminal = true,
        ImageProtocol = protocol,
    };

    [Fact]
    public void NullProfile_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => new WindowsTerminalPlatform(null!));
    }

    [Fact]
    public void SixelProfile_SelectsTheSixelEncoderAndAdvertisesGraphics()
    {
        var profile = Profile(TerminalImageProtocol.Sixel);

        using var platform = new WindowsTerminalPlatform(profile);

        Assert.Same(profile, platform.Profile);
        var encoder = Assert.IsType<SixelEncoder>(platform.ImageEncoder);
        Assert.Equal("sixel", encoder.Protocol);
        Assert.True(platform.Capabilities.SupportsGraphics);
    }

    [Theory]
    [InlineData(TerminalImageProtocol.None)]
    [InlineData(TerminalImageProtocol.Kitty)]
    [InlineData(TerminalImageProtocol.ITerm2)]
    public void OtherProtocols_LeaveTheHostTextOnly(TerminalImageProtocol protocol)
    {
        using var platform = new WindowsTerminalPlatform(Profile(protocol));

        Assert.Null(platform.ImageEncoder);
        Assert.False(platform.Capabilities.SupportsGraphics);
    }

    [Theory]
    [InlineData(TerminalImageProtocol.Sixel)]
    [InlineData(TerminalImageProtocol.None)]
    public void Capabilities_UseWindowsTerminalCellMetrics(TerminalImageProtocol protocol)
    {
        using var platform = new WindowsTerminalPlatform(Profile(protocol));

        Assert.Equal(10, platform.Capabilities.CharPixelWidth);
        Assert.Equal(20, platform.Capabilities.CharPixelHeight);
    }

    [Fact]
    public void CreateRenderer_ReturnsOneAnsiTrueColorRendererCarryingTheEncoder()
    {
        using var capture = new ConsoleOutCapture();
        using var platform = new WindowsTerminalPlatform(Profile(TerminalImageProtocol.Sixel));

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
        var platform = new WindowsTerminalPlatform(Profile(TerminalImageProtocol.None));

        platform.Shutdown();
        platform.Dispose();

        Assert.Equal(string.Empty, capture.Text);
    }

    [NonWindowsOnlyFact]
    public void Initialize_OffWindows_IsANoOp()
    {
        using var capture = new ConsoleOutCapture();
        var providerBefore = Clipboard.Provider;
        var encodingBefore = System.Console.OutputEncoding;
        using var platform = new WindowsTerminalPlatform(Profile(TerminalImageProtocol.Sixel));

        platform.Initialize();
        platform.Shutdown();

        Assert.Same(providerBefore, Clipboard.Provider);
        Assert.Equal(encodingBefore, System.Console.OutputEncoding);
        Assert.Equal(string.Empty, capture.Text);
    }

    [WindowsOnlyFact]
    public void PlatformLoader_PicksThisPlatform_WhenTheAssemblyIsReferenced()
    {
        // On Windows the loader always tries the WindowsTerminal backend first (both for
        // Windows Terminal and for conhost); this assembly references it, so the
        // reflection load succeeds and the probed profile is handed to the constructor.
        using var platform = PlatformLoader.Load();

        var windowsTerminal = Assert.IsType<WindowsTerminalPlatform>(platform);
        Assert.Same(TerminalProbe.Detect(), windowsTerminal.Profile);
    }
}
