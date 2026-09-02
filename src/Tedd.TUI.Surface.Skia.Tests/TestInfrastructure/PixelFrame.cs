using System;
using SkiaSharp;

namespace Tedd.TUI.Surface.Skia.Tests.TestInfrastructure;

/// <summary>
/// A rendered raster frame plus the cell metrics it was painted with, giving tests
/// per-pixel and per-cell access to what a Skia-backed host actually put on screen.
/// </summary>
internal sealed class PixelFrame : IDisposable
{
    private readonly SKBitmap _bitmap;

    private PixelFrame(SKBitmap bitmap, float cellWidth, float cellHeight)
    {
        _bitmap = bitmap;
        CellWidth = cellWidth;
        CellHeight = cellHeight;
    }

    public int Width => _bitmap.Width;

    public int Height => _bitmap.Height;

    public float CellWidth { get; }

    public float CellHeight { get; }

    public SKColor this[int x, int y] => _bitmap.GetPixel(x, y);

    public static PixelFrame FromImage(SKImage image, float cellWidth, float cellHeight) =>
        new(SKBitmap.FromImage(image), cellWidth, cellHeight);

    /// <summary>
    /// Paints a buffer the way every Skia-backed host does — clear the canvas, then hand
    /// the grid to the shared cell surface — into an image sized to the whole grid.
    /// </summary>
    public static PixelFrame Draw(SkiaCellSurface surface, VirtualBuffer buffer, SKColor clear)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(buffer);

        var (width, height) = surface.SizeForCells(buffer.Width, buffer.Height);
        var info = new SKImageInfo(
            Math.Max(1, (int)MathF.Ceiling(width)),
            Math.Max(1, (int)MathF.Ceiling(height)),
            SKColorType.Bgra8888,
            SKAlphaType.Premul);

        using var target = SKSurface.Create(info);
        target.Canvas.Clear(clear);
        surface.Draw(buffer, target.Canvas);
        target.Canvas.Flush();

        using var image = target.Snapshot();
        return FromImage(image, surface.CellWidth, surface.CellHeight);
    }

    /// <summary>
    /// Pixel bounds of one cell, clipped to the frame. Cell widths are usually fractional,
    /// and Skia rounds the aliased background run rectangles to whole pixels, so the same
    /// rounding is applied here to keep cell edges aligned with the runs that were painted.
    /// </summary>
    public SKRectI CellBounds(int cellX, int cellY) => new(
        Math.Clamp(RoundToPixel(cellX * CellWidth), 0, Width),
        Math.Clamp(RoundToPixel(cellY * CellHeight), 0, Height),
        Math.Clamp(RoundToPixel((cellX + 1) * CellWidth), 0, Width),
        Math.Clamp(RoundToPixel((cellY + 1) * CellHeight), 0, Height));

    /// <summary>
    /// How much of a cell is foreground: the mean position of its pixels along the line
    /// from <paramref name="background"/> to <paramref name="foreground"/>. 0 for a blank
    /// cell, 1 for a solid block, and in between for the partial shades a scrollbar track
    /// is drawn with — antialiasing and glyph dithering included, which a plain
    /// "which color is it nearer" count would round away.
    /// </summary>
    public double ForegroundInk(int cellX, int cellY, TuiColor foreground, TuiColor background)
    {
        double deltaRed = foreground.R - background.R;
        double deltaGreen = foreground.G - background.G;
        double deltaBlue = foreground.B - background.B;
        double lengthSquared = deltaRed * deltaRed + deltaGreen * deltaGreen + deltaBlue * deltaBlue;
        if (lengthSquared == 0)
            return 0;

        var bounds = CellBounds(cellX, cellY);
        double total = 0;
        int count = 0;

        for (int y = bounds.Top; y < bounds.Bottom; y++)
        {
            for (int x = bounds.Left; x < bounds.Right; x++)
            {
                var pixel = this[x, y];
                double projection =
                    ((pixel.Red - background.R) * deltaRed +
                     (pixel.Green - background.G) * deltaGreen +
                     (pixel.Blue - background.B) * deltaBlue) / lengthSquared;
                total += Math.Clamp(projection, 0, 1);
                count++;
            }
        }

        return count == 0 ? 0 : total / count;
    }

    /// <summary>Describes a pixel for assertion failure messages.</summary>
    public string Describe(int x, int y)
    {
        var pixel = this[x, y];
        return $"pixel ({x}, {y}) = #{pixel.Red:X2}{pixel.Green:X2}{pixel.Blue:X2}{pixel.Alpha:X2}";
    }

    /// <summary>
    /// Skia snaps an aliased rectangle to whole pixels with <c>floor(v + 0.5)</c>; matching
    /// that exactly keeps a cell boundary that lands mid-pixel on the same side here as it
    /// did when the run was filled.
    /// </summary>
    private static int RoundToPixel(float value) => (int)MathF.Floor(value + 0.5f);

    public void Dispose() => _bitmap.Dispose();
}
