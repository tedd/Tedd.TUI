using System;

namespace Tedd.TUI.Controls;

/// <summary>Where a <see cref="Popup"/> opens relative to its <see cref="Popup.PlacementTarget"/>.</summary>
public enum PlacementMode
{
    /// <summary>Below the target with left edges aligned; above it when it does not fit below.</summary>
    Bottom,

    /// <summary>Above the target with left edges aligned; below it when it does not fit above.</summary>
    Top,

    /// <summary>Right of the target with top edges aligned; left of it when it does not fit on the right.</summary>
    Right,

    /// <summary>Left of the target with top edges aligned; right of it when it does not fit on the left.</summary>
    Left,

    /// <summary>Centred over the target.</summary>
    Center,

    /// <summary>Over the top-left corner of the target; the offsets move it from there.</summary>
    Relative,

    /// <summary>At the offsets from the top-left corner of the window; the target plays no part.</summary>
    Absolute,

    /// <summary>One row below where the mouse pointer was when the popup opened; above it when it does not fit below.</summary>
    Mouse,
}

/// <summary>
/// Shows its <see cref="Child"/> on top of everything else in the window, equivalent to the WPF
/// <c>Popup</c>. The popup takes no room where it is declared. While <see cref="IsOpen"/> is
/// true the child lives in the overlay layer of the window, placed next to
/// <see cref="PlacementTarget"/> according to <see cref="Placement"/> and kept inside the window.
/// </summary>
/// <remarks>
/// <para>The child inherits <c>DataContext</c> and <c>Foreground</c> from where the popup sits in
/// the tree, and its focusable elements join the Tab order right after the popup. The popup
/// follows its target on every layout pass, so it stays attached when the page scrolls.</para>
/// <para>With <see cref="StaysOpen"/> false the popup light-dismisses: a click outside it, focus
/// moving outside it, or an Escape no control handled closes it. Clicks on the
/// <see cref="PlacementTarget"/> are left to the target, so a toggle button bound to
/// <see cref="IsOpen"/> closes the popup itself instead of reopening it.</para>
/// <code>
/// &lt;ToggleButton x:Name="HelpToggle" Content="Help" /&gt;
/// &lt;Popup PlacementTarget="{Binding ElementName=HelpToggle}" StaysOpen="False"
///        IsOpen="{Binding IsChecked, ElementName=HelpToggle}"&gt;
///   &lt;Border Background="Gray"&gt;&lt;TextBlock Text="Press F1 for more." /&gt;&lt;/Border&gt;
/// &lt;/Popup&gt;
/// </code>
/// </remarks>
public class Popup : UIElement
{
    private UIElement? _child;
    private PopupRoot? _root;
    private TuiWindow? _window;

    public static readonly DependencyProperty ChildProperty =
        DependencyProperty.Register("Child", typeof(UIElement), typeof(Popup), null);

    /// <summary>The content shown while the popup is open.</summary>
    public UIElement? Child
    {
        get => (UIElement?)GetValue(ChildProperty);
        set => SetValue(ChildProperty, value);
    }

    public static readonly DependencyProperty IsOpenProperty =
        DependencyProperty.Register("IsOpen", typeof(bool), typeof(Popup), false, bindsTwoWayByDefault: true);

    /// <summary>Whether the popup is showing. Binds two-way by default, so a light dismiss flows back to the source.</summary>
    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public static readonly DependencyProperty PlacementTargetProperty =
        DependencyProperty.Register("PlacementTarget", typeof(UIElement), typeof(Popup), null);

    /// <summary>The element the popup opens next to. When null, the place of the popup itself in the layout is used.</summary>
    public UIElement? PlacementTarget
    {
        get => (UIElement?)GetValue(PlacementTargetProperty);
        set => SetValue(PlacementTargetProperty, value);
    }

    public static readonly DependencyProperty PlacementProperty =
        DependencyProperty.Register("Placement", typeof(PlacementMode), typeof(Popup), PlacementMode.Bottom);

    public PlacementMode Placement
    {
        get => (PlacementMode)GetValue(PlacementProperty);
        set => SetValue(PlacementProperty, value);
    }

