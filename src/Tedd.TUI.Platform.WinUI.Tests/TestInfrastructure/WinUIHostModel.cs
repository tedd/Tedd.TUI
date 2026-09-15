using SkiaSharp;
using Tedd.TUI.Surface.Skia;
using Windows.System;

// Inside Tedd.TUI.* namespaces the unqualified Point/Size/Rect are the TUI types.
using WinPoint = Windows.Foundation.Point;

namespace Tedd.TUI.Platform.WinUI.Tests.TestInfrastructure;

/// <summary>
/// Reproduces the glue <c>TuiHostControl</c> puts between WinUI and the shared
/// <see cref="TuiSurfaceController"/> / <see cref="SkiaCellSurface"/>, minus the XAML
/// <c>UserControl</c>/<c>SKXamlCanvas</c> shell, which cannot be activated in a plain process
/// (<c>Microsoft.UI.Xaml.Controls.UserControl..ctor</c> fails with REGDB_E_CLASSNOTREG without a
/// WinUI <c>Application</c>). Every conversion below is copied from the host source so the tests
/// exercise the same arithmetic the real control applies:
/// <list type="bullet">
/// <item>pointer position (DIPs) → fractional cell: <c>position * RasterizationScale / cell size</c>,
/// clamped so the integer cell stays inside the grid (<c>ToCell</c>);</item>
/// <item>wheel: <c>MouseWheelDelta</c> (±120 per notch) forwarded untouched, a delta of 0 dropped;</item>
/// <item>keyboard: control keys and Ctrl/Alt chords go through <c>KeyDown</c> + <see cref="WinUIKeyMapper.Map"/>,
/// printable text through <c>CharacterReceived</c> + <see cref="WinUIKeyMapper.MapChar"/> with control
/// characters filtered out;</item>
/// <item>paint: <c>CellsForSize</c> → <c>RenderFrame</c> with the surface capabilities → <c>SkiaCellSurface.Draw</c>,
/// or the error text when <c>LoadError</c> is set;</item>
/// <item>repaint requests are coalesced until the next paint.</item>
/// </list>
/// The one deliberate deviation: the host reads the live modifier state through
/// <c>WinUIKeyMapper.GetCurrentModifiers()</c> (needs an input thread); here the modifiers are
/// passed in explicitly. The host also registers <c>WinUIClipboard</c> in its constructor; that is
/// process-global state and is covered separately by <c>WinUIClipboardTests</c>.
/// </summary>
public sealed class WinUIHostModel : IDisposable
{
    public TuiSurfaceController Controller { get; } = new();

    /// <summary>Mirrors <c>TuiHostControl.MonoFontFamily</c>.</summary>
    public string? MonoFontFamily { get; private set; }

    /// <summary>Mirrors <c>TuiHostControl.MonoFontSize</c> (logical pixels).</summary>
    public double MonoFontSize { get; private set; }

    /// <summary>Stands in for <c>XamlRoot.RasterizationScale</c>.</summary>
    public double RasterizationScale { get; }

    public int Columns { get; private set; }
    public int Rows { get; private set; }

    /// <summary>How many times the host would have queued <c>SKXamlCanvas.Invalidate()</c>.</summary>
    public int InvalidateRequests { get; private set; }

    private SkiaCellSurface? _surface;
    private double _lastScale = 1.0;
    private bool _invalidateQueued;

    public WinUIHostModel(string? monoFontFamily = null, double monoFontSize = 16.0, double rasterizationScale = 1.0)
    {
        MonoFontFamily = monoFontFamily;
        MonoFontSize = monoFontSize;
        RasterizationScale = rasterizationScale;
        Controller.RenderRequested += OnTuiRenderRequested;
    }

    /// <summary>The surface the host would currently paint with (created lazily like <c>EnsureSurface</c>).</summary>
    public SkiaCellSurface Surface => EnsureSurface(RasterizationScale);

    // TuiHostControl.OnTuiRenderRequested: one queued Invalidate per frame.
    private void OnTuiRenderRequested()
    {
        if (_invalidateQueued)
            return;
        _invalidateQueued = true;
        InvalidateRequests++;
    }

    // TuiHostControl.EnsureSurface
    private SkiaCellSurface EnsureSurface(double scale)
    {
        if (_surface == null || Math.Abs(scale - _lastScale) > 0.001)
        {
            _surface?.Dispose();
            _surface = new SkiaCellSurface(MonoFontFamily, (float)(MonoFontSize * scale));
            _lastScale = scale;
        }
        return _surface;
    }

    // TuiHostControl.OnFontChanged
    public void ChangeFont(string? monoFontFamily, double monoFontSize)
    {
        MonoFontFamily = monoFontFamily;
        MonoFontSize = monoFontSize;
        _surface?.Dispose();
        _surface = null;
        InvalidateRequests++;
    }

    /// <summary>
    /// Mirrors <c>OnPaintSurface</c> for a canvas of the given pixel size. Returns the rendered
    /// frame, or <c>null</c> when the host would have drawn <c>LoadError</c> instead.
    /// </summary>
    public VirtualBuffer? Paint(int pixelWidth, int pixelHeight)
    {
        _invalidateQueued = false; // the queued dispatcher callback ran
        var surface = EnsureSurface(RasterizationScale);
        (Columns, Rows) = surface.CellsForSize(pixelWidth, pixelHeight);

        if (Controller.LoadError != null)
            return null;

        return Controller.RenderFrame(Columns, Rows, surface.CreateCapabilities());
    }

