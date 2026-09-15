namespace Tedd.TUI.Platform.Console.Tests;

/// <summary>
/// <see cref="TerminalProbe"/> decides colour depth and image protocol purely from
/// environment variables and the host OS. Each test runs under a controlled environment
/// (<see cref="TerminalEnvironmentScope"/>) that is restored afterwards.
/// </summary>
[Collection(TerminalEnvironmentCollection.Name)]
public class TerminalProbeTests
{
    [Fact]
    public void BareEnvironment_IsALegacy16ColourTerminalWithoutImages()
    {
        using var env = new TerminalEnvironmentScope();

        var profile = TerminalProbe.Refresh();

        Assert.False(profile.SupportsTrueColor);
        Assert.False(profile.IsWindowsTerminal);
        Assert.False(profile.IsKitty);
        Assert.False(profile.IsITerm2);
        Assert.Equal(TerminalImageProtocol.None, profile.ImageProtocol);
        Assert.True(profile.IsLegacy16Color);
        Assert.Null(profile.RawTerm);
        Assert.Null(profile.RawColorTerm);
        Assert.Equal(OperatingSystem.IsWindows(), profile.IsLegacyWindowsConsole);
        Assert.Equal(!OperatingSystem.IsWindows(), profile.IsUnixTerminal);
    }

    [Theory]
    [InlineData("WT_SESSION")]
    [InlineData("WT_PROFILE_ID")]
    public void WindowsTerminalMarkers_ImplyTruecolorAndSixel(string variable)
    {
        using var env = new TerminalEnvironmentScope((variable, "12345"));

        var profile = TerminalProbe.Refresh();

        Assert.True(profile.IsWindowsTerminal);
        Assert.True(profile.SupportsTrueColor);
        Assert.Equal(TerminalImageProtocol.Sixel, profile.ImageProtocol);
        Assert.False(profile.IsLegacyWindowsConsole);
        Assert.False(profile.IsLegacy16Color);
    }

    [Theory]
    [InlineData("truecolor", true)]
    [InlineData("24bit", true)]
    [InlineData("TrueColor", true)]
    [InlineData("yes", false)]
    public void ColorTerm_DecidesTruecolor(string colorTerm, bool expected)
    {
        using var env = new TerminalEnvironmentScope(("COLORTERM", colorTerm));

        var profile = TerminalProbe.Refresh();

        Assert.Equal(expected, profile.SupportsTrueColor);
        Assert.Equal(colorTerm, profile.RawColorTerm);
        Assert.False(profile.IsWindowsTerminal);
        Assert.Equal(TerminalImageProtocol.None, profile.ImageProtocol);
    }

    [Theory]
    [InlineData("xterm-direct", true, TerminalImageProtocol.Sixel)]
    [InlineData("xterm-256color", false, TerminalImageProtocol.Sixel)]
    [InlineData("XTERM", false, TerminalImageProtocol.Sixel)]
    [InlineData("vt100", false, TerminalImageProtocol.None)]
    [InlineData("xterm-kitty", false, TerminalImageProtocol.Kitty)]
    public void Term_DrivesTruecolorAndTheImageProtocolGuess(string term, bool trueColor, TerminalImageProtocol protocol)
    {
        using var env = new TerminalEnvironmentScope(("TERM", term));

        var profile = TerminalProbe.Refresh();

        Assert.Equal(trueColor, profile.SupportsTrueColor);
        Assert.Equal(protocol, profile.ImageProtocol);
        Assert.Equal(term, profile.RawTerm);
    }

    [Fact]
    public void KittyWindowId_SelectsKittyOverTheXtermGuess()
    {
        using var env = new TerminalEnvironmentScope(("KITTY_WINDOW_ID", "1"), ("TERM", "xterm-256color"));

        var profile = TerminalProbe.Refresh();

        Assert.True(profile.IsKitty);
        Assert.Equal(TerminalImageProtocol.Kitty, profile.ImageProtocol);
        Assert.False(profile.IsLegacy16Color);
    }

    [Theory]
    [InlineData("LC_TERMINAL", "iTerm2")]
    [InlineData("LC_TERMINAL", "iterm2")]
    [InlineData("TERM_PROGRAM", "iTerm.app")]
    public void ITerm2Markers_SelectTheInlineImageProtocol(string variable, string value)
    {
        using var env = new TerminalEnvironmentScope((variable, value), ("TERM", "xterm-256color"));

        var profile = TerminalProbe.Refresh();

        Assert.True(profile.IsITerm2);
        Assert.Equal(TerminalImageProtocol.ITerm2, profile.ImageProtocol);
        Assert.False(profile.IsLegacy16Color);
    }

    [Fact]
    public void Kitty_WinsOverITerm2WhenBothAreAdvertised()
    {
        using var env = new TerminalEnvironmentScope(("KITTY_WINDOW_ID", "7"), ("LC_TERMINAL", "iTerm2"));

        var profile = TerminalProbe.Refresh();

        Assert.True(profile.IsKitty);
        Assert.True(profile.IsITerm2);
        Assert.Equal(TerminalImageProtocol.Kitty, profile.ImageProtocol);
    }

    [Fact]
    public void Detect_ReturnsTheCachedSnapshotUntilRefresh()
    {
        using var env = new TerminalEnvironmentScope();
        var first = TerminalProbe.Refresh();
        Assert.Same(first, TerminalProbe.Detect());

        Environment.SetEnvironmentVariable("WT_SESSION", "set-after-probe");

        Assert.Same(first, TerminalProbe.Detect());
        Assert.False(TerminalProbe.Detect().IsWindowsTerminal);

        var second = TerminalProbe.Refresh();
        Assert.NotSame(first, second);
        Assert.True(second.IsWindowsTerminal);
        Assert.Same(second, TerminalProbe.Detect());
    }
}
