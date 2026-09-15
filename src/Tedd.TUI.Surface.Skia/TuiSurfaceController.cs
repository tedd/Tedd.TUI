using System;
using System.Collections.Generic;
using System.IO;

namespace Tedd.TUI.Surface.Skia;

/// <summary>
/// Framework-agnostic host logic shared by the Skia-based platform hosts (Avalonia,
/// WinUI, MAUI): resolves the hosted <see cref="TuiWindow"/> from an explicit window /
/// inline XAML / XAML file, requests repaints when the TUI invalidates, renders frames
/// into a <see cref="VirtualBuffer"/>, and forwards input in cell coordinates.
/// </summary>
public sealed class TuiSurfaceController
{
    private TuiWindow? _window;
    private bool _initialFocusDone;
    private int _lastMouseCellX = -1, _lastMouseCellY = -1;
    private double _lastMouseXF = double.NaN, _lastMouseYF = double.NaN;

    /// <summary>Explicit window to host; takes precedence over <see cref="Xaml"/> and <see cref="Source"/>.</summary>
    public TuiWindow? ExplicitWindow { get; private set; }

    /// <summary>Inline TUI XAML markup.</summary>
    public string? Xaml { get; private set; }

    /// <summary>Path to a TUI XAML file (absolute, or relative to the current/app base directory).</summary>
    public string? Source { get; private set; }

    /// <summary>Event/x:Name binding target for loaded markup.</summary>
    public object? Controller { get; private set; }

    /// <summary>Set when resolving the window content failed; hosts should display it.</summary>
    public string? LoadError { get; private set; }

    /// <summary>
    /// Raised (possibly from a non-UI thread) whenever the hosted TUI needs a repaint.
    /// Hosts marshal this to their UI thread and invalidate their surface. Invalidations
    /// are coalesced until the next <see cref="RenderFrame"/>.
    /// </summary>
    public event Action? RenderRequested;

    private bool _renderPending;

    /// <summary>The hosted window, resolving it on first access.</summary>
    public TuiWindow Window => EnsureWindow();

    /// <summary>Replaces the content configuration and detaches any current window.</summary>
    public void SetContent(TuiWindow? window = null, string? xaml = null, string? source = null, object? controller = null)
    {
        DetachWindow();
        ExplicitWindow = window;
        Xaml = xaml;
        Source = source;
        Controller = controller;
        LoadError = null;
        RequestRender();
    }

    private TuiWindow EnsureWindow()
    {
        if (_window != null)
            return _window;

        TuiWindow window;
        if (ExplicitWindow != null)
        {
            window = ExplicitWindow;
        }
        else
        {
            UIElement? root = null;
            try
            {
                var markup = Xaml ?? (Source != null ? ReadSourceFile(Source) : null);
                if (markup != null)
                    root = XamlLoader.Load(markup, Controller);
            }
            catch (Exception ex)
            {
                LoadError = ex.Message;
            }

            window = root as TuiWindow ?? new TuiWindow();
            if (root != null && root is not TuiWindow)
                window.Content = root;
        }

        _window = window;
        _window.VisualChanged += OnVisualChanged;
        _initialFocusDone = false;
        return _window;
    }

    private void DetachWindow()
    {
        if (_window == null)
            return;
        _window.VisualChanged -= OnVisualChanged;
        _window = null;
    }

    private static string ReadSourceFile(string source)
    {
        if (File.Exists(source))
            return File.ReadAllText(source);

        var baseCandidate = Path.Combine(AppContext.BaseDirectory, source);
        if (File.Exists(baseCandidate))
            return File.ReadAllText(baseCandidate);

        throw new FileNotFoundException($"TUI XAML file not found: '{source}' (also probed application base directory).", source);
    }

    private void OnVisualChanged(object? sender, EventArgs e) => RequestRender();

    private void RequestRender()
    {
        if (_renderPending)
            return;
        _renderPending = true;
        RenderRequested?.Invoke();
    }

    /// <summary>
    /// Runs one TUI frame: measure, arrange and render the window into a fresh buffer
    /// of <paramref name="columns"/> × <paramref name="rows"/> cells.
    /// </summary>
    public VirtualBuffer RenderFrame(int columns, int rows, SurfaceCapabilities capabilities)
    {
        _renderPending = false;

        var window = EnsureWindow();
        window.Capabilities = capabilities;
        window.Measure(new Size(columns, rows));
        window.Arrange(new Rect(0, 0, columns, rows));

        if (!_initialFocusDone)
        {
            _initialFocusDone = true;
            window.EnsureInitialFocus();
        }

        var buffer = new VirtualBuffer(columns, rows);
        if (capabilities.SupportsGraphics)
            buffer.Graphics = new List<GraphicPlacement>();
        window.Render(buffer, 0, 0);
        return buffer;
    }

