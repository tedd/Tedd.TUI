using System;

namespace Tedd.TUI.Controls;

public class Separator : Control
{
    public Separator()
    {
        Focusable = false;
        Height = 1;
    }

    /// <summary>
    /// True inside a <see cref="StatusBar"/>, where items run left to right and the separator is
    /// a vertical bar one column wide.
    /// </summary>
    private bool IsVertical => Parent is StatusBar;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (TemplateRoot == null && IsVertical)
        {
            Thickness padding = Padding;
            return new Size(1 + padding.Left + padding.Right, 1 + padding.Top + padding.Bottom);
        }

        return base.MeasureOverride(availableSize);
    }

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
        if (TemplateRoot != null)
        {
            base.Render(buffer, offsetX, offsetY);
            return;
        }

        Thickness padding = Padding;

        int width = Math.Max(0, RenderSize.Width - padding.Left - padding.Right);
        int height = Math.Max(0, RenderSize.Height - padding.Top - padding.Bottom);
        if (width <= 0 || height <= 0) return;

        int x = RenderSize.X + offsetX + padding.Left;
        int y = RenderSize.Y + offsetY + padding.Top;

        if (IsVertical)
        {
            for (int row = 0; row < height; row++)
            {
                var background = Background ?? buffer.GetPixel(x, y + row).Background;
                buffer.SetPixel(x, y + row, '\u2502', Foreground, background); // light vertical line
            }
            return;
        }

        // Draw a line across the width
        char c = '\u2500'; // light horizontal line

        if (Background.HasValue)
        {
            buffer.DrawHLine(x, y, width, c, Foreground, Background.Value);
        }
        else
        {
            for (int i = 0; i < width; i++)
            {
                var bg = buffer.GetPixel(x + i, y).Background;
                buffer.SetPixel(x + i, y, c, Foreground, bg);
            }
        }
    }
}
