namespace Tedd.TUI.Platform.Console.Tests;

[Collection(TerminalEnvironmentCollection.Name)] // the parameterless constructor probes the environment
public class LegacyConsolePlatformTests
{
    [Fact]
    public void Capabilities_AreTextOnlyEvenWhenTheProfileAdvertisesImages()
    {
        var profile = new TerminalProfile
        {
            SupportsTrueColor = true,
            IsWindowsTerminal = true,
            ImageProtocol = TerminalImageProtocol.Sixel,
        };

        using var platform = new LegacyConsolePlatform(profile);

        Assert.Same(profile, platform.Profile);
        Assert.Null(platform.ImageEncoder);
        Assert.False(platform.Capabilities.SupportsGraphics);
        Assert.Equal(8, platform.Capabilities.CharPixelWidth);
        Assert.Equal(16, platform.Capabilities.CharPixelHeight);
    }

    [Fact]
    public void DefaultConstructor_UsesTheProbedProfile()
    {
        using var platform = new LegacyConsolePlatform();

        Assert.Same(TerminalProbe.Detect(), platform.Profile);
    }

    [Fact]
    public void NullProfile_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => new LegacyConsolePlatform(null!));
    }

    [Fact]
    public void ShutdownAndDispose_BeforeAnyInputManagerExists_AreSafe()
    {
        var platform = new LegacyConsolePlatform(new TerminalProfile());

        platform.Shutdown();
        platform.Dispose();
        platform.Dispose();
    }
}
