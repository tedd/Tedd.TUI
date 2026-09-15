// Shared terminal test infrastructure. Tedd.TUI.Platform.WindowsTerminal.Tests and
// Tedd.TUI.Platform.LinuxTerminal.Tests link this file (see their .csproj).
using System.Text;

namespace Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

/// <summary>Cell-level comparisons between two frames of the same size.</summary>
internal static class FrameDiff
{
    /// <summary>The characters of row <paramref name="y"/>, left to right.</summary>
    public static string RowText(VirtualBuffer buffer, int y)
    {
        var sb = new StringBuilder(buffer.Width);
        for (int x = 0; x < buffer.Width; x++) sb.Append(buffer.GetPixel(x, y).Character);
        return sb.ToString();
    }

    /// <summary>Rows in which at least one cell (glyph or either colour) differs.</summary>
    public static SortedSet<int> ChangedRows(VirtualBuffer before, VirtualBuffer after)
    {
        RequireSameSize(before, after);
        var rows = new SortedSet<int>();
        for (int y = 0; y < after.Height; y++)
        {
            for (int x = 0; x < after.Width; x++)
            {
                if (before.GetPixel(x, y) != after.GetPixel(x, y))
                {
                    rows.Add(y);
                    break;
                }
            }
        }
        return rows;
    }

    /// <summary>Number of cells that differ in glyph or either colour.</summary>
    public static int ChangedCells(VirtualBuffer before, VirtualBuffer after)
    {
        RequireSameSize(before, after);
        int count = 0;
        for (int y = 0; y < after.Height; y++)
        {
            for (int x = 0; x < after.Width; x++)
            {
                if (before.GetPixel(x, y) != after.GetPixel(x, y)) count++;
            }
        }
        return count;
    }

    private static void RequireSameSize(VirtualBuffer before, VirtualBuffer after)
    {
        if (before.Width != after.Width || before.Height != after.Height)
            throw new ArgumentException("Frames must have the same size to be compared.");
    }
}
