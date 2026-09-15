using System;
using System.Threading;

namespace Tedd.TUI.Controls;

/// <summary>
/// Shows and hides the tooltips of one <see cref="TuiWindow"/>. The window reports pointer
/// moves, clicks and key presses. The controller works out whose tooltip applies, waits its
/// <see cref="ToolTipService.InitialShowDelayProperty"/>, and shows it one row below the pointer.
/// </summary>
/// <remarks>
/// The delay runs on a timer thread, which only records that the tooltip is due and asks the
/// window to repaint. The tooltip itself is pushed from <see cref="OnLayout"/>, on the thread
/// that lays the window out, so only that thread ever touches the overlay list.
/// </remarks>
internal sealed class ToolTipController
{
    private readonly TuiWindow _window;
    private readonly Lock _timerLock = new();
    private Timer? _timer;
    private int _timerGeneration;
    private int _dueGeneration = -1;

    private UIElement? _lastHovered;
    private UIElement? _owner;
    private UIElement? _dismissedOwner;
    private int _pointerX;
    private int _pointerY;

    internal ToolTipController(TuiWindow window) => _window = window;

    /// <summary>The tooltip on screen, or null.</summary>
    internal ToolTip? Current { get; private set; }

    /// <summary>The element whose tooltip is showing or waiting for its delay, or null.</summary>
    internal UIElement? Owner => _owner;

    /// <summary>The pointer moved; <paramref name="hovered"/> is the element now under it.</summary>
    internal void OnPointerMoved(UIElement? hovered, int x, int y)
    {
        _pointerX = x;
        _pointerY = y;
        if (ReferenceEquals(hovered, _lastHovered))
            return;

        _lastHovered = hovered;
        var owner = FindOwner(hovered);

        // A tooltip dismissed by a click or key stays away until the pointer leaves its element.
        if (!ReferenceEquals(owner, _dismissedOwner))
            _dismissedOwner = null;

        if (ReferenceEquals(owner, _owner))
            return;

        Hide();
        if (owner == null || ReferenceEquals(owner, _dismissedOwner))
            return;

        _owner = owner;
        int delay = ToolTipService.GetInitialShowDelay(owner);
        if (delay <= 0)
            Show();
        else
            StartTimer(delay);
    }

    /// <summary>A click, wheel turn or key press hides the tooltip until the pointer moves to another element.</summary>
    internal void Dismiss()
    {
        if (_owner == null)
            return;

        _dismissedOwner = _owner;
        Hide();
    }

    /// <summary>Shows a tooltip whose delay has run out. Called by the window at the start of each layout pass.</summary>
    internal void OnLayout()
    {
        int due = Interlocked.Exchange(ref _dueGeneration, -1);
        if (due < 0)
            return;

        lock (_timerLock)
        {
            if (due != _timerGeneration)
                return;
        }

        if (_owner != null && Current == null)
            Show();
    }

    /// <summary>Shows the pending tooltip now, as if its delay had run out. For tests.</summary>
    internal bool ElapseInitialShowDelay()
    {
        if (_owner == null || Current != null)
            return false;

        StopTimer();
        Show();
        return Current != null;
    }

    private void Show()
    {
        var tip = ToolTipService.CreateToolTip(ToolTipService.GetToolTip(_owner!));
        if (tip == null)
            return;

        Current = tip;
        _window.PushOverlay(tip);
        Place(tip);
        _window.Invalidate();
    }

    private void Place(ToolTip tip)
    {
        int windowWidth = _window.RenderSize.Width;
        int windowHeight = _window.RenderSize.Height;
        tip.Measure(new Size(windowWidth, windowHeight));
        int width = Math.Min(tip.DesiredSize.Width, windowWidth);
        int height = Math.Min(tip.DesiredSize.Height, windowHeight);

        // One row below the pointer, so the cell under it stays visible; above the pointer
        // when the window ends first.
        int x = Math.Clamp(_pointerX, 0, Math.Max(0, windowWidth - width));
        int y = _pointerY + 1;
        if (y + height > windowHeight)
            y = _pointerY - height;
        y = Math.Clamp(y, 0, Math.Max(0, windowHeight - height));
        tip.Arrange(new Rect(x, y, width, height));
    }

    private void Hide()
    {
        StopTimer();
        _owner = null;
        if (Current is { } tip)
        {
            Current = null;
            _window.RemoveOverlay(tip);
            _window.Invalidate();
        }
    }

    private void StartTimer(int delay)
    {
        lock (_timerLock)
        {
            _timer?.Dispose();
            int generation = ++_timerGeneration;
            _timer = new Timer(_ => OnTimer(generation), null, delay, Timeout.Infinite);
        }
    }

    private void StopTimer()
    {
        lock (_timerLock)
        {
            _timer?.Dispose();
            _timer = null;
            _timerGeneration++;
        }
    }

    private void OnTimer(int generation)
    {
        lock (_timerLock)
        {
            if (generation != _timerGeneration)
                return;
        }

        Volatile.Write(ref _dueGeneration, generation);
        _window.Invalidate();
    }

    private static UIElement? FindOwner(UIElement? hovered)
    {
        for (var element = hovered; element != null; element = element.Parent)
        {
            if (ToolTipService.GetToolTip(element) != null)
                return ToolTipService.GetIsEnabled(element) ? element : null;
        }

        return null;
    }
}
