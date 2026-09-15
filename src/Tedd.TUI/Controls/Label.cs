using System;
using System.Text;

namespace Tedd.TUI.Controls;

/// <summary>
/// A caption for another control, equivalent to the WPF <c>Label</c>. A string
/// <see cref="ContentControl.Content"/> may mark an access key with an underscore:
/// <c>"_Name:"</c> shows <c>Name:</c> with the <c>N</c> drawn in
/// <see cref="AccessKeyForeground"/>. Pressing Alt and that key anywhere in the window, or
/// clicking the label, moves focus to <see cref="Target"/>. Write <c>__</c> for a literal
/// underscore; only the first single underscore marks a key.
/// </summary>
/// <remarks>
/// <para>In XAML the target is usually bound by name:
/// <c>&lt;Label Content="_Name:" Target="{Binding ElementName=NameBox}" /&gt;</c>.</para>
/// <para>Content that is not a string (an element, a number) is presented by the inherited
/// <see cref="ContentControl"/> template and carries no access key.</para>
/// </remarks>
public class Label : ContentControl
{
    public static readonly DependencyProperty TargetProperty =
        DependencyProperty.Register("Target", typeof(UIElement), typeof(Label), null);

    /// <summary>The control that receives focus when the access key is pressed or the label is clicked.</summary>
    public UIElement? Target
    {
        get => (UIElement?)GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    public static readonly DependencyProperty AccessKeyForegroundProperty =
        DependencyProperty.Register("AccessKeyForeground", typeof(TuiColor), typeof(Label), TuiColor.Yellow);

    /// <summary>Colour of the access key character; a character cell cannot be underlined.</summary>
    public TuiColor AccessKeyForeground
    {
        get => (TuiColor)GetValue(AccessKeyForegroundProperty);
        set => SetValue(AccessKeyForegroundProperty, value);
    }

    /// <summary>The access key in upper case, or <c>'\0'</c> when the content marks none.</summary>
    public char AccessKey => ParseAccessText(Content as string).Key;

    private bool HasTextContent => Content is string or null;

    /// <summary>
    /// Splits access-key markup into the text to display, the index of the key character in
    /// it (-1 when there is none) and the key itself in upper case.
    /// </summary>
    internal static (string Text, int KeyIndex, char Key) ParseAccessText(string? source)
    {
        if (string.IsNullOrEmpty(source))
            return (string.Empty, -1, '\0');

        var text = new StringBuilder(source.Length);
        int keyIndex = -1;
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (c == '_' && i + 1 < source.Length)
            {
                char next = source[i + 1];
                if (next == '_')
                {
                    text.Append('_');
                    i++;
                    continue;
                }

                if (keyIndex < 0)
                {
                    keyIndex = text.Length;
                    text.Append(next);
                    i++;
                    continue;
                }
            }

            text.Append(c);
        }

        char key = keyIndex >= 0 ? char.ToUpperInvariant(text[keyIndex]) : '\0';
        return (text.ToString(), keyIndex, key);
    }

    /// <summary>
    /// Moves focus to <see cref="Target"/>, or to the first focusable element inside it. True when
    /// an element took focus.
    /// </summary>
    public bool FocusTarget() =>
        Target is { } target && target.GetRoot() is TuiWindow window && window.FocusAccessKeyTarget(target);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (!HasTextContent)
            return base.MeasureOverride(availableSize);

        var padding = Padding;
        var (text, _, _) = ParseAccessText(Content as string);
        return new Size(text.Length + padding.Left + padding.Right, 1 + padding.Top + padding.Bottom);
    }

    protected override void ArrangeOverride(Size finalSize)
    {
        if (!HasTextContent)
            base.ArrangeOverride(finalSize);
    }

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
        if (!HasTextContent)
        {
            base.Render(buffer, offsetX, offsetY);
            return;
        }

        var padding = Padding;
        var (text, keyIndex, _) = ParseAccessText(Content as string);
        int x = RenderSize.X + offsetX + padding.Left;
        int y = RenderSize.Y + offsetY + padding.Top;
        int width = Math.Min(text.Length, RenderSize.Width - padding.Left - padding.Right);
        if (RenderSize.Height - padding.Top - padding.Bottom <= 0)
            return;

        for (int i = 0; i < width; i++)
        {
            var background = Background ?? buffer.GetPixel(x + i, y).Background;
            var foreground = i == keyIndex ? AccessKeyForeground : Foreground;
            buffer.SetPixel(x + i, y, text[i], foreground, background);
        }
    }

    public override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Handled)
            return;

        // Like an HTML label, a click hands focus to the control the label describes.
        if (FocusTarget())
            e.Handled = true;
    }
}
