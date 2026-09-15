using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure;

/// <summary>
/// A captured headless frame addressed in TUI cells. Mirrors the per-cell pixel checks used
/// for the other Skia hosts: a cell's background is its most common colour and its "ink" is
/// the glyph pixels that move away from that background towards the expected foreground.
/// </summary>
internal sealed class PixelFrame
{
    private readonly uint[] _argb; // 0xAARRGGBB, row-major

    private PixelFrame(uint[] argb, int width, int height, float cellWidth, float cellHeight, int originX, int originY)
    {
        _argb = argb;
        Width = width;
        Height = height;
        CellWidth = cellWidth;
        CellHeight = cellHeight;
        OriginX = originX;
        OriginY = originY;
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>Cell size in frame pixels (already includes the render scaling).</summary>
    public float CellWidth { get; }
    public float CellHeight { get; }

    /// <summary>Frame pixel of TUI cell (0, 0).</summary>
    public int OriginX { get; }
    public int OriginY { get; }

    public static PixelFrame FromBitmap(WriteableBitmap bitmap, float cellWidth, float cellHeight, int originX, int originY)
    {
        using var framebuffer = bitmap.Lock();
        int width = framebuffer.Size.Width;
        int height = framebuffer.Size.Height;
        bool rgba = framebuffer.Format.Equals(PixelFormat.Rgba8888);
        var argb = new uint[width * height];
        var row = new byte[framebuffer.RowBytes];

        for (int y = 0; y < height; y++)
        {
            Marshal.Copy(framebuffer.Address + y * framebuffer.RowBytes, row, 0, framebuffer.RowBytes);
            for (int x = 0; x < width; x++)
            {
                int i = x * 4;
                byte c0 = row[i], c1 = row[i + 1], c2 = row[i + 2], a = row[i + 3];
                byte r = rgba ? c0 : c2;
                byte b = rgba ? c2 : c0;
                argb[y * width + x] = ((uint)a << 24) | ((uint)r << 16) | ((uint)c1 << 8) | b;
            }
        }

        return new PixelFrame(argb, width, height, cellWidth, cellHeight, originX, originY);
    }

    public TuiColor Pixel(int x, int y) => TuiColor.FromArgb(_argb[y * Width + x] | 0xFF000000u);

    internal readonly record struct Box(int X0, int Y0, int X1, int Y1)
    {
        public int Area => (X1 - X0) * (Y1 - Y0);
    }

    /// <summary>
    /// Pixel bounds of a cell (X1/Y1 exclusive). <paramref name="inset"/> trims the seam
    /// pixels a cell shares with its neighbours, where fractional cell widths and
    /// anti-aliased glyph edges make ownership ambiguous.
    /// </summary>
    public Box CellBox(int cellX, int cellY, int inset = 1)
    {
        int x0 = OriginX + (int)Math.Ceiling(cellX * CellWidth) + inset;
        int x1 = OriginX + (int)Math.Floor((cellX + 1) * CellWidth) - inset;
        int y0 = OriginY + (int)Math.Ceiling(cellY * CellHeight) + inset;
        int y1 = OriginY + (int)Math.Floor((cellY + 1) * CellHeight) - inset;

        x0 = Math.Clamp(x0, 0, Width);
        x1 = Math.Clamp(x1, 0, Width);
        y0 = Math.Clamp(y0, 0, Height);
        y1 = Math.Clamp(y1, 0, Height);

        if (x1 <= x0 || y1 <= y0)
            throw new InvalidOperationException($"Cell ({cellX},{cellY}) lies outside the {Width}x{Height} frame.");

        return new Box(x0, y0, x1, y1);
    }

    /// <summary>The most frequent exact colour inside the cell: its background for any glyph that does not fill the cell.</summary>
    public TuiColor DominantColor(int cellX, int cellY)
    {
        var box = CellBox(cellX, cellY);
        var counts = new Dictionary<uint, int>();
        for (int y = box.Y0; y < box.Y1; y++)
        {
            for (int x = box.X0; x < box.X1; x++)
            {
                uint key = _argb[y * Width + x] | 0xFF000000u;
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }

        uint best = 0;
        int bestCount = -1;
        foreach (var (key, count) in counts)
        {
            if (count > bestCount)
            {
                best = key;
                bestCount = count;
            }
        }

        return TuiColor.FromArgb(best);
    }

    /// <summary>Fraction of the cell's pixels that differ from <paramref name="background"/>.</summary>
    public double InkFraction(int cellX, int cellY, TuiColor background, int tolerance = 24)
    {
        var box = CellBox(cellX, cellY);
        int ink = 0;
        for (int y = box.Y0; y < box.Y1; y++)
            for (int x = box.X0; x < box.X1; x++)
                if (Distance(Pixel(x, y), background) > tolerance)
                    ink++;
        return (double)ink / box.Area;
    }

    /// <summary>
    /// How strongly <paramref name="foreground"/> shows inside the cell. Every pixel is
    /// projected onto the background-to-foreground line: the returned coverage is the largest
    /// projection found (1 = a fully covered pixel, 0.5 = a half-covered anti-aliased edge)
    /// and the residual is how far that pixel strays from the line (0 = a pure blend of the
    /// two colours; a glyph drawn in the wrong colour produces a large residual).
    /// </summary>
    public (double Coverage, double Residual, TuiColor Pixel) Ink(int cellX, int cellY, TuiColor background, TuiColor foreground)
    {
        double dr = foreground.R - background.R;
        double dg = foreground.G - background.G;
        double db = foreground.B - background.B;
        double length2 = dr * dr + dg * dg + db * db;
        if (length2 < 1)
            throw new ArgumentException("Foreground and background must differ to measure ink.");

        var box = CellBox(cellX, cellY);
        (double Coverage, double Residual, TuiColor Pixel) best = (0, 0, background);
        for (int y = box.Y0; y < box.Y1; y++)
        {
            for (int x = box.X0; x < box.X1; x++)
            {
                var p = Pixel(x, y);
                double pr = p.R - background.R;
                double pg = p.G - background.G;
                double pb = p.B - background.B;
                double t = (pr * dr + pg * dg + pb * db) / length2;
                if (t <= best.Coverage)
                    continue;
                double residual = Math.Max(Math.Abs(pr - t * dr), Math.Max(Math.Abs(pg - t * dg), Math.Abs(pb - t * db)));
                best = (t, residual, p);
            }
        }

        return best;
    }

    /// <summary>True when two cells (possibly in different frames) hold pixel-identical content.</summary>
    public bool CellsIdentical(int cellX, int cellY, PixelFrame other, int otherCellX, int otherCellY)
    {
        var a = CellBox(cellX, cellY, 0);
        var b = other.CellBox(otherCellX, otherCellY, 0);
        int w = a.X1 - a.X0, h = a.Y1 - a.Y0;
        if (w != b.X1 - b.X0 || h != b.Y1 - b.Y0)
            return false;

        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (_argb[(a.Y0 + y) * Width + a.X0 + x] != other._argb[(b.Y0 + y) * other.Width + b.X0 + x])
                    return false;
        return true;
    }

    /// <summary>Number of frame pixels (anywhere, not only inside the grid) matching <paramref name="predicate"/>.</summary>
    public int CountPixels(Func<TuiColor, bool> predicate)
    {
        int count = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (predicate(Pixel(x, y)))
                    count++;
        return count;
    }

    public static int Distance(TuiColor a, TuiColor b) =>
        Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    public static string Hex(TuiColor c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}

/// <summary>Per-cell assertions over a <see cref="PixelFrame"/> with readable failure messages.</summary>
internal static class PixelAssert
{
    public static void Background(PixelFrame frame, int cellX, int cellY, TuiColor expected, int tolerance = 3)
    {
        var actual = frame.DominantColor(cellX, cellY);
        Assert.True(PixelFrame.Distance(actual, expected) <= tolerance,
            $"Cell ({cellX},{cellY}) background is {PixelFrame.Hex(actual)}, expected {PixelFrame.Hex(expected)}.");
    }

    public static void NoInk(PixelFrame frame, int cellX, int cellY, TuiColor background)
    {
        double ink = frame.InkFraction(cellX, cellY, background);
        Assert.True(ink < 0.01,
            $"Cell ({cellX},{cellY}) should be blank, but {ink:P0} of its pixels differ from {PixelFrame.Hex(background)}.");
    }

    /// <summary>The cell is a uniform run of <paramref name="background"/>.</summary>
    public static void Blank(PixelFrame frame, int cellX, int cellY, TuiColor background)
    {
        Background(frame, cellX, cellY, background);
        NoInk(frame, cellX, cellY, background);
    }

    /// <summary>The cell carries a glyph in <paramref name="foreground"/> over <paramref name="background"/>.</summary>
    public static void Ink(PixelFrame frame, int cellX, int cellY, TuiColor background, TuiColor foreground,
        double minCoverage = 0.3, double maxResidual = 48)
    {
        var (coverage, residual, pixel) = frame.Ink(cellX, cellY, background, foreground);
        Assert.True(coverage >= minCoverage,
            $"Cell ({cellX},{cellY}) shows no {PixelFrame.Hex(foreground)} ink over {PixelFrame.Hex(background)}: best coverage {coverage:F2} (pixel {PixelFrame.Hex(pixel)}).");
        Assert.True(residual <= maxResidual,
            $"Cell ({cellX},{cellY}) ink pixel {PixelFrame.Hex(pixel)} is not a blend of {PixelFrame.Hex(background)} and {PixelFrame.Hex(foreground)} (residual {residual:F0}).");
    }

    public static void Pixel(PixelFrame frame, int x, int y, TuiColor expected, int tolerance = 3)
    {
        var actual = frame.Pixel(x, y);
        Assert.True(PixelFrame.Distance(actual, expected) <= tolerance,
            $"Pixel ({x},{y}) is {PixelFrame.Hex(actual)}, expected {PixelFrame.Hex(expected)}.");
    }
}
