namespace Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure;

/// <summary>Small TUI scenes with known geometry and saturated colours, shared by the host tests.</summary>
internal static class Scenes
{
    public static readonly TuiColor Black = TuiColor.FromRgb(0, 0, 0);
    public static readonly TuiColor Blue = TuiColor.FromRgb(0, 0, 200);
    public static readonly TuiColor Red = TuiColor.FromRgb(255, 0, 0);
    public static readonly TuiColor Green = TuiColor.FromRgb(0, 255, 0);
    public static readonly TuiColor Yellow = TuiColor.FromRgb(255, 255, 0);
    public static readonly TuiColor Cyan = TuiColor.FromRgb(0, 255, 255);

    public static readonly TuiColor[] RowPalette = { Red, Green, Yellow, Cyan };

    /// <summary>
    /// A 10x4 single-line red border on blue, anchored top-left, with the green text "Hi" in
    /// its top-left content cell (Padding 0, so content starts at border-local (1, 1)).
    /// </summary>
    public static (TuiWindow Window, Border Border, TextBlock Text) BorderScene()
    {
        var text = new TextBlock { Text = "Hi", Foreground = Green };
        var border = new Border
        {
            Width = 10,
            Height = 4,
            Background = Blue,
            BorderColor = Red,
            BoxStyle = BoxStyle.Single,
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = text,
        };
        return (new TuiWindow { Content = border }, border, text);
    }

    /// <summary>
    /// A 12x6 vertical ScrollViewer (scrollbar in column 11, viewport rows 0-5) over
    /// <paramref name="rowCount"/> one-line rows "Row00", "Row01", ... coloured from
    /// <see cref="RowPalette"/>. With 30 rows: Maximum 24, viewport 6, inner track rows 1-4,
    /// one-cell thumb, three cells of thumb travel.
    /// </summary>
    public static (TuiWindow Window, ScrollViewer Viewer) ScrollScene(int rowCount = 30)
    {
        var stack = new StackPanel();
        for (int i = 0; i < rowCount; i++)
            stack.AddChild(new TextBlock { Text = $"Row{i:00}", Foreground = RowPalette[i % RowPalette.Length] });

        var viewer = new ScrollViewer
        {
            Width = 12,
            Height = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Content = stack,
        };
        return (new TuiWindow { Content = viewer }, viewer);
    }
}

/// <summary>A focusable element that records every key event the TUI delivers to it.</summary>
internal sealed class KeyProbe : UIElement
{
    public List<KeyEventArgs> Keys { get; } = new();

    public KeyProbe()
    {
        Focusable = true;
    }

    protected override Size MeasureOverride(Size availableSize) => new Size(4, 1);

    public override void Render(VirtualBuffer buffer, int offsetX, int offsetY)
    {
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        Keys.Add(e);
        e.Handled = true;
    }
}
