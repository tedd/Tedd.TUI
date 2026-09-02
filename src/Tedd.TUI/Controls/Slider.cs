using System;

namespace Tedd.TUI.Controls;

public class Slider : UIElement
{
    public Slider()
    {
        Focusable = true;
    }

    public static readonly DependencyProperty MinimumProperty =
        DependencyProperty.Register(nameof(Minimum), typeof(int), typeof(Slider), 0);

    public int Minimum
    {
        get => (int)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(int), typeof(Slider), 10);

    public int Maximum
    {
        get => (int)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(int), typeof(Slider), 0, bindsTwoWayByDefault: true);

    public static readonly RoutedEvent ValueChangedEvent =
        RoutedEvent.Register("ValueChanged", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(Slider));

    public event RoutedEventHandler ValueChanged
    {
        add => AddHandler(ValueChangedEvent, value);
        remove => RemoveHandler(ValueChangedEvent, value);
    }

    public int Value
    {
        get => (int)GetValue(ValueProperty);
        set
        {
            // Clamp value
            int min = Minimum;
            int max = Maximum;
            if (value < min) value = min;
            if (value > max) value = max;

            if (Value != value)
            {
                SetValue(ValueProperty, value);
            }
        }
    }

    protected override void OnPropertyChanged(DependencyProperty property)
    {
        base.OnPropertyChanged(property);

        if (property == ValueProperty)
        {
            RaiseEvent(new RoutedEventArgs(ValueChangedEvent, this));
        }
    }
    public static readonly DependencyProperty OrientationProperty =
        DependencyProperty.Register(nameof(Orientation), typeof(Orientation), typeof(Slider), Orientation.Horizontal);

    public Orientation Orientation
    {
        get => (Orientation)GetValue(OrientationProperty);
        set => SetValue(OrientationProperty, value);
    }

    public static readonly DependencyProperty SmallChangeProperty =
        DependencyProperty.Register(nameof(SmallChange), typeof(int), typeof(Slider), 1);

    public int SmallChange
    {
        get => (int)GetValue(SmallChangeProperty);
        set => SetValue(SmallChangeProperty, value);
    }

    public static readonly DependencyProperty LargeChangeProperty =
        DependencyProperty.Register(nameof(LargeChange), typeof(int), typeof(Slider), 5);

    public int LargeChange
    {
        get => (int)GetValue(LargeChangeProperty);
        set => SetValue(LargeChangeProperty, value);
    }

    public static readonly DependencyProperty TrackColorProperty =
        DependencyProperty.Register(nameof(TrackColor), typeof(TuiColor), typeof(Slider), TuiColor.DarkGray);

    public TuiColor TrackColor
    {
        get => (TuiColor)GetValue(TrackColorProperty);
        set => SetValue(TrackColorProperty, value);
    }

    public static readonly DependencyProperty ThumbColorProperty =
        DependencyProperty.Register(nameof(ThumbColor), typeof(TuiColor), typeof(Slider), TuiColor.White);

    public TuiColor ThumbColor
    {
        get => (TuiColor)GetValue(ThumbColorProperty);
        set => SetValue(ThumbColorProperty, value);
    }

    public static readonly DependencyProperty FocusedThumbColorProperty =
        DependencyProperty.Register(nameof(FocusedThumbColor), typeof(TuiColor), typeof(Slider), TuiColor.Yellow);

    public TuiColor FocusedThumbColor
    {
        get => (TuiColor)GetValue(FocusedThumbColorProperty);
        set => SetValue(FocusedThumbColorProperty, value);
    }

    public static readonly DependencyProperty HoverThumbColorProperty =
        DependencyProperty.Register(nameof(HoverThumbColor), typeof(TuiColor), typeof(Slider), TuiColor.Cyan);

