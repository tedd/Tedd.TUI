using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Tedd.TUI.Platform.Wpf.Tests.TestInfrastructure;

// Inside the Tedd.TUI.* namespace the TUI types win name lookups; alias the colliding
// WPF types explicitly, as TuiHostElement does.
using WpfColor = System.Windows.Media.Color;

namespace Tedd.TUI.Platform.Wpf.Tests;

/// <summary>
/// Bitmap graphics: a <see cref="GraphicPlacement"/> emitted by hosted content must be
/// composited over the cell grid at the placement's cell rectangle with the right colours.
/// </summary>
public class TuiHostElementGraphicsTests
{
    private static readonly WpfColor Black = WpfColor.FromRgb(0, 0, 0);
    private static readonly WpfColor Red = WpfColor.FromRgb(255, 0, 0);
    private static readonly WpfColor Green = WpfColor.FromRgb(0, 200, 0);

    /// <summary>A TUI element whose only output is one bitmap placement at a cell offset inside itself.</summary>
    private sealed class PlacementElement : UIElement
    {
        public GraphicPlacement Placement;

        public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
        {
            var placement = Placement;
            placement.CharX += RenderSize.X + offsetX;
            placement.CharY += RenderSize.Y + offsetY;
            buffer.AddGraphic(placement);
        }
    }

    private static TuiHostElement HostFor(GraphicPlacement placement) => new()
    {
        Window = new TuiWindow
        {
            Background = TuiColor.Black,
            Content = new PlacementElement { Placement = placement }
        }
    };

    private static byte[] SolidRgba(int width, int height, byte r, byte g, byte b, byte a = 255)
    {
        var rgba = new byte[width * height * 4];
        for (int i = 0; i < rgba.Length; i += 4)
        {
            rgba[i] = r;
            rgba[i + 1] = g;
            rgba[i + 2] = b;
            rgba[i + 3] = a;
        }
        return rgba;
    }

    private static byte[] EncodePng(int width, int height, WpfColor color)
    {
        var bgra = new byte[width * height * 4];
        for (int i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = color.B;
            bgra[i + 1] = color.G;
            bgra[i + 2] = color.R;
            bgra[i + 3] = 255;
        }
        var source = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, bgra, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static void AssertSolid(HostFrame frame, int column, int row, WpfColor color, int tolerance)
    {
        var cell = frame.Cell(column, row);
        Assert.True(frame.Fraction(cell, color, tolerance) > 0.9,
            $"cell ({column}, {row}) should be {color}, dominant colour is {frame.Dominant(cell)}");
    }

    [Fact]
    public void RawRgbaPlacement_IsCompositedAtItsCellRectangle()
    {
        StaTest.Run(() =>
        {
            var host = HostFor(new GraphicPlacement
            {
                CharX = 3, CharY = 1, CharWidth = 2, CharHeight = 2,
                Pixels = SolidRgba(2, 2, 255, 0, 0), PixelWidth = 2, PixelHeight = 2
            });
            var frame = HostRender.RenderCells(host, 10, 5);

            foreach (var (column, row) in new[] { (3, 1), (4, 1), (3, 2), (4, 2) })
                AssertSolid(frame, column, row, Red, tolerance: 8);

            foreach (var (column, row) in new[] { (2, 1), (5, 1), (3, 0), (3, 3), (0, 0), (9, 4) })
            {
                AssertSolid(frame, column, row, Black, tolerance: 2);
                Assert.True(frame.Coverage(frame.Cell(column, row), Black, Red) < 0.02, $"no red may leak into cell ({column}, {row})");
            }
        });
    }

    [Fact]
    public void RawRgbaPlacement_HonoursChannelOrderAndAlpha()
    {
        StaTest.Run(() =>
        {
            // Left half opaque in an asymmetric colour (catches an R/B swap), right half fully transparent.
            const int size = 8;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int i = (y * size + x) * 4;
                    if (x < size / 2)
                    {
                        rgba[i] = 200;
                        rgba[i + 1] = 30;
                        rgba[i + 2] = 90;
                        rgba[i + 3] = 255;
                    }
                }

            var host = HostFor(new GraphicPlacement
            {
                CharX = 2, CharY = 1, CharWidth = 4, CharHeight = 2,
                Pixels = rgba, PixelWidth = size, PixelHeight = size
            });
            var frame = HostRender.RenderCells(host, 10, 5);

            var expected = WpfColor.FromRgb(200, 30, 90);
            var swapped = WpfColor.FromRgb(90, 30, 200);
            AssertSolid(frame, 2, 1, expected, tolerance: 8);
            AssertSolid(frame, 2, 2, expected, tolerance: 8);
            Assert.Equal(0.0, frame.Fraction(frame.Cell(2, 1), swapped, 8));

            // The transparent half leaves the black cell background visible.
            AssertSolid(frame, 5, 1, Black, tolerance: 2);
            AssertSolid(frame, 5, 2, Black, tolerance: 2);
        });
    }

    [Fact]
    public void EncodedPngPlacement_IsDecodedAndComposited()
    {
        StaTest.Run(() =>
        {
            var host = HostFor(new GraphicPlacement
            {
                CharX = 1, CharY = 1, CharWidth = 3, CharHeight = 2,
                ImageData = EncodePng(4, 4, Green), MediaType = "image/png"
            });
            var frame = HostRender.RenderCells(host, 10, 5);

            foreach (var (column, row) in new[] { (1, 1), (2, 1), (3, 2) })
                AssertSolid(frame, column, row, Green, tolerance: 4);
            AssertSolid(frame, 4, 1, Black, tolerance: 2);
            AssertSolid(frame, 1, 3, Black, tolerance: 2);
        });
    }

    [Fact]
    public void EncodedImageData_TakesPrecedenceOverRawPixels()
    {
        StaTest.Run(() =>
        {
            var host = HostFor(new GraphicPlacement
            {
                CharX = 0, CharY = 0, CharWidth = 2, CharHeight = 2,
                ImageData = EncodePng(4, 4, Green), MediaType = "image/png",
                Pixels = SolidRgba(2, 2, 255, 0, 0), PixelWidth = 2, PixelHeight = 2
            });
            var frame = HostRender.RenderCells(host, 6, 4);

            AssertSolid(frame, 0, 0, Green, tolerance: 4);
            AssertSolid(frame, 1, 1, Green, tolerance: 4);
            Assert.True(frame.Coverage(frame.Cell(0, 0), Black, Red) < 0.9, "the raw red pixels must not be what is drawn");
        });
    }

    [Fact]
    public void UndecodablePlacement_IsSkippedWithoutBreakingTheFrame()
    {
        StaTest.Run(() =>
        {
            var host = HostFor(new GraphicPlacement
            {
                CharX = 1, CharY = 1, CharWidth = 2, CharHeight = 2,
                ImageData = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, MediaType = "image/png"
            });
            var frame = HostRender.RenderCells(host, 6, 4);

            AssertSolid(frame, 1, 1, Black, tolerance: 2);
            AssertSolid(frame, 2, 2, Black, tolerance: 2);
        });
    }
}
