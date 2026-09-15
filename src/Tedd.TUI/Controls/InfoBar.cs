using System;
using System.Collections.Generic;

namespace Tedd.TUI.Controls;

/// <summary>Severity of an <see cref="InfoBar"/>; it picks the bar's accent colour and icon.</summary>
public enum InfoBarSeverity
{
    Informational,
    Success,
    Warning,
    Error
}

/// <summary>
/// An inline, dismissible message bar, equivalent to the WinUI <c>InfoBar</c>. It shows an
/// accent stripe and icon in the <see cref="Severity"/> colour, a <see cref="Title"/> row, a
/// <see cref="Message"/> wrapped to the available width, and a <c>[x]</c> close button while
/// <see cref="IsClosable"/>. A closed bar (<see cref="IsOpen"/> false) takes no space, so the
/// content below it moves up.
/// </summary>
/// <remarks>
/// The close button responds to a click, and to Enter, Space or Escape while the bar has
/// focus. <see cref="Closed"/> is raised however the bar closes, a binding on
/// <see cref="IsOpen"/> included.
/// </remarks>
public class InfoBar : UIElement
{
    // Columns before the text: accent stripe, gap, icon, gap.
    private const int TextColumn = 4;
    private const string CloseGlyph = "[x]";

    private readonly List<string> _messageLines = new();
    private int _laidOutWidth = -1;

    public InfoBar()
    {
        Focusable = true;
    }

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register("Title", typeof(string), typeof(InfoBar), string.Empty);

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty MessageProperty =
        DependencyProperty.Register("Message", typeof(string), typeof(InfoBar), string.Empty);

    /// <summary>The message text. Explicit line breaks are kept; long lines wrap at word boundaries.</summary>
    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public static readonly DependencyProperty SeverityProperty =
        DependencyProperty.Register("Severity", typeof(InfoBarSeverity), typeof(InfoBar), InfoBarSeverity.Informational);

    public InfoBarSeverity Severity
    {
        get => (InfoBarSeverity)GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    public static readonly DependencyProperty IsOpenProperty =
        DependencyProperty.Register("IsOpen", typeof(bool), typeof(InfoBar), true, bindsTwoWayByDefault: true);

    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public static readonly DependencyProperty IsClosableProperty =
        DependencyProperty.Register("IsClosable", typeof(bool), typeof(InfoBar), true);

    public bool IsClosable
    {
        get => (bool)GetValue(IsClosableProperty);
        set => SetValue(IsClosableProperty, value);
    }

    public static readonly DependencyProperty InformationalColorProperty =
        DependencyProperty.Register("InformationalColor", typeof(TuiColor), typeof(InfoBar), TuiColor.Cyan);

    public TuiColor InformationalColor
    {
        get => (TuiColor)GetValue(InformationalColorProperty);
        set => SetValue(InformationalColorProperty, value);
    }

    public static readonly DependencyProperty SuccessColorProperty =
        DependencyProperty.Register("SuccessColor", typeof(TuiColor), typeof(InfoBar), TuiColor.Green);

    public TuiColor SuccessColor
    {
        get => (TuiColor)GetValue(SuccessColorProperty);
        set => SetValue(SuccessColorProperty, value);
    }

    public static readonly DependencyProperty WarningColorProperty =
        DependencyProperty.Register("WarningColor", typeof(TuiColor), typeof(InfoBar), TuiColor.Yellow);

    public TuiColor WarningColor
    {
        get => (TuiColor)GetValue(WarningColorProperty);
        set => SetValue(WarningColorProperty, value);
    }

    public static readonly DependencyProperty ErrorColorProperty =
        DependencyProperty.Register("ErrorColor", typeof(TuiColor), typeof(InfoBar), TuiColor.Red);

    public TuiColor ErrorColor
    {
        get => (TuiColor)GetValue(ErrorColorProperty);
        set => SetValue(ErrorColorProperty, value);
    }

    public static readonly DependencyProperty TitleForegroundProperty =
        DependencyProperty.Register("TitleForeground", typeof(TuiColor), typeof(InfoBar), TuiColor.White);

    public TuiColor TitleForeground
    {
        get => (TuiColor)GetValue(TitleForegroundProperty);
        set => SetValue(TitleForegroundProperty, value);
    }

    public static readonly DependencyProperty CloseButtonColorProperty =
        DependencyProperty.Register("CloseButtonColor", typeof(TuiColor), typeof(InfoBar), TuiColor.Gray);

    public TuiColor CloseButtonColor
    {
        get => (TuiColor)GetValue(CloseButtonColorProperty);
        set => SetValue(CloseButtonColorProperty, value);
    }

    public static readonly DependencyProperty FocusedCloseButtonColorProperty =
        DependencyProperty.Register("FocusedCloseButtonColor", typeof(TuiColor), typeof(InfoBar), TuiColor.Yellow);

    public TuiColor FocusedCloseButtonColor
    {
        get => (TuiColor)GetValue(FocusedCloseButtonColorProperty);
        set => SetValue(FocusedCloseButtonColorProperty, value);
    }

    /// <summary>Raised when <see cref="IsOpen"/> turns false, whatever closed the bar.</summary>
    public event EventHandler? Closed;

    /// <summary>The accent colour of the current <see cref="Severity"/>.</summary>
    public TuiColor SeverityColor => Severity switch
    {
        InfoBarSeverity.Success => SuccessColor,
        InfoBarSeverity.Warning => WarningColor,
        InfoBarSeverity.Error => ErrorColor,
        _ => InformationalColor,
    };

    /// <summary>The icon of the current <see cref="Severity"/>; every one prints a single column wide.</summary>
    public char SeverityIcon => Severity switch
    {
        InfoBarSeverity.Success => '√',
        InfoBarSeverity.Warning => '!',
        InfoBarSeverity.Error => '×',
        _ => 'i',
    };

    /// <summary>Closes the bar (sets <see cref="IsOpen"/> to false).</summary>
    public void Close() => IsOpen = false;

    private int CloseReserve => IsClosable ? CloseGlyph.Length + 1 : 0;

    protected override void OnPropertyChanged(DependencyProperty dp)
    {
        base.OnPropertyChanged(dp);

        // A closed bar takes no room and cannot keep focus: hand it on, as Tab would.
        if (dp == IsOpenProperty && !IsOpen && IsFocused && GetRoot() is TuiWindow window)
            window.MoveFocusPast(this);

        if (dp == IsOpenProperty || dp == IsClosableProperty)
        {
            // Only a bar that can be closed has anything to do with the keyboard.
            Focusable = IsOpen && IsClosable;
        }

        if (dp == MessageProperty || dp == IsClosableProperty)
            _laidOutWidth = -1;

        if (dp == IsOpenProperty && !IsOpen)
            Closed?.Invoke(this, EventArgs.Empty);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!IsOpen)
            return new Size(0, 0);

        int width = LayoutExtent.IsInfinite(availableSize.Width)
            ? TextColumn + NaturalTextWidth() + CloseReserve + 1
            : availableSize.Width;
        LayOutMessage(width);

        int rows = (string.IsNullOrEmpty(Title) ? 0 : 1) + _messageLines.Count;
        return new Size(width, Math.Max(1, rows));
    }

