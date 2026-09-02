using System;
using System.Collections.Generic;

namespace Tedd.TUI.Platform.WindowsTerminal;

/// <summary>
/// Parses the Primary Device Attributes (DA1) reply a terminal sends in answer to
/// <see cref="Query"/>. The reply is <c>CSI ? p1 ; p2 ; … c</c> where each parameter names
/// a supported feature; <see cref="SixelAttribute"/> means the terminal can display Sixel
/// images. Windows Terminal 1.22+ answers <c>CSI ?61;4;6;7;14;21;22;23;24;28;32;42;52c</c>.
/// </summary>
/// <remarks>
/// Kept free of console I/O so the reply grammar can be unit tested; the handshake that
/// actually talks to the terminal lives in <see cref="DeviceAttributesQuery"/>.
/// </remarks>
internal static class DeviceAttributes
{
    /// <summary>The DA1 request: <c>CSI c</c>.</summary>
    public const string Query = "\x1b[c";

    /// <summary>The DA1 attribute meaning "sixel graphics".</summary>
    public const int SixelAttribute = 4;

    // Guards the accumulator against a terminal that answers with something enormous.
    private const int MaxAttributeValue = 0xFFFF;

    /// <summary>
    /// Reports whether <paramref name="reply"/> advertises Sixel, or <c>null</c> when it
    /// holds no complete DA1 reply — either because the answer is still arriving or
    /// because the terminal never sent one.
    /// </summary>
    public static bool? SupportsSixel(ReadOnlySpan<char> reply)
    {
        var attributes = Parse(reply);
        if (attributes == null) return null;

        for (int i = 0; i < attributes.Length; i++)
        {
            if (attributes[i] == SixelAttribute) return true;
        }
        return false;
    }

    /// <summary>
    /// Extracts the parameter list of the first complete DA1 reply in <paramref name="reply"/>,
    /// or <c>null</c> when there isn't one. Anything preceding the reply is skipped, so a
    /// keystroke that landed while we were waiting doesn't derail the parse.
    /// </summary>
    public static int[]? Parse(ReadOnlySpan<char> reply)
    {
        for (int i = 0; i < reply.Length; i++)
        {
            if (reply[i] != '\x1b') continue;

            var attributes = ParseAt(reply.Slice(i));
            if (attributes != null) return attributes;
        }
        return null;
    }

    private static int[]? ParseAt(ReadOnlySpan<char> sequence)
    {
        if (sequence.Length < 2 || sequence[1] != '[') return null;

        int i = 2;
        if (i < sequence.Length)
        {
            // DA1 replies carry the '?' private marker. '>' and '=' introduce the secondary
            // and tertiary reports, which answer questions we never asked.
            if (sequence[i] == '?') i++;
            else if (sequence[i] == '>' || sequence[i] == '=') return null;
        }

        var attributes = new List<int>();
        int value = 0;
        bool hasDigits = false;

        for (; i < sequence.Length; i++)
        {
            char c = sequence[i];
            if (c >= '0' && c <= '9')
            {
                value = (value * 10) + (c - '0');
                if (value > MaxAttributeValue) return null;
                hasDigits = true;
            }
            else if (c == ';')
            {
                attributes.Add(value);
                value = 0;
                hasDigits = false;
            }
            else if (c == 'c')
            {
                if (hasDigits) attributes.Add(value);
                return attributes.ToArray();
            }
            else
            {
                return null;
            }
        }

        return null; // Ran out of input mid-sequence: incomplete, not invalid.
    }
}
