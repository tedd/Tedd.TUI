using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Inside the Tedd.TUI.* namespace the TUI types win name lookups (Size, Rect, Point,
// UIElement, ...); alias the colliding WPF types explicitly, as TuiHostElement does.
using WpfColor = System.Windows.Media.Color;
using WpfRect = System.Windows.Rect;
using WpfSize = System.Windows.Size;

namespace Tedd.TUI.Platform.Wpf.Tests.TestInfrastructure;

/// <summary>
/// A pixel snapshot of a rendered <see cref="TuiHostElement"/> together with the cell
/// metrics it was painted with, so tests can reason about "the pixels of cell (x, y)"
/// instead of exact glyph shapes. Text is anti-aliased, so the assertions are built on
/// ink coverage (how far each pixel moved from the background towards the foreground)
/// rather than on exact glyph pixels.
/// </summary>
internal sealed class HostFrame
{
    private readonly byte[] _bgra; // Pbgra32; the host paints an opaque background, so alpha is 255 everywhere.

    public HostFrame(int width, int height, double cellWidth, double cellHeight, byte[] bgra)
    {
        Width = width;
        Height = height;
        CellWidth = cellWidth;
        CellHeight = cellHeight;
        _bgra = bgra;
    }

    public int Width { get; }
    public int Height { get; }
    public double CellWidth { get; }
    public double CellHeight { get; }

    public WpfColor this[int x, int y]
    {
        get
        {
            if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
                throw new ArgumentOutOfRangeException($"Pixel ({x}, {y}) is outside the {Width}x{Height} frame.");
            int i = (y * Width + x) * 4;
            return WpfColor.FromArgb(_bgra[i + 3], _bgra[i + 2], _bgra[i + 1], _bgra[i]);
        }
    }

    /// <summary>Whole pixel bounds of a cell (fractional edges rounded inwards).</summary>
    public Int32Rect CellBounds(int column, int row)
    {
        int x0 = (int)Math.Ceiling(column * CellWidth);
        int x1 = (int)Math.Floor((column + 1) * CellWidth);
        int y0 = (int)Math.Ceiling(row * CellHeight);
        int y1 = (int)Math.Floor((row + 1) * CellHeight);
        return new Int32Rect(x0, y0, Math.Max(1, x1 - x0), Math.Max(1, y1 - y0));
    }

    /// <summary>
    /// The interior of a cell, inset by one pixel on every side so anti-aliased edges of
    /// neighbouring runs/rectangles never leak into the measurement.
    /// </summary>
    public Int32Rect Cell(int column, int row)
    {
        var b = CellBounds(column, row);
        int inset = 1;
        return new Int32Rect(b.X + inset, b.Y + inset, Math.Max(1, b.Width - 2 * inset), Math.Max(1, b.Height - 2 * inset));
    }

    public static Int32Rect Region(int x, int y, int width, int height) => new(x, y, width, height);

    /// <summary>
    /// Mean ink coverage over <paramref name="area"/>: for every pixel, how far it lies
    /// along the line from <paramref name="background"/> to <paramref name="ink"/>
    /// (0 = pure background, 1 = pure ink), averaged. A cell with a glyph in it typically
    /// scores 0.1-0.4; an empty cell scores ~0.
    /// </summary>
    public double Coverage(Int32Rect area, WpfColor background, WpfColor ink)
    {
        double sum = 0;
        int count = 0;
        ForEachPixel(area, (x, y) =>
        {
            sum += Projection(this[x, y], background, ink);
            count++;
        });
        return count == 0 ? 0 : sum / count;
    }

    /// <summary>The strongest single-pixel coverage inside <paramref name="area"/> (see <see cref="Coverage"/>).</summary>
    public double PeakCoverage(Int32Rect area, WpfColor background, WpfColor ink)
    {
        double peak = 0;
        ForEachPixel(area, (x, y) => peak = Math.Max(peak, Projection(this[x, y], background, ink)));
        return peak;
    }

    /// <summary>Fraction of pixels in <paramref name="area"/> within <paramref name="tolerance"/> (per channel) of <paramref name="color"/>.</summary>
    public double Fraction(Int32Rect area, WpfColor color, int tolerance = 0)
    {
        int hits = 0, count = 0;
        ForEachPixel(area, (x, y) =>
        {
            if (Near(this[x, y], color, tolerance)) hits++;
            count++;
        });
        return count == 0 ? 0 : (double)hits / count;
    }

    /// <summary>The most frequent exact colour inside <paramref name="area"/>.</summary>
    public WpfColor Dominant(Int32Rect area)
    {
        var counts = new Dictionary<WpfColor, int>();
        ForEachPixel(area, (x, y) =>
        {
            var c = this[x, y];
            counts[c] = counts.TryGetValue(c, out var n) ? n + 1 : 1;
        });
        return counts.MaxBy(kv => kv.Value).Key;
    }

    /// <summary>Debugging aid: writes the frame to a PNG so a failing pixel test can be inspected.</summary>
    public void SavePng(string path)
    {
        var source = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Pbgra32, null, _bgra, Width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static bool Near(WpfColor a, WpfColor b, int tolerance) =>
        Math.Abs(a.R - b.R) <= tolerance && Math.Abs(a.G - b.G) <= tolerance && Math.Abs(a.B - b.B) <= tolerance;

    private static double Projection(WpfColor pixel, WpfColor from, WpfColor to)
    {
        double dr = to.R - from.R, dg = to.G - from.G, db = to.B - from.B;
        double length = dr * dr + dg * dg + db * db;
        if (length <= 0) return 0;
        double t = ((pixel.R - from.R) * dr + (pixel.G - from.G) * dg + (pixel.B - from.B) * db) / length;
        return Math.Clamp(t, 0, 1);
    }

    private void ForEachPixel(Int32Rect area, Action<int, int> visit)
    {
        int x0 = Math.Max(0, area.X), y0 = Math.Max(0, area.Y);
        int x1 = Math.Min(Width, area.X + area.Width), y1 = Math.Min(Height, area.Y + area.Height);
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                visit(x, y);
    }
}

/// <summary>
/// Drives a <see cref="TuiHostElement"/> through WPF layout and paints it into a
/// <see cref="RenderTargetBitmap"/> without a window, exactly as the XAML designer or an
/// off-screen renderer would.
/// </summary>
internal static class HostRender
{
    /// <summary>
    /// Cell size the host will use: the same "W" probe as <c>TuiHostElement.MeasureCell</c>
    /// at 1.0 pixels-per-DIP (a host that is never loaded into a window keeps that scale).
    /// </summary>
    public static (double Width, double Height) MeasureCell(TuiHostElement host)
    {
        var typeface = new Typeface(host.FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var probe = new FormattedText(
            "W", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            typeface, host.FontSize, Brushes.White, 1.0);
        return (Math.Max(1.0, probe.WidthIncludingTrailingWhitespace), Math.Max(1.0, probe.Height));
    }

    /// <summary>Smallest whole pixel width that yields exactly <paramref name="columns"/> cells, plus <paramref name="extra"/> pixels.</summary>
    public static int PixelWidthFor(TuiHostElement host, int columns, int extra = 0) =>
        (int)Math.Ceiling(columns * MeasureCell(host).Width) + extra;

    /// <summary>Smallest whole pixel height that yields exactly <paramref name="rows"/> cells, plus <paramref name="extra"/> pixels.</summary>
    public static int PixelHeightFor(TuiHostElement host, int rows, int extra = 0) =>
        (int)Math.Ceiling(rows * MeasureCell(host).Height) + extra;

    /// <summary>Lays the host out at an exact pixel size, renders it, and captures the pixels.</summary>
    public static HostFrame Render(TuiHostElement host, int pixelWidth, int pixelHeight)
    {
        host.Measure(new WpfSize(pixelWidth, pixelHeight));
        host.Arrange(new WpfRect(0, 0, pixelWidth, pixelHeight));
        host.UpdateLayout();
        return Capture(host, pixelWidth, pixelHeight);
    }

    /// <summary>
    /// Renders the host at a size that produces exactly <paramref name="columns"/> x
    /// <paramref name="rows"/> cells (plus an optional partial-cell margin on the right/bottom).
    /// </summary>
    public static HostFrame RenderCells(TuiHostElement host, int columns, int rows, int extraWidth = 0, int extraHeight = 0) =>
        Render(host, PixelWidthFor(host, columns, extraWidth), PixelHeightFor(host, rows, extraHeight));

    /// <summary>
    /// Lets the dispatcher run the render callback <c>TuiHostElement</c> queued for a TUI
    /// invalidation, re-runs layout at the host's current size, and captures the result.
    /// Nothing here forces a repaint by itself: if the host did not invalidate its visual,
    /// the frame still shows the previous content.
    /// </summary>
    public static HostFrame Rerender(TuiHostElement host)
    {
        StaTest.Pump();
        int width = (int)Math.Round(host.ActualWidth);
        int height = (int)Math.Round(host.ActualHeight);
        return Render(host, width, height);
    }

    private static HostFrame Capture(TuiHostElement host, int pixelWidth, int pixelHeight)
    {
        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);

        var pixels = new byte[pixelWidth * pixelHeight * 4];
        bitmap.CopyPixels(pixels, pixelWidth * 4, 0);

        var (cellWidth, cellHeight) = MeasureCell(host);
        return new HostFrame(pixelWidth, pixelHeight, cellWidth, cellHeight, pixels);
    }
}
