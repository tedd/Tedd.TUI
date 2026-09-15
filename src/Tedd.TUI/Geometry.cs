namespace Tedd.TUI;

// Intent: give the layout pipeline one definition of "no constraint along this axis".
// Why:
// - Stacking and scrolling containers offer int.MaxValue along the axis they let content
//   grow in, the TUI's stand-in for WPF's double.PositiveInfinity. Controls that echoed the
//   offer back as their desired size (Table, TabControl, a bare ScrollBar) made a whole
//   document int.MaxValue cells wide; every later `x + width` overflowed, Panel.Render's
//   clip cull judged the children off-screen and a scrollable Border came up blank.
// Constraints/Invariants:
// - UIElement.Measure subtracts margins from the offer before MeasureOverride sees it, so
//   an unbounded offer is not always exactly int.MaxValue; anything in the upper half of the
//   int range counts. No terminal, window or browser tab is a billion cells wide.
// Verification: src/Tedd.TUI.Tests/UnboundedMeasureTests.cs
/// <summary>
/// Layout constants and helpers for the measure pass.
/// </summary>
public static class LayoutExtent
{
    /// <summary>
    /// The unbounded extent a container offers along an axis it scrolls or stacks; the TUI
    /// equivalent of WPF's <c>double.PositiveInfinity</c>.
    /// </summary>
    public const int Infinite = int.MaxValue;

    /// <summary>
    /// True when <paramref name="extent"/> is an unbounded offer rather than a real size.
    /// A control that fills whatever it is given must fall back to its natural size when
    /// this is true instead of reporting the offer.
    /// </summary>
    public static bool IsInfinite(int extent) => extent >= int.MaxValue / 2;
}

public struct Point
{
    public int X { get; set; }
    public int Y { get; set; }

    public Point(int x, int y)
    {
        X = x;
        Y = y;
    }
}

public struct Size
{
    public int Width { get; set; }
    public int Height { get; set; }

    public Size(int width, int height)
    {
        Width = width;
        Height = height;
    }
}

public struct Rect
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }

    public Rect(int x, int y, int width, int height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public Rect(Point location, Size size)
    {
        X = location.X;
        Y = location.Y;
        Width = size.Width;
        Height = size.Height;
    }
}
