using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Tedd.TUI.Platform.WindowsTerminal;

/// <summary>
/// Asks the host terminal what it supports by writing a DA1 request and reading the reply
/// back off the console input buffer.
/// </summary>
/// <remarks>
/// <para>This exists because the environment can't answer the question. Windows 11 hosts
/// consoles in Windows Terminal by default, and in that "defterm" handoff the process is
/// already running by the time Terminal adopts it — so <c>$WT_SESSION</c> is never set even
/// though the window on screen is Windows Terminal and does support Sixel. Asking the
/// terminal directly is the only way to tell that case apart from a real conhost, and it
/// has the pleasant side effect of catching the reverse too: an older Windows Terminal that
/// sets <c>$WT_SESSION</c> but predates Sixel support.</para>
/// <para>Called from <see cref="WindowsTerminalPlatform.Initialize"/>, which runs before
/// the input manager claims stdin. The console mode is restored before returning, and any
/// records that weren't part of the reply (type-ahead) are handed back to the buffer.</para>
/// </remarks>
internal static class DeviceAttributesQuery
{
    /// <summary>How long to wait for the terminal to answer before giving up.</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMilliseconds(150);

    // A DA1 reply is ~50 characters. Anything longer means we're reading something else.
    private const int MaxReplyLength = 96;

    /// <summary>
    /// Returns whether the terminal reports Sixel support, or <c>null</c> when it didn't
    /// answer and the caller should keep whatever the environment suggested.
    /// </summary>
    public static bool? QuerySupportsSixel() => QuerySupportsSixel(DefaultTimeout);

    /// <inheritdoc cref="QuerySupportsSixel()"/>
    public static bool? QuerySupportsSixel(TimeSpan timeout)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return null;

        // A redirected stream is a pipe or a file; there is nobody on the other end to ask.
        if (System.Console.IsInputRedirected || System.Console.IsOutputRedirected) return null;

        // Escape hatch for hosts where taking the input stream for a moment causes trouble.
        if (Environment.GetEnvironmentVariable("TEDD_TUI_NO_DA1") is not (null or "" or "0")) return null;

        try
        {
            return Handshake(timeout);
        }
        catch
        {
            // The handshake is an optimization, never a requirement: on any failure the
            // caller falls back to the environment-based guess.
            return null;
        }
    }

    private static bool? Handshake(TimeSpan timeout)
    {
        IntPtr stdIn = Win32.GetStdHandle(Win32.STD_INPUT_HANDLE);
        if (stdIn == IntPtr.Zero || stdIn == Win32.INVALID_HANDLE_VALUE) return null;
        if (!Win32.GetConsoleMode(stdIn, out uint previousMode)) return null;

        // Line and echo mode would let the console eat (and print) the reply before we see
        // it; VT input mode makes the answer arrive as the characters the terminal sent.
        uint queryMode = previousMode
            & ~(Win32.ENABLE_LINE_INPUT | Win32.ENABLE_ECHO_INPUT | Win32.ENABLE_PROCESSED_INPUT);
        queryMode |= Win32.ENABLE_VIRTUAL_TERMINAL_INPUT;
        if (!Win32.SetConsoleMode(stdIn, queryMode)) return null;

        try
        {
            System.Console.Out.Write(DeviceAttributes.Query);
            System.Console.Out.Flush();
            return ReadReply(stdIn, timeout);
        }
        finally
        {
            // ConsoleInputManager configures the mode it needs from whatever it finds here,
            // so we have to leave the handle exactly as we found it.
            Win32.SetConsoleMode(stdIn, previousMode);
        }
    }

    private static bool? ReadReply(IntPtr stdIn, TimeSpan timeout)
    {
        var reply = new char[MaxReplyLength];
        int replyLength = 0;
        var unrelated = new List<Win32.INPUT_RECORD>();
        var record = new Win32.INPUT_RECORD[1];
        long deadline = Environment.TickCount64 + (long)timeout.TotalMilliseconds;
        bool? supportsSixel = null;

        while (replyLength < MaxReplyLength)
        {
            long remaining = deadline - Environment.TickCount64;
            if (remaining <= 0) break;

            if (Win32.WaitForSingleObject(stdIn, (uint)remaining) != Win32.WAIT_OBJECT_0) break;
            if (!Win32.ReadConsoleInput(stdIn, record, 1, out uint read) || read == 0) break;

            char c = CharacterOf(record[0]);

            if (replyLength == 0 && c != '\x1b')
            {
                // Nothing has arrived from the terminal yet, so this is the user's own
                // input racing our startup. Keep it and put it back when we're done.
                unrelated.Add(record[0]);
                continue;
            }

            // Key-up records and non-key events interleaved with the reply are dropped
            // rather than restored: replaying the key-ups the reply generated would look
            // like phantom KeyUp events to the app.
            if (c == '\0') continue;

            reply[replyLength++] = c;

            supportsSixel = DeviceAttributes.SupportsSixel(reply.AsSpan(0, replyLength));
            if (supportsSixel != null) break;
        }

        if (unrelated.Count > 0)
        {
            var records = unrelated.ToArray();
            Win32.WriteConsoleInput(stdIn, records, (uint)records.Length, out _);
        }

        return supportsSixel;
    }

    private static char CharacterOf(in Win32.INPUT_RECORD record)
    {
        if (record.EventType != Win32.KEY_EVENT) return '\0';
        if (record.KeyEvent.bKeyDown == 0) return '\0';
        return (char)record.KeyEvent.UnicodeChar;
    }
}
