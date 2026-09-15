using System.Collections.Generic;
using System.Collections;
using System;
using ToolTipControl = Tedd.TUI.Controls.ToolTip;

namespace Tedd.TUI;

public class TuiWindow : UIElement
{
    public TuiWindow()
    {
        // Weakly tracked so a global theme swap can refresh this window's tree.
        ThemeManager.RegisterWindow(this);
    }

    /// <summary>
    /// Called by <see cref="ThemeManager"/> when the global theme is replaced:
    /// refreshes cached themed state throughout the tree and schedules a re-render.
    /// </summary>
    internal void OnGlobalThemeChanged()
    {
        NotifyThemeChanged();
        Invalidate();
    }

    /// <summary>
    /// Capabilities of the surface this window is rendered on. Controls call
    /// <see cref="UIElement.GetCapabilities"/> to read this. Defaults to
    /// <see cref="SurfaceCapabilities.TextOnly"/>; renderers should set their own profile
    /// (e.g. <see cref="SurfaceCapabilities.SupportsGraphics"/> = true for HTML surfaces).
    /// </summary>
    public SurfaceCapabilities Capabilities { get; set; } = SurfaceCapabilities.TextOnly;

    public UIElement Content
    {
        get => field;
        set
        {
            field = value;
            if (field != null) field.Parent = this;
        }
    }

    public override int VisualChildrenCount => (Content != null ? 1 : 0) + _overlays.Count;

    public override UIElement GetVisualChild(int index)
    {
        int contentCount = Content != null ? 1 : 0;
        if (index < contentCount)
            return Content!;

        index -= contentCount;
        if (index < _overlays.Count)
            return _overlays[index];

        throw new ArgumentOutOfRangeException(nameof(index));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        // A tooltip whose delay ran out on the timer thread is shown here, on the thread that
        // lays the window out, so only that thread ever touches the overlay list.
        _toolTips?.OnLayout();

        if (Content != null)
        {
            Content.Measure(availableSize);
            return Content.DesiredSize;
        }
        return new Size(0, 0);
    }