    public static readonly DependencyProperty HorizontalOffsetProperty =
        DependencyProperty.Register("HorizontalOffset", typeof(int), typeof(Popup), 0);

    /// <summary>Columns to move the popup right from its placed position; negative moves it left.</summary>
    public int HorizontalOffset
    {
        get => (int)GetValue(HorizontalOffsetProperty);
        set => SetValue(HorizontalOffsetProperty, value);
    }

    public static readonly DependencyProperty VerticalOffsetProperty =
        DependencyProperty.Register("VerticalOffset", typeof(int), typeof(Popup), 0);

    /// <summary>Rows to move the popup down from its placed position; negative moves it up.</summary>
    public int VerticalOffset
    {
        get => (int)GetValue(VerticalOffsetProperty);
        set => SetValue(VerticalOffsetProperty, value);
    }

    public static readonly DependencyProperty StaysOpenProperty =
        DependencyProperty.Register("StaysOpen", typeof(bool), typeof(Popup), true);

    /// <summary>When false, a click or focus change outside the popup, or an unhandled Escape, closes it.</summary>
    public bool StaysOpen
    {
        get => (bool)GetValue(StaysOpenProperty);
        set => SetValue(StaysOpenProperty, value);
    }

    /// <summary>Raised when the popup appears in the window.</summary>
    public event EventHandler? Opened;

    /// <summary>Raised when the popup leaves the window.</summary>
    public event EventHandler? Closed;

    /// <summary>The overlay hosting <see cref="Child"/> while the popup is open; null while it is closed.</summary>
    internal PopupRoot? OpenRoot => _root;

    protected override void OnPropertyChanged(DependencyProperty dp)
    {
        base.OnPropertyChanged(dp);

        if (dp == IsOpenProperty)
        {
            if (IsOpen)
                TryOpen();
            else
                CloseRoot();
        }
        else if (dp == ChildProperty)
        {
            SetChild(Child);
        }
        else if (dp.IsInherited && _child != null && !_child.HasLocalValue(dp))
        {
            // The child is not a visual child of the popup, so the base class never tells it
            // that a value it inherits, such as DataContext, changed.
            _child.NotifyInheritedPropertyChanged(dp);
        }
    }

    protected override void OnParentChanged()
    {
        base.OnParentChanged();

        // A popup taken out of the tree takes its content with it. It reopens on the first
        // layout pass after it is placed in a window again, as long as IsOpen is still true.
        if (Parent == null)
            CloseRoot();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // The popup takes no room in the layout. IsOpen set before the page reached a window
        // (in XAML, say) takes effect on the first layout pass inside one.
        if (IsOpen && _root == null)
            TryOpen();

        return new Size(0, 0);
    }

    public override UIElement FindName(string name) => base.FindName(name) ?? _child?.FindName(name)!;

    internal override void RefreshBindingsRecursive()
    {
        base.RefreshBindingsRecursive();
        _child?.RefreshBindingsRecursive();
    }

    private void SetChild(UIElement? child)
    {
        var old = _child;
        _child = child;

        if (old != null && (ReferenceEquals(old.Parent, this) || (_root != null && ReferenceEquals(old.Parent, _root))))
            old.Parent = null!;

        if (_root != null)
            _root.SetChild(child);
        else if (child != null)
            child.Parent = this;
    }

    private void TryOpen()
    {
        if (_root != null || GetRoot() is not TuiWindow window)
            return;

        _window = window;
        _root = new PopupRoot(this, window.LastPointerPosition);
        _root.SetChild(_child);
        window.PushOverlay(_root);

        // Place it now, so input that arrives before the next layout pass already finds it.
        _root.ArrangeInWindow(window.RenderSize.Width, window.RenderSize.Height);
        window.Invalidate();
        Opened?.Invoke(this, EventArgs.Empty);
    }

