using Avalonia; // VisualExtensions.TranslatePoint lives in the root namespace in 12.x
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Tedd.TUI.Surface.Skia;

// Inside the Tedd.TUI.* namespace the TUI types win name lookups (Window, Point, Size,
// Rect, UIElement ...); the colliding Avalonia types are aliased explicitly.
using AvPoint = Avalonia.Point;
using AvVector = Avalonia.Vector;
using AvWindow = Avalonia.Controls.Window;

namespace Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure;

/// <summary>
/// A headless Avalonia window that hosts a <see cref="TuiHostControl"/> sized to an exact
/// number of TUI cells, with cell-addressed input helpers and frame capture.
/// </summary>
internal sealed class HeadlessTuiHost : IDisposable
{
    public HeadlessTuiHost(TuiWindow content, int columns, int rows,
        int extraPixelsX = 0, int extraPixelsY = 0, double renderScaling = 1.0)
        : this(new TuiHostControl { Window = content }, columns, rows, extraPixelsX, extraPixelsY, renderScaling)
    {
    }

    public HeadlessTuiHost(TuiHostControl host, int columns, int rows,
        int extraPixelsX = 0, int extraPixelsY = 0, double renderScaling = 1.0)
    {
        Host = host;
        Window = new AvWindow { Content = host };
        if (renderScaling != 1.0)
            Window.SetRenderScaling(renderScaling);
        Scale = Window.RenderScaling;

        // The same font settings as the control give the same cell metrics, so tests can
        // translate cells to pixels without reaching into the control.
        Metrics = new SkiaCellSurface(host.FontFamily, (float)(host.FontSize * Scale));

        SetPixelSize(
            (int)Math.Ceiling(columns * Metrics.CellWidth) + extraPixelsX,
            (int)Math.Ceiling(rows * Metrics.CellHeight) + extraPixelsY);
        Window.Show();
        Flush();
    }

    public AvWindow Window { get; }
    public TuiHostControl Host { get; }
    public SkiaCellSurface Metrics { get; }
    public double Scale { get; }

    /// <summary>Client size of the window in device pixels.</summary>
    public int PixelWidth { get; private set; }
    public int PixelHeight { get; private set; }

    private void SetPixelSize(int pixelWidth, int pixelHeight)
    {
        PixelWidth = pixelWidth;
        PixelHeight = pixelHeight;
        Window.Width = pixelWidth / Scale;
        Window.Height = pixelHeight / Scale;
    }

    /// <summary>Resizes the window to a new whole-cell grid and runs the resulting layout pass.</summary>
    public void Resize(int columns, int rows)
    {
        SetPixelSize(
            (int)Math.Ceiling(columns * Metrics.CellWidth),
            (int)Math.Ceiling(rows * Metrics.CellHeight));
        Flush();
    }

    /// <summary>Runs every queued dispatcher job (posted invalidations, layout).</summary>
    public void Flush() => Dispatcher.UIThread.RunJobs();

    /// <summary>Flushes the dispatcher, renders a frame through Avalonia's headless Skia pipeline and captures it.</summary>
    public PixelFrame Capture()
    {
        Flush();
        using var bitmap = Window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The headless window produced no frame.");
        var origin = Host.TranslatePoint(new AvPoint(0, 0), Window) ?? new AvPoint(0, 0);
        return PixelFrame.FromBitmap(bitmap, Metrics.CellWidth, Metrics.CellHeight,
            (int)Math.Round(origin.X * Scale), (int)Math.Round(origin.Y * Scale));
    }

    /// <summary>Renders the hosted window into a fresh cell buffer at the host's current grid size.</summary>
    public VirtualBuffer RenderBuffer()
    {
        var buffer = new VirtualBuffer(Host.Columns, Host.Rows);
        Host.HostedWindow.Render(buffer, 0, 0);
        return buffer;
    }

    /// <summary>The colour the Skia surface paints behind a cell: its background, or black when it has none.</summary>
    public static TuiColor CellBackground(VirtualBuffer buffer, int x, int y)
    {
        var background = buffer.GetPixel(x, y).Background;
        return background.A > 0 ? background : TuiColor.FromRgb(0, 0, 0);
    }

    // ------------------------------------------------------------ coordinates

    /// <summary>Window point (device-independent) at fractional cell coordinates; (x + 0.5, y + 0.5) is a cell centre.</summary>
    public AvPoint CellPoint(double cellX, double cellY)
    {
        var local = new AvPoint(cellX * Metrics.CellWidth / Scale, cellY * Metrics.CellHeight / Scale);
        return Host.TranslatePoint(local, Window) ?? local;
    }

    public AvPoint CellCenter(int cellX, int cellY) => CellPoint(cellX + 0.5, cellY + 0.5);

    /// <summary>Centre of the cell at <paramref name="localX"/>/<paramref name="localY"/> inside a hosted TUI element.</summary>
    public AvPoint CenterOf(UIElement element, int localX = 0, int localY = 0)
    {
        var cell = element.PointToScreen(new Point(localX, localY));
        return CellCenter(cell.X, cell.Y);
    }

    // ------------------------------------------------------------ input

    /// <summary>Gives the host control Avalonia keyboard focus, as a user's first click would.</summary>
    public void FocusHost()
    {
        Host.Focus();
        Flush();
    }

    public void MouseDown(AvPoint point, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None) =>
        Window.MouseDown(point, button, modifiers);

    public void MouseMove(AvPoint point, RawInputModifiers modifiers = RawInputModifiers.None) =>
        Window.MouseMove(point, modifiers);

    public void MouseUp(AvPoint point, MouseButton button = MouseButton.Left, RawInputModifiers modifiers = RawInputModifiers.None) =>
        Window.MouseUp(point, button, modifiers);

    public void Click(AvPoint point)
    {
        MouseDown(point);
        MouseUp(point);
    }

    public void Click(int cellX, int cellY) => Click(CellCenter(cellX, cellY));

    /// <summary>Wheel rotation in notches; negative scrolls down (towards the end of the content).</summary>
    public void Wheel(AvPoint point, double notches) =>
        Window.MouseWheel(point, new AvVector(0, notches), RawInputModifiers.None);

    public void KeyPress(Key key, RawInputModifiers modifiers = RawInputModifiers.None) =>
        Window.KeyPress(key, modifiers, PhysicalKey.None, null);

    public void TypeText(string text) => Window.KeyTextInput(text);

    public void Dispose()
    {
        Window.Close();
        Metrics.Dispose();
    }
}
