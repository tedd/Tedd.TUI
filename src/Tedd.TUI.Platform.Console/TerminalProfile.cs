using System;
using Tedd.TUI;

namespace Tedd.TUI.Platform.Console;

/// <summary>
/// Snapshot of the host terminal's advertised capabilities, populated once at startup
/// by <see cref="TerminalProbe"/>. The auto-detecting <see cref="PlatformLoader"/>
/// uses this to choose between the truecolor backends and the legacy 16-color
/// <see cref="ConsoleRenderer"/> fallback.
/// </summary>
/// <remarks>
/// <para>Probing happens once per process and is deliberately cheap: it inspects a
/// handful of environment variables (<c>$TERM</c>, <c>$COLORTERM</c>, <c>$WT_SESSION</c>,
/// <c>$WT_PROFILE_ID</c>, <c>$LC_TERMINAL</c>, <c>$KITTY_WINDOW_ID</c>, <c>$TERM_PROGRAM</c>) plus the host
/// OS, and never touches the input stream.</para>
/// <para>The result is a guess, and the environment can't always describe what is really
/// on the other end — Windows 11 hands consoles to Windows Terminal after the process has
/// started, so <c>$WT_SESSION</c> is missing there even though the terminal can display
/// images. A backend that needs certainty asks the terminal instead and revises the
/// profile through <see cref="WithImageProtocol"/>; the Windows backend does exactly this
/// with a DA1 handshake during its <c>Initialize</c>.</para>
/// </remarks>
public sealed class TerminalProfile
{
    /// <summary>True when the host announces 24-bit color support (<c>COLORTERM=truecolor</c> etc.).</summary>
    public bool SupportsTrueColor { get; init; }

    /// <summary>True when the host is Windows Terminal (sets <c>WT_SESSION</c> and/or <c>WT_PROFILE_ID</c>).</summary>
    public bool IsWindowsTerminal { get; init; }

    /// <summary>True when the host is the legacy Windows console (conhost).</summary>
    public bool IsLegacyWindowsConsole { get; init; }

    /// <summary>True when the host is a unix-style terminal (Linux/macOS).</summary>
    public bool IsUnixTerminal { get; init; }

    /// <summary>True when the host is iTerm2 (<c>$LC_TERMINAL=iTerm2</c>).</summary>
    public bool IsITerm2 { get; init; }

    /// <summary>True when the host is the Kitty terminal (<c>$KITTY_WINDOW_ID</c>).</summary>
    public bool IsKitty { get; init; }

    /// <summary>Best guess at the image protocol the host can display, if any.</summary>
    public TerminalImageProtocol ImageProtocol { get; init; } = TerminalImageProtocol.None;

    /// <summary>The raw <c>$TERM</c> value the probe observed, for diagnostics.</summary>
    public string? RawTerm { get; init; }

    /// <summary>The raw <c>$COLORTERM</c> value the probe observed, for diagnostics.</summary>
    public string? RawColorTerm { get; init; }

    /// <summary>Convenience: legacy 16-color fallback when neither truecolor nor a known modern host applies.</summary>
    public bool IsLegacy16Color => !SupportsTrueColor && !IsWindowsTerminal && !IsITerm2 && !IsKitty;

    /// <summary>
    /// Returns a copy of this profile carrying a different <see cref="ImageProtocol"/>.
    /// Backends use this when they confirm — or disprove — the environment's guess by
    /// asking the terminal itself what it supports.
    /// </summary>
    public TerminalProfile WithImageProtocol(TerminalImageProtocol protocol) => new()
    {
        SupportsTrueColor = SupportsTrueColor,
        IsWindowsTerminal = IsWindowsTerminal,
        IsLegacyWindowsConsole = IsLegacyWindowsConsole,
        IsUnixTerminal = IsUnixTerminal,
        IsITerm2 = IsITerm2,
        IsKitty = IsKitty,
        ImageProtocol = protocol,
        RawTerm = RawTerm,
        RawColorTerm = RawColorTerm,
    };
}

/// <summary>Image transport protocol families known to <see cref="TerminalProfile"/>.</summary>
public enum TerminalImageProtocol
{
    /// <summary>Host can't render bitmaps; image controls fall back to ASCII art.</summary>
    None,
    /// <summary>DEC Sixel (Windows Terminal 1.22+, xterm, mlterm, contour, …).</summary>
    Sixel,
    /// <summary>Kitty graphics protocol.</summary>
    Kitty,
    /// <summary>iTerm2 inline image protocol.</summary>
    ITerm2,
}