    private void CloseRoot()
    {
        var root = _root;
        var window = _window;
        if (root == null || window == null)
            return;

        _root = null;
        _window = null;

        // Focus inside the popup goes back to the target (a toggle button, say) before the
        // content leaves the window.
        window.MoveFocusOutOf(root, PlacementTarget);
        window.RemoveOverlay(root);
        root.SetChild(null);
        if (_child != null)
            _child.Parent = this;

        window.Invalidate();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Where a popup of <paramref name="width"/> by <paramref name="height"/> cells goes in a
    /// window of the given size, after placement, offsets and clamping into the window.
    /// </summary>
    internal (int X, int Y) Place(int width, int height, int windowWidth, int windowHeight, Point pointerAtOpen)
    {
        var target = PlacementTarget ?? this;
        var origin = target.PointToScreen(new Point(0, 0));
        int targetWidth = target.RenderSize.Width;
        int targetHeight = target.RenderSize.Height;

        int x;
        int y;
        switch (Placement)
        {
            case PlacementMode.Top:
                x = origin.X;
                y = origin.Y - height;
                if (y < 0 && origin.Y + targetHeight + height <= windowHeight)
                    y = origin.Y + targetHeight;
                break;

            case PlacementMode.Right:
                x = origin.X + targetWidth;
                y = origin.Y;
                if (x + width > windowWidth && origin.X - width >= 0)
                    x = origin.X - width;
                break;

            case PlacementMode.Left:
                x = origin.X - width;
                y = origin.Y;
                if (x < 0 && origin.X + targetWidth + width <= windowWidth)
                    x = origin.X + targetWidth;
                break;

            case PlacementMode.Center:
                x = origin.X + (targetWidth - width) / 2;
                y = origin.Y + (targetHeight - height) / 2;
                break;

            case PlacementMode.Relative:
                x = origin.X;
                y = origin.Y;
                break;

            case PlacementMode.Absolute:
                x = 0;
                y = 0;
                break;

            case PlacementMode.Mouse:
                x = pointerAtOpen.X;
                y = pointerAtOpen.Y + 1;
                if (y + height > windowHeight && pointerAtOpen.Y - height >= 0)
                    y = pointerAtOpen.Y - height;
                break;

            default:
                x = origin.X;
                y = origin.Y + targetHeight;
                if (y + height > windowHeight && origin.Y - height >= 0)
                    y = origin.Y - height;
                break;
        }

        x += HorizontalOffset;
        y += VerticalOffset;
        x = Math.Clamp(x, 0, Math.Max(0, windowWidth - width));
        y = Math.Clamp(y, 0, Math.Max(0, windowHeight - height));
        return (x, y);
    }
}

/// <summary>
/// The overlay element that hosts the child of a <see cref="Popup"/> in the window. Values the
/// child inherits come from where the popup sits in the tree, not from the window.
/// </summary>
internal sealed class PopupRoot : UIElement
{
    private readonly Point _pointerAtOpen;
    private UIElement? _child;

    internal PopupRoot(Popup owner, Point pointerAtOpen)
    {
        Owner = owner;
        _pointerAtOpen = pointerAtOpen;
    }

    /// <summary>The popup whose child this overlay hosts.</summary>
    internal Popup Owner { get; }

    protected override DependencyObject InheritanceParent => Owner;

    internal void SetChild(UIElement? child)
    {
        _child = child;
        if (child != null)
            child.Parent = this;
        Invalidate();
    }

    public override int VisualChildrenCount => _child != null ? 1 : 0;

    public override UIElement GetVisualChild(int index) =>
        index == 0 && _child != null ? _child : throw new ArgumentOutOfRangeException(nameof(index));

    protected override Size MeasureOverride(Size availableSize)
    {
        if (_child == null)
            return new Size(0, 0);

        _child.Measure(availableSize);
        return _child.DesiredSize;
    }

    protected override void ArrangeOverride(Size finalSize) =>
        _child?.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY) =>
        _child?.Render(buffer, RenderSize.X + offsetX, RenderSize.Y + offsetY);

    /// <summary>Measures the child against the window and places it where the placement of the popup puts it.</summary>
    internal void ArrangeInWindow(int windowWidth, int windowHeight)
    {
        Measure(new Size(windowWidth, windowHeight));
        int width = Math.Min(DesiredSize.Width, windowWidth);
        int height = Math.Min(DesiredSize.Height, windowHeight);
        var (x, y) = Owner.Place(width, height, windowWidth, windowHeight, _pointerAtOpen);
        Arrange(new Rect(x, y, width, height));
    }
}
