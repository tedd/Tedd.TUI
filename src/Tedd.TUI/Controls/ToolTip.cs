using System;
using System.Collections.Generic;

namespace Tedd.TUI.Controls;

/// <summary>
/// A small box of help text shown while the pointer rests on an element, equivalent to the WPF
/// <c>ToolTip</c>. Give an element one with <see cref="UIElement.ToolTip"/> or the attached
/// <see cref="ToolTipService.ToolTipProperty"/>; a plain string is wrapped in a ToolTip for you.
/// The window shows it one row below the pointer, or above the pointer when the window ends first.
/// </summary>
/// <remarks>
/// String content wraps at <see cref="MaxTextWidth"/> columns and keeps explicit line breaks.
/// Any other content is presented the way a <see cref="ContentControl"/> presents it. A tooltip
/// is opaque, and never takes focus or the pointer: clicks reach whatever lies beneath it.
/// </remarks>
public class ToolTip : ContentControl
{
    private readonly List<string> _lines = new();

    public ToolTip()
    {
        Padding = new Thickness(1, 0, 1, 0);
    }

    public static readonly DependencyProperty MaxTextWidthProperty =
        DependencyProperty.Register("MaxTextWidth", typeof(int), typeof(ToolTip), 40);

    /// <summary>The longest line of text content before it wraps onto the next line.</summary>
    public int MaxTextWidth
    {
        get => (int)GetValue(MaxTextWidthProperty);
        set => SetValue(MaxTextWidthProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Content is not string text)
            return base.MeasureOverride(availableSize);

        var padding = Padding;
        int horizontal = padding.Left + padding.Right;
        int limit = Math.Max(1, Math.Min(MaxTextWidth, availableSize.Width - horizontal));

        _lines.Clear();
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
            TextBlock.WrapSingleLine(line, limit, _lines);

        int widest = 0;
        foreach (var line in _lines)
            widest = Math.Max(widest, line.Length);

        return new Size(widest + horizontal, _lines.Count + padding.Top + padding.Bottom);
    }

    protected override void ArrangeOverride(Size finalSize)
    {
        if (Content is not string)
            base.ArrangeOverride(finalSize);
    }

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
        int x = RenderSize.X + offsetX;
        int y = RenderSize.Y + offsetY;
        int width = RenderSize.Width;
        int height = RenderSize.Height;
        if (width <= 0 || height <= 0)
            return;

        // Opaque, so the text it covers never shows through. A theme without a ToolTip style
        // still gets a readable box.
        buffer.FillRect(x, y, width, height, ' ', Foreground, Background ?? TuiColor.DarkGray);

        if (Content is not string)
        {
            base.Render(buffer, offsetX, offsetY);
            return;
        }

        var padding = Padding;
        int left = x + padding.Left;
        int right = x + width - padding.Right;
        for (int row = 0; row < _lines.Count && padding.Top + row < height; row++)
        {
            string line = _lines[row];
            int cy = y + padding.Top + row;
            for (int i = 0; i < line.Length && left + i < right; i++)
                buffer.SetPixel(left + i, cy, line[i], Foreground, buffer.GetPixel(left + i, cy).Background);
        }
    }
}
