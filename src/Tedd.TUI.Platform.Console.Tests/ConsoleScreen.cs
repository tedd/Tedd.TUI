namespace Tedd.TUI.Platform.Console.Tests;

/// <summary>
/// A 16-colour console model that replays the operations a <see cref="RecordingConsole"/>
/// captured: cursor moves, colour changes and writes that advance the cursor. It is the
/// oracle for "the renderer sent exactly what changed": apply every frame's operations to
/// the same instance, in order; after each frame the grid must equal that frame (quantized
/// to <see cref="ConsoleColor"/>), and after a change <see cref="PrintedChars"/> (reset
/// between frames with <see cref="ResetCounters"/>) must equal the number of cells that
/// differ. Like a real console, the instance keeps its cursor and colour state between frames.
/// </summary>
internal sealed class ConsoleScreen
{
    private readonly char[] _chars;
    private readonly ConsoleColor?[] _fg;
    private readonly ConsoleColor?[] _bg;
    private int _x;
    private int _y;

    // System.Console's colours after ResetColor. The renderer must set both colours
    // explicitly before it writes; a write in the reset state shows up as a mismatch.
    private ConsoleColor _currentFg = ConsoleColor.Gray;
    private ConsoleColor _currentBg = ConsoleColor.Black;

    public int Width { get; }
    public int Height { get; }

    /// <summary>Number of characters written by <see cref="Apply"/> since the last <see cref="ResetCounters"/>.</summary>
    public int PrintedChars { get; private set; }

    /// <summary>Rows that received at least one written character since the last <see cref="ResetCounters"/>.</summary>
    public SortedSet<int> TouchedRows { get; } = new();

    /// <summary>A console whose content is unknown, as it is before the first frame.</summary>
    public ConsoleScreen(int width, int height)
    {
        Width = width;
        Height = height;
        _chars = new char[width * height];
        _fg = new ConsoleColor?[width * height];
        _bg = new ConsoleColor?[width * height];
    }

    /// <summary>
    /// Zeroes <see cref="PrintedChars"/> and <see cref="TouchedRows"/> before the next frame's
    /// operations are applied. The grid, cursor and colour state are kept.
    /// </summary>
    public void ResetCounters()
    {
        PrintedChars = 0;
        TouchedRows.Clear();
    }

    public void Apply(IEnumerable<ConsoleOp> ops)
    {
        foreach (var op in ops)
        {
            switch (op)
            {
                case CursorOp cursor:
                    _x = cursor.Left;
                    _y = cursor.Top;
                    break;
                case ForegroundOp fg:
                    _currentFg = fg.Color;
                    break;
                case BackgroundOp bg:
                    _currentBg = bg.Color;
                    break;
                case ResetColorOp:
                    _currentFg = ConsoleColor.Gray;
                    _currentBg = ConsoleColor.Black;
                    break;
                case WriteOp write:
                    foreach (char c in write.Text) Print(c);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(ops), op, "Unknown console operation.");
            }
        }
    }

    /// <summary>Asserts that every cell shows <paramref name="expected"/>'s glyph and 16-colour-quantized colours.</summary>
    public void AssertMatches(VirtualBuffer expected)
    {
        Assert.Equal(expected.Width, Width);
        Assert.Equal(expected.Height, Height);

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                var want = expected.GetPixel(x, y);
                var wantFg = want.Foreground.ToNearestConsoleColor();
                var wantBg = want.Background.ToNearestConsoleColor();
                int i = y * Width + x;

                if (_chars[i] != want.Character || _fg[i] != wantFg || _bg[i] != wantBg)
                {
                    Assert.Fail(
                        $"Cell ({x},{y}) should show '{want.Character}' {wantFg}/{wantBg} but the replayed operations " +
                        $"left '{_chars[i]}' {_fg[i]?.ToString() ?? "unset"}/{_bg[i]?.ToString() ?? "unset"}.");
                }
            }
        }
    }

    private void Print(char c)
    {
        if (_x < 0 || _x >= Width || _y < 0 || _y >= Height)
            throw new InvalidOperationException($"'{c}' was written outside the {Width}x{Height} console at ({_x},{_y}); the renderer relied on autowrap.");

        int i = _y * Width + _x;
        _chars[i] = c;
        _fg[i] = _currentFg;
        _bg[i] = _currentBg;
        TouchedRows.Add(_y);
        PrintedChars++;
        _x++;
    }
}