    private int NaturalTextWidth()
    {
        int widest = Title?.Length ?? 0;
        foreach (var line in (Message ?? string.Empty).Replace("\r\n", "\n").Split('\n'))
            widest = Math.Max(widest, line.Length);
        return widest;
    }

    private void LayOutMessage(int width)
    {
        _messageLines.Clear();
        _laidOutWidth = width;

        string message = Message ?? string.Empty;
        if (message.Length == 0)
            return;

        int textWidth = Math.Max(1, width - TextColumn - CloseReserve - 1);
        foreach (var line in message.Replace("\r\n", "\n").Split('\n'))
            TextBlock.WrapSingleLine(line, textWidth, _messageLines);
    }

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
        int w = RenderSize.Width;
        int h = RenderSize.Height;
        if (!IsOpen || w <= 0 || h <= 0)
            return;

        if (_laidOutWidth != w)
            LayOutMessage(w);

        int x = RenderSize.X + offsetX;
        int y = RenderSize.Y + offsetY;
        var accent = SeverityColor;

        if (Background is { } fill)
            buffer.FillRect(x, y, w, h, ' ', Foreground, fill);

        for (int row = 0; row < h; row++)
            buffer.SetPixel(x, y + row, '▌', accent, buffer.GetPixel(x, y + row).Background);
        if (w > 2)
            buffer.SetPixel(x + 2, y, SeverityIcon, accent, buffer.GetPixel(x + 2, y).Background);

        int textRight = x + w - CloseReserve - 1;
        int line = 0;
        if (!string.IsNullOrEmpty(Title))
        {
            DrawText(buffer, x + TextColumn, y, Title, TitleForeground, textRight);
            line = 1;
        }

        for (int i = 0; i < _messageLines.Count && line < h; i++, line++)
            DrawText(buffer, x + TextColumn, y + line, _messageLines[i], Foreground, textRight);

        if (IsClosable && w >= TextColumn + CloseReserve + 1)
        {
            var color = IsFocused ? FocusedCloseButtonColor : CloseButtonColor;
            int closeX = x + w - CloseGlyph.Length - 1;
            for (int i = 0; i < CloseGlyph.Length; i++)
                buffer.SetPixel(closeX + i, y, CloseGlyph[i], color, buffer.GetPixel(closeX + i, y).Background);
        }
    }

    private static void DrawText(VirtualBuffer buffer, int x, int y, string text, TuiColor foreground, int right)
    {
        for (int i = 0; i < text.Length && x + i < right; i++)
            buffer.SetPixel(x + i, y, text[i], foreground, buffer.GetPixel(x + i, y).Background);
    }

    public override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Handled || !IsClosable)
            return;

        int closeX = RenderSize.Width - CloseGlyph.Length - 1;
        if (e.Y == 0 && e.X >= closeX && e.X < closeX + CloseGlyph.Length)
        {
            Close();
            e.Handled = true;
        }
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || !IsClosable)
            return;

        if (e.Key is ConsoleKey.Enter or ConsoleKey.Spacebar or ConsoleKey.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
