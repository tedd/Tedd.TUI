using System;

namespace Tedd.TUI.Surface.Skia.Tests.TestInfrastructure;

/// <summary>
/// Frames used by more than one backend's parity suite, so the terminal, the Skia hosts
/// and the SDL2 host are all compared on identical content.
/// </summary>
internal static class ParityScenes
{
    /// <summary>
    /// A grid where neighbouring cells never share a color pair or a glyph. Runs of one
    /// background, runs of one foreground and blank cells all break every few columns, so
    /// a backend that mis-assembles runs, drops a row or shifts a glyph cannot pass.
    /// </summary>
    public static VirtualBuffer ColorPatchwork(int columns, int rows)
    {
        const string glyphs = " ABC#█░▓·MW";
        var buffer = new VirtualBuffer(columns, rows);

        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < columns; x++)
            {
                var background = TuiColor.FromRgb(
                    (byte)(20 + (x * 23) % 200),
                    (byte)(30 + (y * 37) % 200),
                    (byte)(40 + ((x + y) * 17) % 200));
                var foreground = TuiColor.FromRgb(
                    (byte)(255 - (y * 41) % 200),
                    (byte)(255 - (x * 29) % 200),
                    (byte)(255 - ((x * y) * 13) % 200));

                buffer.SetPixel(x, y, glyphs[(x + y * 3) % glyphs.Length], foreground, background);
            }
        }

        return buffer;
    }

    /// <summary>A window whose title bar, border and body each use their own color pair.</summary>
    public static TuiWindow TextAndBorders()
    {
        var body = new StackPanel { Orientation = Orientation.Vertical };
        body.AddChild(new TextBlock { Text = "Parity", Foreground = TuiColor.FromRgb(255, 220, 80) });
        body.AddChild(new TextBlock { Text = "check", Foreground = TuiColor.FromRgb(80, 220, 255) });

        var border = new Border
        {
            Child = body,
            BorderColor = TuiColor.FromRgb(200, 80, 200),
            Background = TuiColor.FromRgb(24, 24, 48)
        };

        return new TuiWindow
        {
            Content = border,
            Background = TuiColor.FromRgb(8, 8, 8)
        };
    }

    /// <summary>
    /// Scrollable text with a permanent vertical scrollbar. The bar is drawn with the
    /// block-drawing glyphs (▲ ░ █ ▼) whose ink coverage tells a pixel host's rendering
    /// of the thumb apart from the track, which is what the drag tests assert against.
    /// </summary>
    public static (TuiWindow Window, ScrollViewer Viewer) ScrollableText(int lines)
    {
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < lines; i++)
            stack.AddChild(new TextBlock { Text = $"line {i:00}" });

        var viewer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var window = new TuiWindow
        {
            Content = viewer,
            Background = TuiColor.FromRgb(16, 16, 32)
        };

        return (window, viewer);
    }
}