    /// <summary>Thumb color used while the mouse hovers the slider and it is not focused.</summary>
    public TuiColor HoverThumbColor
    {
        get => (TuiColor)GetValue(HoverThumbColorProperty);
        set => SetValue(HoverThumbColorProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Orientation == Orientation.Horizontal)
        {
            return new Size(10, 1);
        }
        else
        {
            return new Size(1, 10);
        }
    }

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
        int x = RenderSize.X + offsetX;
        int y = RenderSize.Y + offsetY;
        int w = RenderSize.Width;
        int h = RenderSize.Height;

        int range = Maximum - Minimum;
        if (range <= 0) range = 1;
        int val = Value - Minimum;

        // Ensure clamped for rendering
        if (val < 0) val = 0;
        if (val > range) val = range;

        TuiColor thumbColor = IsFocused ? FocusedThumbColor : IsMouseOver ? HoverThumbColor : ThumbColor;
        TuiColor bg = Background ?? TuiColor.Black;

        if (Orientation == Orientation.Horizontal)
        {
            // Draw Track
            for (int i = 0; i < w; i++)
            {
                buffer.SetPixel(x + i, y, '-', TrackColor, bg);
            }
            // Draw Thumb
            int thumbPos = (val * (w - 1)) / range;
            buffer.SetPixel(x + thumbPos, y, 'O', thumbColor, bg);
        }
        else
        {
            // Draw Track
            for (int i = 0; i < h; i++)
            {
                buffer.SetPixel(x, y + i, '|', TrackColor, bg);
            }
            // Draw Thumb
            // Usually bottom is min, top is max? Or top is min?
            // Windows standard: Top is min, Bottom is max (y increases downwards).
            // Let's stick to standard Y axis increase.
            int thumbPos = (val * (h - 1)) / range;
            buffer.SetPixel(x, y + thumbPos, 'O', thumbColor, bg);
        }
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Orientation == Orientation.Horizontal)
        {
            if (e.Key == ConsoleKey.LeftArrow)
            {
                Value -= SmallChange;
                e.Handled = true;
            }
            else if (e.Key == ConsoleKey.RightArrow)
            {
                Value += SmallChange;
                e.Handled = true;
            }
        }
        else
        {
            if (e.Key == ConsoleKey.UpArrow)
            {
                Value -= SmallChange;
                e.Handled = true;
            }
            else if (e.Key == ConsoleKey.DownArrow)
            {
                Value += SmallChange;
                e.Handled = true;
            }
        }
    }

    // Intent: let the thumb be dragged, not only jumped to.
    // Why:
    // - A press set the value and nothing tracked the pointer afterwards, so the only way to
    //   sweep through a range was to click each position in turn -- and holding the button
    //   while moving, which is what a slider invites, did nothing at all.
    // Constraints/Invariants:
    // - The mouse is captured for the duration, so the drag keeps following the pointer once
    //   it leaves the one-cell-tall track (which it does almost immediately in practice).
    private bool _isDragging;

    /// <summary>
    /// Maps a position along the track, in this element's own coordinates, to a value.
    /// Returns the current value when the track is too short to have a position at all.
    /// </summary>
    private int ValueAt(int localX, int localY)
    {
        int range = Maximum - Minimum;
        if (range <= 0) range = 1;

        int length = (Orientation == Orientation.Horizontal) ? RenderSize.Width : RenderSize.Height;
        if (length <= 1) return Value;

        int position = (Orientation == Orientation.Horizontal) ? localX : localY;
        position = Math.Clamp(position, 0, length - 1);

        // Inverse of the thumb placement in Render: thumbPos = val * (length - 1) / range.
        return Minimum + (position * range) / (length - 1);
    }

    public override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();

        Value = ValueAt(e.X, e.Y);

        _isDragging = true;
        (GetRoot() as TuiWindow)?.CaptureMouse(this);

        e.Handled = true;
    }

    public override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isDragging) return;

        Value = ValueAt(e.X, e.Y);
        e.Handled = true;
    }

    public override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_isDragging) return;

        _isDragging = false;
        (GetRoot() as TuiWindow)?.ReleaseMouseCapture();
        e.Handled = true;
    }
}
