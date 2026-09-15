using SkiaSharp;
using SkiaSharp.Views.Maui;
using Tedd.TUI.Surface.Skia;

namespace Tedd.TUI.Platform.Maui.Tests.TestInfrastructure;

/// <summary>
/// Drives a <see cref="TuiHostView"/> without a MAUI handler or platform window.
/// <c>SKCanvasViewHandler</c> talks to the view through the <see cref="ISKCanvasView"/>
/// interface (<c>OnPaintSurface</c>, <c>OnTouch</c>), so this helper does the same: it paints
/// the view onto an off-screen <see cref="SKSurface"/> of a fixed pixel size and synthesises
/// <see cref="SKTouchEventArgs"/> in canvas pixels, exactly what the platform canvas would hand
/// the view. No production seam is required.
/// </summary>
/// <remarks>
/// <see cref="TuiHostView"/> derives its pixel scale from <c>VisualElement.Width</c>; with no
/// layout pass that is -1, so the view paints at scale 1.0 and its cell metrics equal a
/// <see cref="SkiaCellSurface"/> built from the same font settings, which is what
/// <see cref="Cells"/> exposes for coordinate math.
/// </remarks>
public sealed class HeadlessHost : IDisposable
{
    public TuiHostView View { get; }
    public int PixelWidth { get; }
    public int PixelHeight { get; }

    /// <summary>Cell metrics matching what the view paints with (font family/size at scale 1).</summary>
    public SkiaCellSurface Cells { get; }

    private SKBitmap? _lastFrame;

    public HeadlessHost(TuiHostView view, int pixelWidth = 320, int pixelHeight = 160)
    {
        MauiTestEnvironment.Ensure();
        View = view;
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        Cells = new SkiaCellSurface(view.FontFamily, (float)view.FontSize);
    }

    public float CellWidth => Cells.CellWidth;
    public float CellHeight => Cells.CellHeight;

    /// <summary>The pixels of the most recent <see cref="Paint"/> (painting first if needed).</summary>
    public SKBitmap Frame => _lastFrame ?? Paint();

    /// <summary>Paints one frame the way the platform canvas does and returns its pixels.</summary>
    public SKBitmap Paint()
    {
        var info = new SKImageInfo(PixelWidth, PixelHeight);
        using var surface = SKSurface.Create(info);
        ((ISKCanvasView)View).OnPaintSurface(new SKPaintSurfaceEventArgs(surface, info));
        using var image = surface.Snapshot();
        _lastFrame?.Dispose();
        _lastFrame = SKBitmap.FromImage(image);
        return _lastFrame;
    }

    /// <summary>Colour at the centre of a cell in the last painted frame.</summary>
    public SKColor PixelAtCell(int cellX, int cellY) =>
        Frame.GetPixel((int)((cellX + 0.5f) * CellWidth), (int)((cellY + 0.5f) * CellHeight));

    /// <summary>True when any pixel inside the cell differs from <paramref name="background"/> (i.e. a glyph was drawn).</summary>
    public bool CellHasInk(int cellX, int cellY, SKColor background)
    {
        var frame = Frame;
        int x0 = (int)(cellX * CellWidth), x1 = (int)((cellX + 1) * CellWidth);
        int y0 = (int)(cellY * CellHeight), y1 = (int)((cellY + 1) * CellHeight);
        for (int y = y0; y < y1 && y < frame.Height; y++)
            for (int x = x0; x < x1 && x < frame.Width; x++)
                if (frame.GetPixel(x, y) != background)
                    return true;
        return false;
    }

    // ---------------------------------------------------------------- touch

    /// <summary>Canvas-pixel position of the centre of a cell.</summary>
    public SKPoint CellCenter(int cellX, int cellY) => new((cellX + 0.5f) * CellWidth, (cellY + 0.5f) * CellHeight);

    /// <summary>Sends one touch event through the handler seam and returns it so <c>Handled</c> can be inspected.</summary>
    public SKTouchEventArgs Touch(SKTouchAction action, SKPoint location, bool inContact, int wheelDelta = 0, long id = 1)
    {
        var args = wheelDelta == 0
            ? new SKTouchEventArgs(id, action, location, inContact)
            : new SKTouchEventArgs(id, action, SKMouseButton.Unknown, SKTouchDeviceType.Mouse, location, inContact, wheelDelta);
        ((ISKCanvasView)View).OnTouch(args);
        return args;
    }

    public bool Press(SKPoint location) => Touch(SKTouchAction.Pressed, location, inContact: true).Handled;
    public bool Move(SKPoint location) => Touch(SKTouchAction.Moved, location, inContact: true).Handled;
    public bool Release(SKPoint location) => Touch(SKTouchAction.Released, location, inContact: false).Handled;
    public bool Wheel(SKPoint location, int delta) => Touch(SKTouchAction.WheelChanged, location, inContact: false, wheelDelta: delta).Handled;

    /// <summary>Press and release at the same spot (a tap / left click).</summary>
    public bool Tap(SKPoint location)
    {
        Press(location);
        return Release(location);
    }

    // ---------------------------------------------------------------- layout lookup

    /// <summary>
    /// First grid cell (row-major) whose hit test lands on <paramref name="element"/> or one of its
    /// descendants, so tests do not depend on how a control lays itself out. Paint first.
    /// </summary>
    public (int X, int Y) FindCell(UIElement element)
    {
        foreach (var cell in FindCells(element))
            return cell;
        throw new InvalidOperationException($"{element.GetType().Name} occupies no cell in the {View.Columns}x{View.Rows} grid.");
    }

    public IEnumerable<(int X, int Y)> FindCells(UIElement element)
    {
        var window = View.HostedWindow;
        for (int y = 0; y < View.Rows; y++)
        {
            for (int x = 0; x < View.Columns; x++)
            {
                for (var hit = window.InputHitTest(x, y)?.Element; hit != null; hit = hit.Parent)
                {
                    if (ReferenceEquals(hit, element))
                    {
                        yield return (x, y);
                        break;
                    }
                }
            }
        }
    }

    public void Dispose()
    {
        _lastFrame?.Dispose();
        Cells.Dispose();
    }
}