    /// <summary>Same as <see cref="Paint"/> but also rasterises the frame the way the host does.</summary>
    public SKBitmap PaintToBitmap(int pixelWidth, int pixelHeight)
    {
        var info = new SKImageInfo(pixelWidth, pixelHeight);
        using var skSurface = SKSurface.Create(info);
        var canvas = skSurface.Canvas;
        canvas.Clear(SKColors.Black);

        var buffer = Paint(pixelWidth, pixelHeight);
        var surface = Surface;
        if (buffer == null)
            DrawError(canvas, surface, Controller.LoadError!);
        else
            surface.Draw(buffer, canvas);

        using var image = skSurface.Snapshot();
        return SKBitmap.FromImage(image);
    }

    // TuiHostControl.DrawError
    private static void DrawError(SKCanvas canvas, SkiaCellSurface surface, string message)
    {
        using var paint = new SKPaint { Color = new SKColor(0xFF, 0x45, 0x00), IsAntialias = true };
        using var font = new SKFont(SKTypeface.CreateDefault(), surface.FontSize);
        float y = surface.CellHeight;
        foreach (var line in message.Split('\n'))
        {
            canvas.DrawText(line.TrimEnd(), 4, y, SKTextAlign.Left, font, paint);
            y += surface.CellHeight;
        }
    }

    // ---------------------------------------------------------------- input (copied from the host)

    /// <summary>Pointer position in logical pixels → fractional cell, clamped into the grid.</summary>
    public (double X, double Y) ToCell(WinPoint position)
    {
        var surface = EnsureSurface(_lastScale);
        double cx = Math.Clamp(position.X * _lastScale / surface.CellWidth, 0.0, Math.Max(0, Columns - 1) + 0.999);
        double cy = Math.Clamp(position.Y * _lastScale / surface.CellHeight, 0.0, Math.Max(0, Rows - 1) + 0.999);
        return (cx, cy);
    }

    /// <summary>Logical-pixel position of the centre of a cell (inverse of <see cref="ToCell"/>).</summary>
    public WinPoint CellCenter(int cellX, int cellY) =>
        new((cellX + 0.5) * Surface.CellWidth / RasterizationScale, (cellY + 0.5) * Surface.CellHeight / RasterizationScale);

    /// <summary>OnPointerPressed. Returns what the host sets <c>e.Handled</c> to.</summary>
    public bool PointerPressed(WinPoint position, bool isLeftButtonPressed = true)
    {
        if (!isLeftButtonPressed)
            return false;
        var (cx, cy) = ToCell(position);
        Controller.MouseDown(cx, cy);
        return true;
    }

    /// <summary>OnPointerReleased.</summary>
    public void PointerReleased(WinPoint position)
    {
        var (cx, cy) = ToCell(position);
        Controller.MouseUp(cx, cy);
    }

    /// <summary>OnPointerMoved.</summary>
    public void PointerMoved(WinPoint position)
    {
        var (cx, cy) = ToCell(position);
        Controller.MouseMove(cx, cy);
    }

    /// <summary>OnPointerWheelChanged with <c>PointerPointProperties.MouseWheelDelta</c>. Returns <c>e.Handled</c>.</summary>
    public bool PointerWheelChanged(WinPoint position, int mouseWheelDelta)
    {
        if (mouseWheelDelta == 0)
            return false;
        var (cx, cy) = ToCell(position);
        Controller.MouseWheel(cx, cy, mouseWheelDelta);
        return true;
    }

    /// <summary>OnKeyDown. Returns <c>e.Handled</c>; false means the host left the key to CharacterReceived.</summary>
    public bool KeyDown(VirtualKey key, ConsoleModifiers modifiers = 0)
    {
        ConsoleKey? mapped;
        if (WinUIKeyMapper.IsControlKey(key))
            mapped = WinUIKeyMapper.Map(key);
        else if ((modifiers & (ConsoleModifiers.Control | ConsoleModifiers.Alt)) != 0)
            mapped = WinUIKeyMapper.Map(key);
        else
            return false; // plain printable input arrives via CharacterReceived

        if (mapped == null)
            return false;

        Controller.ProcessKey(mapped.Value, '\0', modifiers);
        return true;
    }

    /// <summary>OnCharacterReceived. Returns <c>e.Handled</c>.</summary>
    public bool CharacterReceived(char c, ConsoleModifiers modifiers = 0)
    {
        if (c < ' ' || c == '\x7f')
            return false;
        Controller.ProcessKey(WinUIKeyMapper.MapChar(c), c, modifiers);
        return true;
    }

    /// <summary>Feeds every character of <paramref name="text"/> through <see cref="CharacterReceived"/>.</summary>
    public void Type(string text)
    {
        foreach (var c in text)
            CharacterReceived(c);
    }

    /// <summary>
    /// First grid cell (row-major) whose hit test lands on <paramref name="element"/> or one of its
    /// descendants. Keeps the tests independent of how a control lays itself out.
    /// </summary>
    public (int X, int Y) FindCell(UIElement element)
    {
        foreach (var cell in FindCells(element))
            return cell;
        throw new InvalidOperationException($"{element.GetType().Name} occupies no cell in the {Columns}x{Rows} grid.");
    }

    public IEnumerable<(int X, int Y)> FindCells(UIElement element)
    {
        var window = Controller.Window;
        for (int y = 0; y < Rows; y++)
        {
            for (int x = 0; x < Columns; x++)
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

    public void Dispose() => _surface?.Dispose();
}
