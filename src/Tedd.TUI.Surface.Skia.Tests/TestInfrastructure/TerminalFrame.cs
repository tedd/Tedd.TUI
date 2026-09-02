using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Tedd.TUI.Surface.Skia.Tests.TestInfrastructure;

/// <summary>
/// The cell grid a VT terminal ends up displaying for one frame.
/// </summary>
/// <remarks>
/// A frame is pushed through <see cref="AnsiTrueColorRenderer"/> and the escape stream it
/// writes is replayed back into a grid. Graphics backends are then compared against that
/// grid rather than against the <see cref="VirtualBuffer"/> they were handed, so a parity
/// failure means the two front ends genuinely disagree about what the user sees.
/// </remarks>
internal sealed class TerminalFrame
{
    private readonly Cell[] _cells;

    private TerminalFrame(VirtualBuffer buffer, Cell[] cells, string ansi)
    {
        Buffer = buffer;
        _cells = cells;
        Ansi = ansi;
    }

    /// <summary>The buffer the frame was rendered from.</summary>
    public VirtualBuffer Buffer { get; }

    /// <summary>The escape stream the terminal renderer emitted.</summary>
    public string Ansi { get; }

    public int Width => Buffer.Width;

    public int Height => Buffer.Height;

    /// <summary>The cell the terminal shows at this position, as reconstructed from the escape stream.</summary>
    public Cell this[int x, int y] => _cells[y * Width + x];

    /// <summary>Renders a window at the given grid size and captures what a terminal would show.</summary>
    public static TerminalFrame Capture(TuiWindow window, int columns, int rows, SurfaceCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(window);

        window.Capabilities = capabilities;
        window.Measure(new Size(columns, rows));
        window.Arrange(new Rect(0, 0, columns, rows));

        var buffer = new VirtualBuffer(columns, rows);
        if (capabilities.SupportsGraphics)
            buffer.Graphics = new List<GraphicPlacement>();
        window.Render(buffer, 0, 0);

        return Capture(buffer);
    }

    public static TerminalFrame Capture(VirtualBuffer buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);

        var output = new StringWriter();
        // A fresh renderer starts with a fully damaged back-buffer, so the very first
        // frame emits every cell and the replay below sees the whole grid.
        new AnsiTrueColorRenderer(output).Render(buffer);

        var ansi = output.ToString();
        var cells = Replay(ansi, buffer.Width, buffer.Height);
        return new TerminalFrame(buffer, cells, ansi);
    }

    /// <summary>True when the terminal paints a glyph here rather than bare background.</summary>
    public bool HasGlyph(int x, int y)
    {
        char c = this[x, y].Character;
        return c != ' ' && c != '\0';
    }

    /// <summary>
    /// A copy of the frame with every glyph replaced by a space. Painting this yields the
    /// background layer on its own, which is what isolates glyph ink from cell fills.
    /// </summary>
    public VirtualBuffer BackgroundOnly()
    {
        var blanked = new VirtualBuffer(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                var cell = this[x, y];
                blanked.SetPixel(x, y, ' ', cell.Foreground, cell.Background);
            }
        }
        return blanked;
    }

    /// <summary>The grid as text, for assertion failure messages.</summary>
    public string ToText()
    {
        var text = new StringBuilder((Width + 1) * Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
                text.Append(this[x, y].Character);
            text.Append('\n');
        }
        return text.ToString();
    }

    /// <summary>
    /// The glyph a terminal actually prints for a buffer character. Control characters
    /// would derail the escape stream, so the renderer substitutes a space for them.
    /// </summary>
    public static char DisplayCharacter(char c) => c < 0x20 ? ' ' : c;

    private static Cell[] Replay(string ansi, int width, int height)
    {
        var cells = new Cell[width * height];
        var painted = new bool[width * height];

        // The renderer only emits an SGR sequence when the color differs from what it
        // last wrote, so the replay has to carry the same running state.
        var foreground = TuiColor.FromArgb(0u);
        var background = TuiColor.FromArgb(0u);
        int x = 0, y = 0;

        for (int i = 0; i < ansi.Length; i++)
        {
            if (ansi[i] != '\x1b')
            {
                if ((uint)x < (uint)width && (uint)y < (uint)height)
                {
                    cells[y * width + x] = new Cell(ansi[i], foreground, background);
                    painted[y * width + x] = true;
                }
                x++;
                continue;
            }

            if (i + 1 >= ansi.Length || ansi[i + 1] != '[')
                throw new FormatException($"Expected a CSI introducer at offset {i} of the escape stream.");

            int end = i + 2;
            while (end < ansi.Length && (ansi[end] < '@' || ansi[end] > '~'))
                end++;
            if (end >= ansi.Length)
                throw new FormatException($"Unterminated CSI sequence at offset {i} of the escape stream.");

            var parameters = ansi.AsSpan(i + 2, end - i - 2);
            switch (ansi[end])
            {
                case 'H':
                    (y, x) = ParseCursor(parameters);
                    break;
                case 'm':
                    ApplySelectGraphicRendition(parameters, ref foreground, ref background);
                    break;
            }

            i = end;
        }

        for (int index = 0; index < painted.Length; index++)
        {
            if (!painted[index])
                throw new InvalidOperationException(
                    $"The terminal renderer never emitted cell ({index % width}, {index / width}); the frame is not fully described by its escape stream.");
        }

        return cells;
    }

    private static (int Row, int Column) ParseCursor(ReadOnlySpan<char> parameters)
    {
        int separator = parameters.IndexOf(';');
        int row = ParseParameter(separator < 0 ? parameters : parameters[..separator], 1);
        int column = ParseParameter(separator < 0 ? default : parameters[(separator + 1)..], 1);
        return (row - 1, column - 1);
    }

    private static void ApplySelectGraphicRendition(ReadOnlySpan<char> parameters, ref TuiColor foreground, ref TuiColor background)
    {
        Span<int> values = stackalloc int[16];
        int count = 0;
        foreach (var range in parameters.Split(';'))
        {
            if (count == values.Length)
                break;
            values[count++] = ParseParameter(parameters[range], 0);
        }

        for (int i = 0; i < count; i++)
        {
            switch (values[i])
            {
                case 0:
                    foreground = TuiColor.FromArgb(0u);
                    background = TuiColor.FromArgb(0u);
                    break;
                case 38 when i + 4 < count && values[i + 1] == 2:
                    foreground = TuiColor.FromRgb((byte)values[i + 2], (byte)values[i + 3], (byte)values[i + 4]);
                    i += 4;
                    break;
                case 48 when i + 4 < count && values[i + 1] == 2:
                    background = TuiColor.FromRgb((byte)values[i + 2], (byte)values[i + 3], (byte)values[i + 4]);
                    i += 4;
                    break;
            }
        }
    }

    private static int ParseParameter(ReadOnlySpan<char> text, int fallback) =>
        text.IsEmpty ? fallback : int.Parse(text);
}
