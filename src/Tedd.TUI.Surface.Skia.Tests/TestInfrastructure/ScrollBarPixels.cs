using System;
using System.Collections.Generic;

namespace Tedd.TUI.Surface.Skia.Tests.TestInfrastructure;

/// <summary>
/// Reads a vertical scrollbar's state back out of a rendered frame.
/// </summary>
/// <remarks>
/// A scrollbar draws its thumb with a solid block and its track with a light shade, so the
/// thumb is simply the run of cells whose pixels are almost entirely foreground. Finding it
/// this way lets a drag test assert what the user sees move rather than what the control
/// recorded internally.
/// </remarks>
internal static class ScrollBarPixels
{
    /// <summary>
    /// Ink share above which a cell counts as thumb. A solid block covers nearly all of its
    /// cell and the lightest shade barely a quarter of it, so anything in between separates
    /// the two safely.
    /// </summary>
    public const double ThumbInkThreshold = 0.6;

    /// <summary>Rows of <paramref name="column"/> the thumb currently covers.</summary>
    public static IReadOnlyList<int> ThumbRows(TerminalFrame terminal, PixelFrame pixels, int column)
    {
        ArgumentNullException.ThrowIfNull(terminal);
        ArgumentNullException.ThrowIfNull(pixels);

        var rows = new List<int>();
        for (int row = 0; row < terminal.Height; row++)
        {
            var cell = terminal[column, row];
            if (pixels.ForegroundInk(column, row, cell.Foreground, cell.Background) >= ThumbInkThreshold)
                rows.Add(row);
        }
        return rows;
    }
}
