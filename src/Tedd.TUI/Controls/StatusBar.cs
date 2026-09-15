using System;

namespace Tedd.TUI.Controls;

/// <summary>
/// A bar of status information along the edge of a window, equivalent to the WPF
/// <c>StatusBar</c>: a horizontal <see cref="DockPanel"/> whose background fills its whole
/// row. Items dock left by default; set <c>DockPanel.Dock="Right"</c> on an item to pin it to
/// the right-hand end. A <see cref="Separator"/> inside a status bar is drawn as a vertical bar.
/// </summary>
/// <example>
/// <code>
/// &lt;StatusBar DockPanel.Dock="Bottom"&gt;
///   &lt;StatusBarItem Content="Ready" /&gt;
///   &lt;Separator /&gt;
///   &lt;StatusBarItem DockPanel.Dock="Right" Content="UTF-8" /&gt;
/// &lt;/StatusBar&gt;
/// </code>
/// </example>
public class StatusBar : DockPanel
{
    public StatusBar()
    {
        // Items keep their natural widths; the bar's own background fills whatever is left.
        LastChildFill = false;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var items = base.MeasureOverride(availableSize);

        // A status bar spans the edge it is docked to, but an unbounded offer is not an edge:
        // there it is exactly as wide as its items. It is never shorter than one row, so an
        // empty bar still shows.
        int width = LayoutExtent.IsInfinite(availableSize.Width)
            ? items.Width
            : Math.Max(items.Width, availableSize.Width);
        return new Size(width, Math.Max(1, items.Height));
    }

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
        if (Background is { } background && RenderSize.Width > 0 && RenderSize.Height > 0)
        {
            buffer.FillRect(RenderSize.X + offsetX, RenderSize.Y + offsetY,
                RenderSize.Width, RenderSize.Height, ' ', Foreground, background);
        }

        base.Render(buffer, offsetX, offsetY);
    }
}
