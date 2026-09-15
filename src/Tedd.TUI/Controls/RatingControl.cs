using System;

namespace Tedd.TUI.Controls;

/// <summary>
/// A row of stars for picking a rating, equivalent to the WinUI <c>RatingControl</c>.
/// <see cref="Value"/> runs from 0 (unrated) to <see cref="MaxRating"/> and binds two-way by
/// default. Clicking a star sets the rating to it; clicking the current rating again clears it
/// while <see cref="IsClearEnabled"/>. Hovering previews the rating under the pointer.
/// </summary>
/// <remarks>
/// Keyboard: Right/Up raise the rating, Left/Down lower it, Home clears it, End sets the
/// maximum and a digit sets it directly. A <see cref="IsReadOnly"/> control shows its value
/// and ignores input.
/// </remarks>
public class RatingControl : UIElement
{
    private int _hoverIndex = -1;
    private bool _coercing;
    private int _requestedValue;
    private int _reportedValue;

    public RatingControl()
    {
        Focusable = true;
    }

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register("Value", typeof(int), typeof(RatingControl), 0, bindsTwoWayByDefault: true);

    /// <summary>The rating, from 0 (unrated) to <see cref="MaxRating"/>; values outside that range are clamped.</summary>
    public int Value
    {
        get => (int)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public static readonly DependencyProperty MaxRatingProperty =
        DependencyProperty.Register("MaxRating", typeof(int), typeof(RatingControl), 5);

    public int MaxRating
    {
        get => (int)GetValue(MaxRatingProperty);
        set => SetValue(MaxRatingProperty, value);
    }

    public static readonly DependencyProperty IsReadOnlyProperty =
        DependencyProperty.Register("IsReadOnly", typeof(bool), typeof(RatingControl), false);

    public bool IsReadOnly
    {
        get => (bool)GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    public static readonly DependencyProperty IsClearEnabledProperty =
        DependencyProperty.Register("IsClearEnabled", typeof(bool), typeof(RatingControl), true);

    /// <summary>When true (the default), clicking the current rating clears it to 0.</summary>
    public bool IsClearEnabled
    {
        get => (bool)GetValue(IsClearEnabledProperty);
        set => SetValue(IsClearEnabledProperty, value);
    }

    public static readonly DependencyProperty StarColorProperty =
        DependencyProperty.Register("StarColor", typeof(TuiColor), typeof(RatingControl), TuiColor.Yellow);

    public TuiColor StarColor
    {
        get => (TuiColor)GetValue(StarColorProperty);
        set => SetValue(StarColorProperty, value);
    }

    public static readonly DependencyProperty EmptyStarColorProperty =
        DependencyProperty.Register("EmptyStarColor", typeof(TuiColor), typeof(RatingControl), TuiColor.DarkGray);

    public TuiColor EmptyStarColor
    {
        get => (TuiColor)GetValue(EmptyStarColorProperty);
        set => SetValue(EmptyStarColorProperty, value);
    }

    public static readonly DependencyProperty HoverStarColorProperty =
        DependencyProperty.Register("HoverStarColor", typeof(TuiColor), typeof(RatingControl), TuiColor.Cyan);

    /// <summary>Colour of the stars a hover preview would fill.</summary>
    public TuiColor HoverStarColor
    {
        get => (TuiColor)GetValue(HoverStarColorProperty);
        set => SetValue(HoverStarColorProperty, value);
    }

    public static readonly DependencyProperty FocusedBackgroundProperty =
        DependencyProperty.Register("FocusedBackground", typeof(TuiColor?), typeof(RatingControl), TuiColor.DarkBlue);

    /// <summary>Background behind the stars while the control has focus; null keeps the normal background.</summary>
    public TuiColor? FocusedBackground
    {
        get => (TuiColor?)GetValue(FocusedBackgroundProperty);
        set => SetValue(FocusedBackgroundProperty, value);
    }

    public static readonly DependencyProperty FilledCharProperty =
        DependencyProperty.Register("FilledChar", typeof(char), typeof(RatingControl), '★');

    public char FilledChar
    {
        get => (char)GetValue(FilledCharProperty);
        set => SetValue(FilledCharProperty, value);
    }

    public static readonly DependencyProperty EmptyCharProperty =
        DependencyProperty.Register("EmptyChar", typeof(char), typeof(RatingControl), '☆');

    public char EmptyChar
    {
        get => (char)GetValue(EmptyCharProperty);
        set => SetValue(EmptyCharProperty, value);
    }

    /// <summary>Raised after <see cref="Value"/> changed, including by clamping.</summary>
    public event EventHandler? ValueChanged;

    private int Stars => Math.Max(0, MaxRating);

    protected override void OnPropertyChanged(DependencyProperty dp)
    {
        base.OnPropertyChanged(dp);
        if (_coercing)
            return;

        if (dp == ValueProperty)
            _requestedValue = Value;
        else if (dp != MaxRatingProperty)
            return;

        // Clamp what was asked for, not what is shown: Value="7" MaxRating="10" in XAML shows 7
        // even though the default maximum of 5 applied while Value was being set.
        int clamped = Math.Clamp(_requestedValue, 0, Stars);
        if (clamped != Value)
        {
            _coercing = true;
            try
            {
                SetValue(ValueProperty, clamped);
            }
            finally
            {
                _coercing = false;
            }
        }

        if (Value != _reportedValue)
        {
            _reportedValue = Value;
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(Stars, 1);

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
        int x = RenderSize.X + offsetX;
        int y = RenderSize.Y + offsetY;
        if (RenderSize.Height <= 0)
            return;

        bool previewing = _hoverIndex >= 0 && !IsReadOnly;
        int filledCount = previewing ? _hoverIndex + 1 : Value;
        var focusBackground = IsFocused ? FocusedBackground : null;

        int count = Math.Min(Stars, RenderSize.Width);
        for (int i = 0; i < count; i++)
        {
            bool filled = i < filledCount;
            var foreground = filled ? (previewing ? HoverStarColor : StarColor) : EmptyStarColor;
            var background = focusBackground ?? Background ?? buffer.GetPixel(x + i, y).Background;
            buffer.SetPixel(x + i, y, filled ? FilledChar : EmptyChar, foreground, background);
        }
    }

    public override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int index = !IsReadOnly && e.Y == 0 && e.X >= 0 && e.X < Stars ? e.X : -1;
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            Invalidate();
        }
    }

    public override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverIndex = -1;
    }

    public override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Handled || IsReadOnly || e.X < 0 || e.X >= Stars)
            return;

        int rating = e.X + 1;
        Value = IsClearEnabled && rating == Value ? 0 : rating;
        e.Handled = true;
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || IsReadOnly)
            return;

        switch (e.Key)
        {
            case ConsoleKey.RightArrow:
            case ConsoleKey.UpArrow:
                Value = Math.Min(Stars, Value + 1);
                break;
            case ConsoleKey.LeftArrow:
            case ConsoleKey.DownArrow:
                Value = Math.Max(0, Value - 1);
                break;
            case ConsoleKey.Home:
                Value = 0;
                break;
            case ConsoleKey.End:
                Value = Stars;
                break;
            case >= ConsoleKey.D0 and <= ConsoleKey.D9:
                Value = Math.Min(Stars, e.Key - ConsoleKey.D0);
                break;
            default:
                return;
        }

        e.Handled = true;
    }
}
