using Xunit;
using Tedd.TUI;
using Tedd.TUI.Platform.Console;
using Tedd.TUI.Platform.WindowsTerminal;

namespace Tedd.TUI.Platform.WindowsTerminal.Tests;

/// <summary>
/// Covers the DA1 reply grammar used to detect Sixel support. The handshake exists because
/// Windows 11 hands consoles off to Windows Terminal after the process has already started,
/// so $WT_SESSION is absent even though the terminal can display images.
/// </summary>
public class DeviceAttributesTests
{
    [Fact]
    public void SupportsSixel_WindowsTerminalReply_ReportsSupport()
    {
        // What Windows Terminal 1.22+ actually answers.
        Assert.True(DeviceAttributes.SupportsSixel("\x1b[?61;4;6;7;14;21;22;23;24;28;32;42;52c"));
    }

    [Fact]
    public void SupportsSixel_ReplyWithoutAttributeFour_ReportsNoSupport()
    {
        Assert.False(DeviceAttributes.SupportsSixel("\x1b[?1;0c"));
    }

    [Fact]
    public void SupportsSixel_AttributeFourAlone_ReportsSupport()
    {
        Assert.True(DeviceAttributes.SupportsSixel("\x1b[?4c"));
    }

    [Fact]
    public void SupportsSixel_DigitsContainingFour_AreNotMistakenForIt()
    {
        // 14, 24 and 42 all contain a '4' but none of them is attribute 4.
        Assert.False(DeviceAttributes.SupportsSixel("\x1b[?14;24;42c"));
    }

    [Fact]
    public void SupportsSixel_EmptyParameterList_ReportsNoSupport()
    {
        Assert.False(DeviceAttributes.SupportsSixel("\x1b[?c"));
    }

    [Fact]
    public void SupportsSixel_IncompleteReply_IsUndecided()
    {
        // The final 'c' hasn't arrived yet, so the reader must keep waiting rather than
        // conclude the terminal can't do Sixel.
        Assert.Null(DeviceAttributes.SupportsSixel("\x1b[?61;4;6"));
    }

    [Fact]
    public void SupportsSixel_SilentTerminal_IsUndecided()
    {
        Assert.Null(DeviceAttributes.SupportsSixel(""));
        Assert.Null(DeviceAttributes.SupportsSixel("no escape sequence here"));
    }

    [Fact]
    public void SupportsSixel_SecondaryAttributesReply_IsIgnored()
    {
        // CSI > … c answers a question we never asked; it must not be read as a DA1.
        Assert.Null(DeviceAttributes.SupportsSixel("\x1b[>0;10;1c"));
    }

    [Fact]
    public void SupportsSixel_TypeAheadBeforeReply_IsSkipped()
    {
        // A keystroke that landed while we were waiting must not derail the parse.
        Assert.True(DeviceAttributes.SupportsSixel("q\x1b[?61;4;6c"));
    }

    [Fact]
    public void Parse_ReturnsAttributesInOrder()
    {
        Assert.Equal(new[] { 61, 4, 6 }, DeviceAttributes.Parse("\x1b[?61;4;6c"));
    }

    [Fact]
    public void Parse_RejectsNonNumericParameters()
    {
        Assert.Null(DeviceAttributes.Parse("\x1b[?61;abc"));
    }
}

/// <summary>
/// How the Windows backend advertises image support before and after the handshake.
/// Shares the "ClipboardState" collection because <see cref="WindowsTerminalPlatform.Initialize"/>
/// registers a provider on the static <see cref="Clipboard"/>.
/// </summary>
[Collection("ClipboardState")]
public class WindowsTerminalPlatformCapabilityTests : IDisposable
{
    public WindowsTerminalPlatformCapabilityTests() => Clipboard.Provider = null;

    public void Dispose() => Clipboard.Provider = null;

    [Fact]
    public void Constructor_SixelProfile_AdvertisesGraphics()
    {
        using var platform = new WindowsTerminalPlatform(
            new TerminalProfile { ImageProtocol = TerminalImageProtocol.Sixel });

        Assert.True(platform.Capabilities.SupportsGraphics);
        Assert.NotNull(platform.ImageEncoder);
    }

    [Fact]
    public void Constructor_NoImageProtocol_FallsBackToTextOnly()
    {
        using var platform = new WindowsTerminalPlatform(
            new TerminalProfile { ImageProtocol = TerminalImageProtocol.None });

        Assert.False(platform.Capabilities.SupportsGraphics);
        Assert.Null(platform.ImageEncoder);
    }

    [Fact]
    public void Initialize_WithoutAConsoleToAsk_LeavesTheProfileGuessIntact()
    {
        // The test host has no terminal to answer DA1, so the handshake must be a no-op
        // rather than silently downgrading a host that really does support Sixel.
        var profile = new TerminalProfile { ImageProtocol = TerminalImageProtocol.Sixel };
        using var platform = new WindowsTerminalPlatform(profile);

        platform.Initialize();
        try
        {
            Assert.True(platform.Capabilities.SupportsGraphics);
            Assert.Equal(TerminalImageProtocol.Sixel, platform.Profile.ImageProtocol);
        }
        finally
        {
            platform.Shutdown();
        }
    }
}

public class TerminalProfileCopyTests
{
    [Fact]
    public void WithImageProtocol_ReplacesProtocolAndKeepsEverythingElse()
    {
        var profile = new TerminalProfile
        {
            SupportsTrueColor = true,
            IsWindowsTerminal = true,
            IsLegacyWindowsConsole = false,
            IsUnixTerminal = false,
            IsITerm2 = false,
            IsKitty = false,
            ImageProtocol = TerminalImageProtocol.None,
            RawTerm = "xterm-256color",
            RawColorTerm = "truecolor",
        };

        var updated = profile.WithImageProtocol(TerminalImageProtocol.Sixel);

        Assert.Equal(TerminalImageProtocol.Sixel, updated.ImageProtocol);
        Assert.True(updated.SupportsTrueColor);
        Assert.True(updated.IsWindowsTerminal);
        Assert.False(updated.IsLegacyWindowsConsole);
        Assert.False(updated.IsUnixTerminal);
        Assert.Equal("xterm-256color", updated.RawTerm);
        Assert.Equal("truecolor", updated.RawColorTerm);
        Assert.Equal(TerminalImageProtocol.None, profile.ImageProtocol);
    }
}