    // ---------------------------------------------------------------- input forwarding

    // Intent: deliver a key press as the KeyDown/KeyUp pair the control library is written against.
    // Why:
    // - ButtonBase (Button, CheckBox, RadioButton, ToggleSwitch) arms on KeyDown and clicks on
    //   KeyUp (ClickMode.Release), which is what the terminal backends deliver. Forwarding only
    //   KeyDown left Enter and Space pressing a hosted button forever without ever clicking it,
    //   on every Skia-backed host.
    // - The pair is synthesized rather than taken from the toolkit's own key-up so that text
    //   input (which has no key-up of its own) and auto-repeat behave exactly like a terminal.
    // Verification: Skia, SDL2, Avalonia host tests press Enter on a hosted Button.
    /// <summary>Forwards one key press (KeyDown followed by KeyUp) to the hosted window.</summary>
    public void ProcessKey(ConsoleKey key, char keyChar, ConsoleModifiers modifiers)
    {
        var window = _window;
        if (window == null) return;
        window.ProcessKey(new KeyEventArgs(UIElement.KeyDownEvent) { Key = key, KeyChar = keyChar, Modifiers = modifiers });
        window.ProcessKey(new KeyEventArgs(UIElement.KeyUpEvent) { Key = key, KeyChar = keyChar, Modifiers = modifiers });
    }

    public void MouseDown(int cellX, int cellY, ConsoleModifiers modifiers = 0) => MouseDown(cellX + 0.5, cellY + 0.5, modifiers);

    public void MouseUp(int cellX, int cellY, ConsoleModifiers modifiers = 0) => MouseUp(cellX + 0.5, cellY + 0.5, modifiers);

    public void MouseMove(int cellX, int cellY, ConsoleModifiers modifiers = 0) => MouseMove(cellX + 0.5, cellY + 0.5, modifiers);

    /// <summary>Cell coordinates may be fractional; hosts with pixel-precision input should
    /// prefer these overloads so drags (e.g. scrollbar thumbs) get sub-cell resolution.
    /// <paramref name="modifiers"/> carries the keyboard modifiers held at the time, which
    /// list controls need for Shift/Control click selection gestures.</summary>
    public void MouseDown(double cellX, double cellY, ConsoleModifiers modifiers = 0) => SendMouse(cellX, cellY, UIElement.MouseDownEvent, modifiers);

    public void MouseUp(double cellX, double cellY, ConsoleModifiers modifiers = 0) => SendMouse(cellX, cellY, UIElement.MouseUpEvent, modifiers);

    /// <summary>
    /// Forwards a move only when the hovered cell changed, to avoid flooding the TUI.
    /// While an element holds mouse capture (a drag is in progress), every sub-cell
    /// change is forwarded instead so fine-grained drag tracking works.
    /// </summary>
    public void MouseMove(double cellX, double cellY, ConsoleModifiers modifiers = 0)
    {
        int cx = (int)Math.Floor(cellX);
        int cy = (int)Math.Floor(cellY);
        bool cellChanged = cx != _lastMouseCellX || cy != _lastMouseCellY;
        bool subCellChanged = cellX != _lastMouseXF || cellY != _lastMouseYF;
        bool captured = _window?.CapturedElement != null;

        if (!cellChanged && !(captured && subCellChanged))
            return;

        _lastMouseCellX = cx;
        _lastMouseCellY = cy;
        _lastMouseXF = cellX;
        _lastMouseYF = cellY;
        SendMouse(cellX, cellY, UIElement.MouseMoveEvent, modifiers);
    }

    private void SendMouse(double cellX, double cellY, RoutedEvent routedEvent, ConsoleModifiers modifiers)
    {
        _window?.ProcessMouse(new MouseEventArgs(routedEvent)
        {
            GlobalX = (int)Math.Floor(cellX),
            GlobalY = (int)Math.Floor(cellY),
            GlobalXF = cellX,
            GlobalYF = cellY,
            Modifiers = modifiers
        });
    }

    public void MouseWheel(int cellX, int cellY, int delta, ConsoleModifiers modifiers = 0) => MouseWheel(cellX + 0.5, cellY + 0.5, delta, modifiers);

    /// <summary>Forwards wheel rotation (WPF-style ±120 per notch) at the given cell position.</summary>
    public void MouseWheel(double cellX, double cellY, int delta, ConsoleModifiers modifiers = 0)
    {
        _window?.ProcessMouse(new MouseWheelEventArgs
        {
            GlobalX = (int)Math.Floor(cellX),
            GlobalY = (int)Math.Floor(cellY),
            GlobalXF = cellX,
            GlobalYF = cellY,
            Modifiers = modifiers,
            Delta = delta
        });
    }
}