    protected override void ArrangeOverride(Size finalSize)
    {
        Content?.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));

        // Overlays are absolutely positioned by their creators (DialogBox.Show, menu /
        // combobox popups). The window re-fits them on every layout pass so a terminal
        // resize can't strand them: dialogs re-center (mirroring DialogBox.Show),
        // everything else keeps its position but is clamped into the new bounds.
        for (int i = 0; i < _overlays.Count; i++)
        {
            var overlay = _overlays[i];

            if (overlay is DialogBox)
            {
                overlay.Measure(new Size(finalSize.Width, finalSize.Height));
                int w = Math.Min(overlay.DesiredSize.Width, finalSize.Width);
                int h = Math.Min(overlay.DesiredSize.Height, finalSize.Height);
                int x = Math.Max(0, (finalSize.Width - w) / 2);
                int y = Math.Max(0, (finalSize.Height - h) / 2);
                overlay.Arrange(new Rect(x, y, w, h));
            }
            else if (overlay is PopupRoot popupRoot)
            {
                // A popup follows its placement target, which may have moved or scrolled.
                popupRoot.ArrangeInWindow(finalSize.Width, finalSize.Height);
            }
            else if (overlay is Window win)
            {
                // Windows keep their user-set position (clamped) or re-center when
                // no explicit Left/Top has been set; the Window itself knows which.
                win.ArrangeInHost(finalSize);
            }
            else
            {
                var r = overlay.RenderSize;
                if (r.Width <= 0 || r.Height <= 0) continue; // not arranged by its creator yet

                int w = Math.Min(r.Width, finalSize.Width);
                int h = Math.Min(r.Height, finalSize.Height);
                int x = Math.Clamp(r.X, 0, Math.Max(0, finalSize.Width - w));
                int y = Math.Clamp(r.Y, 0, Math.Max(0, finalSize.Height - h));

                if (x != r.X || y != r.Y || w != r.Width || h != r.Height)
                {
                    overlay.Arrange(new Rect(x, y, w, h));
                }
            }
        }
    }

    /// <summary>
    /// Composites the window content and any pushed overlays into <paramref name="buffer"/>.
    /// Each overlay is rendered through the layered pipeline so transparent shadows or
    /// translucent dialogs blend correctly against whatever lies below them.
    /// </summary>
    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
        // Themed desktops (Turbo Pascal / QuickBasic blue, Light gray, ...) set the
        // window Background; fill the surface first so content and empty areas sit on
        // it. Unthemed windows keep the historical behavior of not painting anything.
        var windowBackground = Background;
        if (windowBackground.HasValue)
        {
            int w = RenderSize.Width > 0 ? RenderSize.Width : buffer.Width;
            int h = RenderSize.Height > 0 ? RenderSize.Height : buffer.Height;
            buffer.FillRect(RenderSize.X + offsetX, RenderSize.Y + offsetY, w, h, ' ', Foreground, windowBackground.Value);
        }

        // Base content lives directly on the destination buffer to avoid an extra allocation.
        Content?.Render(buffer, offsetX, offsetY);

        if (_overlays.Count == 0) return;

        // Each overlay gets its own transparent layer buffer; the compositor blends them
        // back onto the destination so per-cell alpha (button shadows, semi-opaque dialog
        // backgrounds, …) survives.
        var layers = AcquireOverlayLayers(buffer.Width, buffer.Height);
        try
        {
            for (int i = 0; i < _overlays.Count; i++)
            {
                var overlay = _overlays[i];
                if (overlay == null || !overlay.Visibility) continue;

                var layer = layers[i];
                layer.Buffer.Clear(TuiColor.Transparent);
                overlay.Render(layer.Buffer, offsetX, offsetY);
            }

            LayerCompositor.Flatten(layers, buffer);
        }
        finally
        {
            ReleaseOverlayLayers(layers);
        }
    }

    private RenderLayer[] _overlayLayerPool = Array.Empty<RenderLayer>();
    private int _overlayLayerPoolWidth;
    private int _overlayLayerPoolHeight;

    private RenderLayer[] AcquireOverlayLayers(int width, int height)
    {
        int count = _overlays.Count;

        // Re-allocate when the surface size changes; the pool is per-window so this is rare.
        if (_overlayLayerPoolWidth != width || _overlayLayerPoolHeight != height)
        {
            _overlayLayerPool = Array.Empty<RenderLayer>();
            _overlayLayerPoolWidth = width;
            _overlayLayerPoolHeight = height;
        }

        if (_overlayLayerPool.Length < count)
        {
            var grown = new RenderLayer[count];
            Array.Copy(_overlayLayerPool, grown, _overlayLayerPool.Length);
            for (int i = _overlayLayerPool.Length; i < count; i++)
            {
                grown[i] = new RenderLayer(width, height, 1000 + i);
            }
            _overlayLayerPool = grown;
        }

        // Build a fresh array sized to the current overlay count so the compositor only
        // touches active layers (and so the array we hand it matches IReadOnlyList semantics).
        var slice = new RenderLayer[count];
        for (int i = 0; i < count; i++)
        {
            slice[i] = _overlayLayerPool[i];
            slice[i].OffsetX = 0;
            slice[i].OffsetY = 0;
            slice[i].Opacity = 1f;
            slice[i].IsVisible = true;
        }
        return slice;
    }

    private static void ReleaseOverlayLayers(RenderLayer[] _) { /* layers stay pooled */ }

    private readonly List<UIElement> _overlays = new();

    // Returns the top-most overlay if any
    public UIElement? Overlay => _overlays.Count > 0 ? _overlays[_overlays.Count - 1] : null;

    [Obsolete("Use PushOverlay instead. This method clears all existing overlays.")]
    public void SetOverlay(UIElement overlay)
    {
        ClearOverlay();
        PushOverlay(overlay);
    }

    public void PushOverlay(UIElement overlay)
    {
        if (overlay == null) return;

        // Avoid duplicates by removing if existing, moving to top
        if (_overlays.Contains(overlay))
            _overlays.Remove(overlay);

        _overlays.Add(overlay);
        overlay.Parent = this;
    }

    public void RemoveOverlay(UIElement overlay)
    {
        if (overlay == null) return;

        if (_overlays.Contains(overlay))
        {
            CheckFocusInOverlay(overlay);
            _overlays.Remove(overlay);
        }
    }

    public void ClearOverlay()
    {
        // Clear all overlays
        // Iterate backwards to clean up focus cleanly
        for (int i = _overlays.Count - 1; i >= 0; i--)
        {
            var overlay = _overlays[i];
            CheckFocusInOverlay(overlay);
        }
        _overlays.Clear();
    }

    private void CheckFocusInOverlay(UIElement overlay)
    {
        // If focus is currently within the overlay, we should clear it
        if (_focusedElement != null)
        {
            // Check if _focusedElement is child of overlay
            var current = _focusedElement;
            bool isInsideOverlay = false;
            while (current != null)
            {
                if (current == overlay)
                {
                    isInsideOverlay = true;
                    break;
                }
                current = current.Parent;
            }

            if (isInsideOverlay)
            {
                _focusedElement = null; // Clear focus
                // Attempt to restore focus?
                // Attempt to restore focus to something valid
                EnsureInitialFocus();
            }
        }
    }

    private UIElement _focusedElement;

    /// <summary>The element that has keyboard focus, or null.</summary>
    internal UIElement? FocusedElement => _focusedElement;

    private Point _lastPointer;

    /// <summary>Where the last mouse event happened, in window cells.</summary>
    internal Point LastPointerPosition => _lastPointer;

    // The key whose press an access key consumed; its release is swallowed as well.
    private ConsoleKey? _accessKeyUpPending;

    private ToolTipController? _toolTips;

    /// <summary>Shows and hides the tooltips of this window.</summary>
    internal ToolTipController ToolTips => _toolTips ??= new ToolTipController(this);

    public override void OnPreviewMouseDown(MouseEventArgs e)
    {
        base.OnPreviewMouseDown(e);

        var hit = InputHitTest(e.GlobalX, e.GlobalY);
        if (hit != null)
        {
            // Bug: Menus and ComboBox dropdowns do not close when clicking outside them.
            // Root cause: No automatic click-outside detection exists for active overlays.
            // Fix: Detect clicks outside active menu/combobox popups and close them.
            // Regression: Verified by checking if hit element is within the active popup hierarchies.
            CloseMenusIfClickOutside(hit.Element);
            CloseComboBoxesIfClickOutside(hit.Element);
            CloseDatePickersIfClickOutside(hit.Element);
            ClosePopupsIfOutside(hit.Element);
        }
    }

    private void CloseMenusIfClickOutside(UIElement? clickedElement)
    {
        bool hasMenuOverlay = false;
        for (int i = 0; i < _overlays.Count; i++)
        {
            if (_overlays[i] is MenuItem.MenuPopupBorder)
            {
                hasMenuOverlay = true;
                break;
            }
        }

        if (hasMenuOverlay)
        {
            bool insideMenu = false;
            var current = clickedElement;
            while (current != null)
            {
                if (current is MenuItem.MenuPopupBorder || current is MenuItem || current is MenuBar)
                {
                    insideMenu = true;
                    break;
                }
                current = current.Parent;
            }

            if (!insideMenu)
            {
                var popupBorders = new List<MenuItem.MenuPopupBorder>();
                for (int i = 0; i < _overlays.Count; i++)
                {
                    if (_overlays[i] is MenuItem.MenuPopupBorder mpb)
                    {
                        popupBorders.Add(mpb);
                    }
                }

                foreach (var mpb in popupBorders)
                {
                    mpb.Owner.CloseSubMenu();
                }
            }
        }
    }

    private void CloseComboBoxesIfClickOutside(UIElement? clickedElement)
    {
        var cbPopups = new List<ComboBox.ComboBoxPopupBorder>();
        for (int i = 0; i < _overlays.Count; i++)
        {
            if (_overlays[i] is ComboBox.ComboBoxPopupBorder cbp)
            {
                cbPopups.Add(cbp);
            }
        }

        foreach (var cbp in cbPopups)
        {
            bool insideComboBox = false;
            var current = clickedElement;
            while (current != null)
            {
                if (current == cbp || current == cbp.Owner)
                {
                    insideComboBox = true;
                    break;
                }
                current = current.Parent;
            }

            if (!insideComboBox)
            {
                cbp.Owner.CloseDropdown(restoreFocus: false);
            }
        }
    }

    private void CloseDatePickersIfClickOutside(UIElement? clickedElement)
    {
        var dpPopups = new List<DatePicker.DatePickerPopupBorder>();
        for (int i = 0; i < _overlays.Count; i++)
        {
            if (_overlays[i] is DatePicker.DatePickerPopupBorder dpb)
            {
                dpPopups.Add(dpb);
            }
        }

        foreach (var dpb in dpPopups)
        {
            bool insideDatePicker = false;
            var current = clickedElement;
            while (current != null)
            {
                if (current == dpb || current == dpb.Owner)
                {
                    insideDatePicker = true;
                    break;
                }
                current = current.Parent;
            }

            if (!insideDatePicker)
            {
                dpb.Owner.CloseDropdown(restoreFocus: false);
            }
        }
    }

    private void CloseMenusIfFocusLost(UIElement? newFocus)
    {
        CloseMenusIfClickOutside(newFocus);
    }

    private void CloseComboBoxesIfFocusLost(UIElement? newFocus)
    {
        CloseComboBoxesIfClickOutside(newFocus);
    }

    public bool SetFocus(UIElement element)
    {
        if (element == _focusedElement) return true;

        // Bug: Menus and ComboBox dropdowns do not close when focus changes (e.g. via Tab).
        // Root cause: No focus-lost detection exists to close the active overlays.
        // Fix: Check if focus is moving outside the menu or combobox dropdown bounds, and auto-close them.
        CloseMenusIfFocusLost(element);
        CloseComboBoxesIfFocusLost(element);
        CloseDatePickersIfClickOutside(element);
        ClosePopupsIfOutside(element);

        _focusedElement?.OnLostFocus();
        _focusedElement = element;
        _focusedElement?.OnGotFocus();
        return true;
    }

    /// <summary>
    /// The subtree keyboard focus stays in: the top-most visible overlay that claims the attention
    /// of the user (a dialog, a window, a dropdown list), else the page. A popup belongs to the
    /// page that declares it and a tooltip never takes focus, so neither is a scope of its own.
    /// </summary>
    private UIElement? GetFocusScopeRoot()
    {
        for (int i = _overlays.Count - 1; i >= 0; i--)
        {
            var overlay = _overlays[i];
            if (overlay.Visibility && overlay is not PopupRoot && overlay is not ToolTipControl)
                return overlay;
        }

        return Content;
    }

    /// <summary>
    /// Handles Alt plus a letter or digit: focuses the target of the <see cref="Label"/> whose
    /// access key it is. Labels that share a key take turns, one press each. False when no
    /// visible, enabled label in the focus scope claims the key.
    /// </summary>
    private bool TryProcessAccessKey(KeyEventArgs e)
    {
        if ((e.Modifiers & ConsoleModifiers.Alt) == 0 || (e.Modifiers & ConsoleModifiers.Control) != 0)
            return false;

        char key = AccessKeyOf(e);
        var scope = GetFocusScopeRoot();
        if (key == '\0' || scope == null)
            return false;

        List<Label>? labels = null;
        foreach (var element in GetVisualTree(scope))
        {
            if (element is Label { Target: { } target } label && label.AccessKey == key
                && IsInteractive(label) && FindFocusableIn(target) != null)
            {
                (labels ??= new List<Label>()).Add(label);
            }
        }

        if (labels == null)
            return false;

        int next = 0;
        for (int i = 0; i < labels.Count; i++)
        {
            if (_focusedElement != null && IsLogicallyInside(_focusedElement, labels[i].Target!))
            {
                next = (i + 1) % labels.Count;
                break;
            }
        }

        return FocusAccessKeyTarget(labels[next].Target!);
    }

    private static char AccessKeyOf(KeyEventArgs e)
    {
        if (e.Key >= ConsoleKey.A && e.Key <= ConsoleKey.Z)
            return (char)('A' + (e.Key - ConsoleKey.A));
        if (e.Key >= ConsoleKey.D0 && e.Key <= ConsoleKey.D9)
            return (char)('0' + (e.Key - ConsoleKey.D0));
        if (e.Key >= ConsoleKey.NumPad0 && e.Key <= ConsoleKey.NumPad9)
            return (char)('0' + (e.Key - ConsoleKey.NumPad0));
        return char.IsLetterOrDigit(e.KeyChar) ? char.ToUpperInvariant(e.KeyChar) : '\0';
    }

    /// <summary>
    /// Focuses <paramref name="target"/>, or the first focusable element inside it when the
    /// target cannot take focus itself (a panel holding a text box, say). True when an element
    /// took focus.
    /// </summary>
    internal bool FocusAccessKeyTarget(UIElement target)
    {
        var focusable = FindFocusableIn(target);
        if (focusable == null)
            return false;

        SetFocus(focusable);
        return true;
    }

    private UIElement? FindFocusableIn(UIElement container)
    {
        foreach (var element in GetVisualTree(container))
        {
            if (CanFocus(element))
                return element;
        }

        return null;
    }

    /// <summary>
    /// Takes focus out of <paramref name="container"/> before it leaves the window: to
    /// <paramref name="preferred"/> when that can take focus, else to the first focusable element
    /// of the focus scope outside the container. Does nothing when focus is elsewhere.
    /// </summary>
    internal void MoveFocusOutOf(UIElement container, UIElement? preferred)
    {
        if (_focusedElement == null || !IsLogicallyInside(_focusedElement, container))
            return;

        UIElement? next = preferred != null && !IsLogicallyInside(preferred, container)
            ? FindFocusableIn(preferred)
            : null;

        if (next == null && GetFocusScopeRoot() is { } scope)
        {
            foreach (var element in GetVisualTree(scope))
            {
                if (CanFocus(element) && !IsLogicallyInside(element, container))
                {
                    next = element;
                    break;
                }
            }
        }

        SetFocusOrClear(next);
    }

    /// <summary>
    /// Moves focus to the first focusable element after <paramref name="element"/> in Tab order,
    /// wrapping around, for an element that is about to stop taking focus.
    /// </summary>
    internal void MoveFocusPast(UIElement element)
    {
        if (GetFocusScopeRoot() is not { } scope)
            return;

        UIElement? first = null;
        UIElement? next = null;
        bool passed = false;
        foreach (var candidate in GetVisualTree(scope))
        {
            if (ReferenceEquals(candidate, element))
            {
                passed = true;
                continue;
            }

            if (!CanFocus(candidate) || IsLogicallyInside(candidate, element))
                continue;

            if (passed)
            {
                next = candidate;
                break;
            }

            first ??= candidate;
        }

        SetFocusOrClear(next ?? first);
    }

    private void SetFocusOrClear(UIElement? element)
    {
        if (element != null)
        {
            SetFocus(element);
            return;
        }

        var old = _focusedElement;
        _focusedElement = null;
        old?.OnLostFocus();
    }

    /// <summary>
    /// Closes every open light-dismiss popup (<see cref="Popup.StaysOpen"/> false) that
    /// <paramref name="element"/>, the element clicked or about to take focus, lies outside of.
    /// The placement target of a popup counts as inside, so a toggle button bound to
    /// <see cref="Popup.IsOpen"/> closes the popup itself instead of reopening it.
    /// </summary>
    private void ClosePopupsIfOutside(UIElement? element)
    {
        List<PopupRoot>? outside = null;
        foreach (var overlay in _overlays)
        {
            if (overlay is PopupRoot root && !root.Owner.StaysOpen
                && !IsLogicallyInside(element, root)
                && !(root.Owner.PlacementTarget is { } target && IsLogicallyInside(element, target)))
            {
                (outside ??= new List<PopupRoot>()).Add(root);
            }
        }

        if (outside == null)
            return;

        foreach (var root in outside)
            root.Owner.IsOpen = false;
    }

    /// <summary>Closes the top-most open light-dismiss popup. True when there was one.</summary>
    private bool CloseTopLightDismissPopup()
    {
        for (int i = _overlays.Count - 1; i >= 0; i--)
        {
            if (_overlays[i] is PopupRoot root && !root.Owner.StaysOpen)
            {
                root.Owner.IsOpen = false;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when <paramref name="element"/> is <paramref name="container"/> or lies inside it.
    /// Content of an overlay a control opened (a popup, a dropdown list, a submenu) counts as
    /// inside the control that opened it.
    /// </summary>
    private static bool IsLogicallyInside(UIElement? element, UIElement container)
    {
        for (var current = element; current != null; current = LogicalParentOf(current))
        {
            if (ReferenceEquals(current, container))
                return true;
        }

        return false;
    }

    private static UIElement? LogicalParentOf(UIElement element) => element switch
    {
        PopupRoot root => root.Owner,
        ComboBox.ComboBoxPopupBorder combo => combo.Owner,
        DatePicker.DatePickerPopupBorder date => date.Owner,
        MenuItem.MenuPopupBorder menu => menu.Owner,
        _ => element.Parent,
    };

    private UIElement _capturedElement;
    public UIElement? CapturedElement => _capturedElement;

    // Elements currently under the mouse, deepest first (hit element .. root).
    // The full chain is stored (rather than just the deepest element) so IsMouseOver
    // can be cleared on every ancestor even if part of the old chain is detached
    // from the tree in the meantime (e.g. an overlay closing).
    private readonly List<UIElement> _hoverChain = new();

    /// <summary>The deepest element currently under the mouse, or null.</summary>
    public UIElement? HoveredElement => _hoverChain.Count > 0 ? _hoverChain[0] : null;

    /// <summary>
    /// Maintains IsMouseOver along the ancestor chain of the element under the mouse and
    /// raises MouseLeave/MouseEnter for elements that left or joined the chain. Driven by
    /// <see cref="ProcessMouse"/>, so hover state only updates on platforms that report
    /// mouse events.
    /// </summary>
    private void UpdateMouseOver(UIElement? target, int globalX, int globalY)
    {
        bool unchanged = target == null
            ? _hoverChain.Count == 0
            : _hoverChain.Count > 0 && ReferenceEquals(_hoverChain[0], target);
        if (unchanged)
            return;

        var newChain = new List<UIElement>();
        for (var current = target; current != null; current = current.Parent)
            newChain.Add(current);

        // Leave elements no longer under the mouse, deepest first.
        foreach (var element in _hoverChain)
        {
            if (!newChain.Contains(element))
            {
                element.IsMouseOver = false;
                element.RaiseEvent(new MouseEventArgs(UIElement.MouseLeaveEvent, element)
                {
                    GlobalX = globalX,
                    GlobalY = globalY
                });
            }
        }

        // Enter newly hovered elements, outermost first.
        for (int i = newChain.Count - 1; i >= 0; i--)
        {
            var element = newChain[i];
            if (!_hoverChain.Contains(element))
            {
                element.IsMouseOver = true;
                element.RaiseEvent(new MouseEventArgs(UIElement.MouseEnterEvent, element)
                {
                    GlobalX = globalX,
                    GlobalY = globalY
                });
            }
        }

        _hoverChain.Clear();
        _hoverChain.AddRange(newChain);
    }

    public void CaptureMouse(UIElement element)
    {
        _capturedElement = element;
    }

    public void ReleaseMouseCapture()
    {
        _capturedElement = null;
    }

    public HitTestResult InputHitTest(int x, int y)
    {
        // 1. Mouse Capture Priority
        if (_capturedElement != null)
        {
            var absPos = GetAbsolutePosition(_capturedElement);
            int localX = x - absPos.X;
            int localY = y - absPos.Y;
            return new HitTestResult(_capturedElement, localX, localY);
        }

        // 2. Check Overlays (Top to Bottom)
        for (int i = _overlays.Count - 1; i >= 0; i--)
        {
            var overlay = _overlays[i];

            // A tooltip never takes the pointer; the element beneath it does.
            if (overlay.Visibility && overlay is not ToolTipControl)
            {
                var hit = InputHitTestRecursive(overlay, x, y);
                if (hit != null)
                    return hit;

                // If overlay is a modal dialog/window, block input to background/lower overlays
                if (overlay is IModalOverlay modal && modal.IsModal)
                    return null;
            }
        }

        if (Content == null) return null;
        // Recursive search
        return InputHitTestRecursive(Content, x, y);
    }

    private Point GetAbsolutePosition(UIElement element)
    {
        // PointToScreen applies the ScrollViewer content translation, so captured-mouse
        // coordinates stay correct for elements inside scrolled content.
        return element.PointToScreen(new Point(0, 0));
    }

    private HitTestResult InputHitTestRecursive(UIElement element, int x, int y)
    {
        // A Popup has nothing to hit where it is declared (its content is hit-tested in the
        // overlay layer) and must not swallow clicks meant for siblings under its slot.
        if (!element.Visibility || !element.IsEnabled || element is Popup) return null;

        // x and y are relative to element.Parent

        if (x >= element.RenderSize.X && x < element.RenderSize.X + element.RenderSize.Width &&
            y >= element.RenderSize.Y && y < element.RenderSize.Y + element.RenderSize.Height)
        {
            // Point is inside this element.
            // New coordinates relative to this element:
            int localX = x - element.RenderSize.X;
            int localY = y - element.RenderSize.Y;

            HitTestResult hitChild = null;

            // Iterate children in reverse order (top-most first)
            int count = element.VisualChildrenCount;
            for (int i = count - 1; i >= 0; i--)
            {
                var child = element.GetVisualChild(i);

                // For a ScrollViewer, the Content child is rendered with a translation
                // of (-HorizontalOffset, -VerticalOffset), clipped to the viewport.
                // Hit testing must apply the same translation when descending into
                // Content so coordinates match what the user sees, and skip Content
                // entirely outside the viewport -- otherwise a click on the frame around
                // it (border line, padding gutter, title bar) walks into whichever
                // scrolled-away row the offset happens to put there.
                // Scrollbars / title / status bar are NOT translated or clipped.
                int childX = localX;
                int childY = localY;
                if (element is ScrollViewer sv && ReferenceEquals(child, sv.Content))
                {
                    var viewport = sv.GetContentViewport();
                    if (localX < viewport.X || localX >= viewport.X + viewport.Width ||
                        localY < viewport.Y || localY >= viewport.Y + viewport.Height)
                        continue;

                    childX += sv.HorizontalOffset;
                    childY += sv.VerticalOffset;
                }

                hitChild = InputHitTestRecursive(child, childX, childY);
                if (hitChild != null) return hitChild;
            }

            // If no child hit, but we are inside, return self with local coordinates
            return new HitTestResult(element, localX, localY);
        }

        return null;
    }

    /// <summary>
    /// Routes a mouse event through hit testing, focus acquisition, preview tunneling,
    /// and bubbling. Platform input managers should translate native coordinates and
    /// delegate here so all front ends share the same interaction semantics.
    /// </summary>
    public void ProcessMouse(MouseEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        RoutedEvent? previewEvent = null;
        if (e.RoutedEvent == UIElement.MouseDownEvent)
            previewEvent = UIElement.PreviewMouseDownEvent;
        else if (e.RoutedEvent == UIElement.MouseUpEvent)
            previewEvent = UIElement.PreviewMouseUpEvent;
        else if (e.RoutedEvent == UIElement.MouseMoveEvent)
            previewEvent = UIElement.PreviewMouseMoveEvent;
        else if (e.RoutedEvent == UIElement.MouseWheelEvent)
            previewEvent = UIElement.PreviewMouseWheelEvent;
        else
            throw new ArgumentException("The routed event must be a mouse down, up, move, or wheel event.", nameof(e));

        var hit = InputHitTest(e.GlobalX, e.GlobalY);
        UpdateMouseOver(hit?.Element, e.GlobalX, e.GlobalY);

        _lastPointer = new Point(e.GlobalX, e.GlobalY);
        if (e.RoutedEvent == UIElement.MouseMoveEvent)
            ToolTips.OnPointerMoved(hit?.Element, e.GlobalX, e.GlobalY);
        else
            _toolTips?.Dismiss();

        if (hit == null)
            return;

        if (e.RoutedEvent == UIElement.MouseDownEvent)
        {
            UIElement? focusTarget = hit.Element;
            while (focusTarget != null && focusTarget != this)
            {
                if (CanFocus(focusTarget))
                {
                    SetFocus(focusTarget);
                    break;
                }

                focusTarget = focusTarget.Parent;
            }
        }

        MouseEventArgs previewArgs = e is MouseWheelEventArgs wheelArgs
            ? new MouseWheelEventArgs(previewEvent, hit.Element) { Delta = wheelArgs.Delta }
            : new MouseEventArgs(previewEvent, hit.Element);
        previewArgs.GlobalX = e.GlobalX;
        previewArgs.GlobalY = e.GlobalY;
        previewArgs.GlobalXF = e.GlobalXF;
        previewArgs.GlobalYF = e.GlobalYF;

        hit.Element.RaiseEvent(previewArgs);
        if (previewArgs.Handled)
        {
            e.Handled = true;
            return;
        }

        hit.Element.RaiseEvent(e);
    }


    /// <summary>
    /// Sets focus to the first focusable element when none is set (e.g. on startup).
    /// If content is a TabControl, focuses the first control inside the selected tab so Tab order works.
    /// </summary>
    public void EnsureInitialFocus()
    {
        if (_focusedElement != null) return;
        if (Content == null) return;

        if (Content is TabControl tc && tc.SelectedIndex >= 0 && tc.SelectedIndex < tc.Items.Count
            && tc.Items[tc.SelectedIndex] is TabItem ti && ti.Content is UIElement tabContent)
            FocusFirstIn(tabContent);
        else
            FocusFirstIn(Content);
    }

    public void ProcessKey(KeyEventArgs e)
    {
        bool keyDown = e.RoutedEvent == UIElement.KeyDownEvent;
        if (keyDown)
        {
            // A key press hides the tooltip until the pointer moves to another element.
            _toolTips?.Dismiss();

            // Access keys are claimed before the focused control sees the key, so Alt+N moves
            // focus instead of typing the letter into a focused text box.
            if (TryProcessAccessKey(e))
            {
                _accessKeyUpPending = e.Key;
                e.Handled = true;
                return;
            }
        }
        else if (e.RoutedEvent == UIElement.KeyUpEvent && _accessKeyUpPending == e.Key)
        {
            // The release belongs to the access key that consumed the press, not to the
            // control that took focus in between.
            _accessKeyUpPending = null;
            e.Handled = true;
            return;
        }

        if (_focusedElement == null) return;

        // Two-phase event dispatch for WPF parity: Tunneling (Preview) then Bubbling
        RoutedEvent previewEvent = null;
        if (e.RoutedEvent == UIElement.KeyDownEvent) previewEvent = UIElement.PreviewKeyDownEvent;
        else if (e.RoutedEvent == UIElement.KeyUpEvent) previewEvent = UIElement.PreviewKeyUpEvent;

        if (previewEvent != null)
        {
            var previewArgs = new KeyEventArgs(previewEvent, e.Source ?? _focusedElement)
            {
                Key = e.Key,
                KeyChar = e.KeyChar,
                Modifiers = e.Modifiers
            };

            _focusedElement.RaiseEvent(previewArgs);

            if (previewArgs.Handled)
            {
                e.Handled = true;
                return;
            }
        }

        _focusedElement.RaiseEvent(e);

        // An Escape no control handled closes the top-most light-dismiss popup.
        if (!e.Handled && keyDown && e.Key == System.ConsoleKey.Escape && CloseTopLightDismissPopup())
            e.Handled = true;

        // Bug: Tab navigation runs twice on Windows console (moving focus away immediately).
        // Root cause: ProcessKey is called for both KeyDown and KeyUp events, but does not check the event type before tabbing.
        // Fix: Restrict Tab navigation to KeyDown events only.
        // Regression: Handled by checking e.RoutedEvent == UIElement.KeyDownEvent.
        if (!e.Handled && e.RoutedEvent == UIElement.KeyDownEvent && e.Key == System.ConsoleKey.Tab)
            MoveFocus(e.Modifiers.HasFlag(System.ConsoleModifiers.Shift) ? -1 : 1);
    }

    private void MoveFocus(int direction)
    {
        // If there is an active overlay (modal), restrict focus navigation to it.
        UIElement? rootForFocus = GetFocusScopeRoot();

        if (rootForFocus == null) return;

        UIElement firstFocusable = null;
        UIElement lastFocusable = null;
        UIElement target = null;
        UIElement previousFocusable = null;
        bool foundCurrent = false;

        foreach (var el in GetVisualTree(rootForFocus))
        {
            if (CanFocus(el))
            {
                if (firstFocusable == null) firstFocusable = el;
                lastFocusable = el;

                if (direction > 0)
                {
                    if (foundCurrent)
                    {
                        target = el;
                        break;
                    }
                    if (el == _focusedElement) foundCurrent = true;
                }
                else
                {
                    if (el == _focusedElement && !foundCurrent)
                    {
                        target = previousFocusable;
                        foundCurrent = true;
                        // We continue iteration to ensure lastFocusable is correctly identified for wraparound
                    }
                    previousFocusable = el;
                }
            }
        }

        if (target == null)
        {
            // If we didn't find a target, it's either because we reached the end (wrap around)
            // or the current focused element wasn't in this tree.
            if (direction > 0) target = firstFocusable;
            else target = lastFocusable;
        }

        if (target != null)
            SetFocus(target);
    }

    private bool CanFocus(UIElement element)
    {
        if (element == null || !element.Focusable) return false;

        return IsInteractive(element);
    }

    /// <summary>
    /// False when the element or any ancestor is hidden or disabled: descendants of such a
    /// container are not interactive even when their own local flags remain true.
    /// </summary>
    private static bool IsInteractive(UIElement element)
    {
        for (UIElement? current = element; current != null; current = current.Parent)
        {
            if (!current.IsEnabled || !current.Visibility)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Sets focus to the first focusable element inside the given container (e.g. tab content).
    /// Called by TabControl when the selected tab changes so keys go to the visible tab.
    /// </summary>
    public void FocusFirstIn(UIElement container)
    {
        if (container == null) return;
        foreach (var el in GetVisualTree(container))
        {
            if (CanFocus(el))
            {
                SetFocus(el);
                return;
            }
        }
    }

    internal VisualTreeEnumerable GetVisualTree(UIElement root)
    {
        return new VisualTreeEnumerable(root);
    }

    internal readonly struct VisualTreeEnumerable : IEnumerable<UIElement>
    {
        private readonly UIElement _root;
        public VisualTreeEnumerable(UIElement root) => _root = root;
        public VisualTreeEnumerator GetEnumerator() => new VisualTreeEnumerator(_root);

        IEnumerator<UIElement> IEnumerable<UIElement>.GetEnumerator() => GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    internal struct VisualTreeEnumerator : IEnumerator<UIElement>
    {
        private PooledStack<(UIElement element, bool secondPass)> _stack;
        private UIElement _current;

        public VisualTreeEnumerator(UIElement root)
        {
            _stack = new PooledStack<(UIElement element, bool secondPass)>(16);
            if (root != null)
                _stack.Push((root, false));
            _current = default!;
        }

        public UIElement Current => _current;
        object IEnumerator.Current => _current;

        public void Dispose()
        {
            _stack.Dispose();
        }

        public void Reset() => throw new NotSupportedException();

        public bool MoveNext()
        {
            // Skip null entries: GetVisualChild implementations may hand back null
            // for empty slots, and enumerating past one must not tear down focus
            // navigation with a NullReferenceException.
            while (_stack.Count > 0)
            {
                var (current, secondPass) = _stack.Pop();
                if (current == null) continue;
                _current = current;

                if (!secondPass)
                {
                    if (current is TabControl tab)
                    {
                        // Second yield for tab strip
                        _stack.Push((current, true));
                        // Content
                        if (tab.SelectedIndex >= 0 && tab.SelectedIndex < tab.Items.Count)
                        {
                            var item = tab.Items[tab.SelectedIndex];
                            // Need to check if item is TabItem or just UIElement content
                            UIElement? content = null;
                            if (item is TabItem ti) content = ti.Content as UIElement;
                            else content = item as UIElement;

                            if (content != null) _stack.Push((content, false));
                        }
                    }
                    else if (current is Popup { OpenRoot: { } popupRoot })
                    {
                        // The content of an open popup lives in the overlay layer but belongs to
                        // the page: it follows the popup in Tab order.
                        _stack.Push((popupRoot, false));
                    }
                    else
                    {
                        // Normal children in reverse order
                        for (int i = current.VisualChildrenCount - 1; i >= 0; i--)
                        {
                            var child = current.GetVisualChild(i);
                            if (child != null) _stack.Push((child, false));
                        }
                    }
                }
                return true;
            }
            return false;
        }
    }

    private struct PooledStack<T> : IDisposable
    {
        private T[] _array;
        private int _count;

        public PooledStack(int capacity)
        {
            _array = System.Buffers.ArrayPool<T>.Shared.Rent(capacity);
            _count = 0;
        }

        public int Count => _count;

        public void Push(T item)
        {
            if (_array == null)
            {
                _array = System.Buffers.ArrayPool<T>.Shared.Rent(4);
            }

            if (_count == _array.Length)
            {
                var newArray = System.Buffers.ArrayPool<T>.Shared.Rent(_array.Length * 2);
                Array.Copy(_array, newArray, _count);
                System.Buffers.ArrayPool<T>.Shared.Return(_array, clearArray: true);
                _array = newArray;
            }
            _array[_count++] = item;
        }

        public T Pop()
        {
            if (_count == 0) throw new InvalidOperationException("Stack is empty");
            var item = _array[--_count];
            _array[_count] = default!; // Clear reference
            return item;
        }

        public void Dispose()
        {
            if (_array != null)
            {
                System.Buffers.ArrayPool<T>.Shared.Return(_array, clearArray: true);
                _array = null!;
                _count = 0;
            }
        }
    }

    public event EventHandler VisualChanged;
    public override void Invalidate()
    {
        VisualChanged?.Invoke(this, EventArgs.Empty);
    }
}
