using System;
using System.Threading;

namespace Tedd.TUI.Controls;

/// <summary>
/// A spinner showing that work is in progress, equivalent to the MAUI
/// <c>ActivityIndicator</c> (and a one-cell WinUI <c>ProgressRing</c>). While
/// <see cref="IsRunning"/> it steps through <see cref="Frames"/> every <see cref="Interval"/>
/// milliseconds; stopped, the spinner cell is blank. An optional <see cref="Text"/> follows the
/// spinner. The control keeps its size whether running or not, so starting it never moves the
/// layout around it.
/// </summary>
/// <remarks>
/// A timer thread advances the frame and asks the window to repaint, the way
/// <see cref="Primitives.RepeatButton"/> repeats. A spinner nobody draws (detached, hidden or
/// scrolled away) parks its timer at the next tick and restarts it the next time it is drawn,
/// so an idle page costs no repaints.
/// </remarks>
public class ActivityIndicator : UIElement
{
    private readonly Lock _timerLock = new();
    private Timer? _timer;
    private int _timerGeneration;
    private bool _running;
    private bool _drawnSinceTick;
    private bool _parked;
    private int _frame;

    public static readonly DependencyProperty IsRunningProperty =
        DependencyProperty.Register("IsRunning", typeof(bool), typeof(ActivityIndicator), false);

    public bool IsRunning
    {
        get => (bool)GetValue(IsRunningProperty);
        set => SetValue(IsRunningProperty, value);
    }

    public static readonly DependencyProperty FramesProperty =
        DependencyProperty.Register("Frames", typeof(string), typeof(ActivityIndicator),
            "⠋⠙⠹⠸⠼⠴⠦⠧⠇⠏");

    /// <summary>The characters the spinner cycles through, one per frame. Defaults to a braille dots spinner.</summary>
    public string Frames
    {
        get => (string)GetValue(FramesProperty);
        set => SetValue(FramesProperty, value);
    }

    public static readonly DependencyProperty IntervalProperty =
        DependencyProperty.Register("Interval", typeof(int), typeof(ActivityIndicator), 80);

    /// <summary>Milliseconds between frames.</summary>
    public int Interval
    {
        get => (int)GetValue(IntervalProperty);
        set => SetValue(IntervalProperty, value);
    }

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register("Text", typeof(string), typeof(ActivityIndicator), string.Empty);

    /// <summary>Optional caption drawn one cell after the spinner.</summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>The frame currently shown, counted from when the control was created.</summary>
    public int Frame => Volatile.Read(ref _frame);

    /// <summary>True while the timer is parked because nothing drew the spinner since the last tick.</summary>
    internal bool IsTimerParked
    {
        get
        {
            lock (_timerLock)
                return _parked;
        }
    }

    protected override void OnPropertyChanged(DependencyProperty dp)
    {
        base.OnPropertyChanged(dp);

        if (dp == IsRunningProperty || (dp == IntervalProperty && IsRunning))
        {
            bool running = IsRunning;
            lock (_timerLock)
            {
                _running = running;
                if (running)
                    StartTimerLocked();
                else
                    StopTimerLocked();
            }
        }
    }

    private void StartTimerLocked()
    {
        _timer?.Dispose();
        _parked = false;
        int generation = ++_timerGeneration;
        int interval = Math.Max(1, Interval);
        _timer = new Timer(_ => OnTimer(generation), null, interval, interval);
    }

    private void StopTimerLocked()
    {
        _timer?.Dispose();
        _timer = null;
        _parked = false;
        _timerGeneration++;
    }

    private void OnTimer(int generation)
    {
        lock (_timerLock)
        {
            if (generation != _timerGeneration)
                return;
        }

        Tick();
    }

    /// <summary>
    /// One timer beat: advances the spinner a frame and requests a repaint, or parks the timer
    /// when nothing drew the spinner since the last beat. Internal so tests can step the
    /// animation without real time passing.
    /// </summary>
    internal void Tick()
    {
        lock (_timerLock)
        {
            if (!_drawnSinceTick)
            {
                _timer?.Dispose();
                _timer = null;
                _timerGeneration++;
                _parked = _running;
                return;
            }

            _drawnSinceTick = false;
        }

        Interlocked.Increment(ref _frame);
        Invalidate();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        string text = Text ?? string.Empty;
        return new Size(text.Length > 0 ? 2 + text.Length : 1, 1);
    }

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
        lock (_timerLock)
        {
            _drawnSinceTick = true;
            if (_parked && _running)
                StartTimerLocked();
        }

        if (RenderSize.Width <= 0 || RenderSize.Height <= 0)
            return;

        int x = RenderSize.X + offsetX;
        int y = RenderSize.Y + offsetY;

        string frames = Frames ?? string.Empty;
        char spinner = IsRunning && frames.Length > 0
            ? frames[(int)((uint)Frame % (uint)frames.Length)]
            : ' ';
        buffer.SetPixel(x, y, spinner, Foreground, Background ?? buffer.GetPixel(x, y).Background);

        string text = Text ?? string.Empty;
        for (int i = 0; i < text.Length && 2 + i < RenderSize.Width; i++)
            buffer.SetPixel(x + 2 + i, y, text[i], Foreground, Background ?? buffer.GetPixel(x + 2 + i, y).Background);
    }
}
