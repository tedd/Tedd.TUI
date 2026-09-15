// Shared terminal test infrastructure. Tedd.TUI.Platform.WindowsTerminal.Tests and
// Tedd.TUI.Platform.LinuxTerminal.Tests link this file (see their .csproj).
namespace Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

/// <summary>
/// A minimal VT terminal model: replays the byte stream <see cref="AnsiTrueColorRenderer"/>
/// produced onto a character grid, honouring CUP (<c>ESC[row;colH</c>) and the 24-bit SGR
/// colours (<c>ESC[38;2;r;g;bm</c> / <c>ESC[48;2;r;g;bm</c>). Image payloads (DCS, OSC, APC)
/// are skipped. Anything else in the stream is a failure, as is printing outside the grid.
/// </summary>
/// <remarks>
/// This is the oracle for "only what changed was sent". Apply every frame's stream to the
/// same instance, in order, the way a terminal would see them: after each frame the grid
/// must equal that frame, and after a change <see cref="PrintedChars"/> (reset between
/// frames with <see cref="ResetCounters"/>) must equal the number of cells that differ.
/// Like a real terminal, the instance keeps its cursor and colour state between frames.
/// </remarks>
internal sealed class AnsiScreen
{
    private const char Esc = '\e';
    private const string StringTerminator = "\e\\";

    private readonly Cell[] _cells;
    private int _x;
    private int _y;

    // The renderer assumes the terminal starts with both colours at packed value 0 and
    // only emits an SGR when a colour differs from what it last sent; mirror that here.
    private TuiColor _fg = TuiColor.FromArgb(0u);
    private TuiColor _bg = TuiColor.FromArgb(0u);

    public int Width { get; }
    public int Height { get; }

    /// <summary>Number of characters printed by <see cref="Apply"/> since the last <see cref="ResetCounters"/>.</summary>
    public int PrintedChars { get; private set; }

    /// <summary>Rows that received at least one printed character since the last <see cref="ResetCounters"/>.</summary>
    public SortedSet<int> TouchedRows { get; } = new();

    /// <summary>Cursor positions (0-based) at which a DCS/OSC/APC payload started, in order.</summary>
    public List<(int X, int Y)> PayloadAnchors { get; } = new();

    /// <summary>A screen whose content is unknown, as it is before the first frame.</summary>
    public AnsiScreen(int width, int height)
    {
        Width = width;
        Height = height;
        _cells = new Cell[width * height];
        var unknown = TuiColor.FromArgb(0x00010203u);
        Array.Fill(_cells, new Cell('\0', unknown, unknown));
    }

    public Cell this[int x, int y] => _cells[y * Width + x];

    /// <summary>
    /// Zeroes <see cref="PrintedChars"/>, <see cref="TouchedRows"/> and <see cref="PayloadAnchors"/>
    /// before the next frame's stream is applied. The grid, cursor and colour state are kept,
    /// exactly as a terminal keeps them between frames.
    /// </summary>
    public void ResetCounters()
    {
        PrintedChars = 0;
        TouchedRows.Clear();
        PayloadAnchors.Clear();
    }

    public void Apply(string stream)
    {
        int i = 0;
        while (i < stream.Length)
        {
            char c = stream[i];
            if (c == Esc)
            {
                if (i + 1 >= stream.Length) throw new FormatException($"Dangling ESC at offset {i}.");
                char kind = stream[i + 1];
                switch (kind)
                {
                    case '[':
                        i = ApplyCsi(stream, i + 2);
                        break;
                    case 'P': // DCS (Sixel)
                    case '_': // APC (Kitty)
                        PayloadAnchors.Add((_x, _y));
                        i = SkipUntilStringTerminator(stream, i + 2);
                        break;
                    case ']': // OSC (iTerm2 inline images, OSC 52)
                        PayloadAnchors.Add((_x, _y));
                        i = SkipOsc(stream, i + 2);
                        break;
                    default:
                        throw new FormatException($"Unsupported escape ESC '{kind}' at offset {i}.");
                }
                continue;
            }

            if (c < 0x20 || (c >= 0x7F && c <= 0x9F))
                throw new FormatException($"Raw control character 0x{(int)c:X2} at offset {i}; the renderer must never emit these.");

            Print(c);
            i++;
        }
    }

    /// <summary>Asserts that every cell shows <paramref name="expected"/>'s glyph and exact colours.</summary>
    public void AssertMatches(VirtualBuffer expected)
    {
        Assert.Equal(expected.Width, Width);
        Assert.Equal(expected.Height, Height);

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                var want = expected.GetPixel(x, y);
                var got = this[x, y];
                // The renderer prints control characters as spaces.
                char wantChar = CellGlyph.ToPrintable(want.Character);

                if (got.Character != wantChar || got.Foreground != want.Foreground || got.Background != want.Background)
                {
                    Assert.Fail(
                        $"Cell ({x},{y}) should show '{wantChar}' {want.Foreground}/{want.Background} " +
                        $"but the replayed stream left '{got.Character}' {got.Foreground}/{got.Background}.");
                }
            }
        }
    }

    private int ApplyCsi(string s, int i)
    {
        int start = i;
        while (i < s.Length && (s[i] < 0x40 || s[i] > 0x7E)) i++;
        if (i >= s.Length) throw new FormatException("Unterminated CSI sequence.");

        char final = s[i];
        string paramText = s.Substring(start, i - start);
        int[] p = paramText.Length == 0
            ? Array.Empty<int>()
            : paramText.Split(';').Select(int.Parse).ToArray();

        switch (final)
        {
            case 'H':
                _y = (p.Length > 0 ? p[0] : 1) - 1;
                _x = (p.Length > 1 ? p[1] : 1) - 1;
                break;
            case 'm':
                ApplySgr(p);
                break;
            default:
                throw new FormatException($"Unexpected CSI final byte '{final}' (parameters '{paramText}').");
        }

        return i + 1;
    }

    private void ApplySgr(int[] p)
    {
        int k = 0;
        while (k < p.Length)
        {
            if ((p[k] == 38 || p[k] == 48) && k + 4 < p.Length && p[k + 1] == 2)
            {
                var color = new TuiColor((byte)p[k + 2], (byte)p[k + 3], (byte)p[k + 4]);
                if (p[k] == 38) _fg = color; else _bg = color;
                k += 5;
            }
            else
            {
                throw new FormatException($"Unexpected SGR parameter {p[k]}; only 38;2 and 48;2 are expected.");
            }
        }
    }

    // Advances the cursor by the character's display width, as a terminal does: two columns for
    // a wide character, none for a combining mark (which joins the previous glyph).
    private void Print(char c)
    {
        int columns = TerminalColumns.Of(c);
        PrintedChars++;
        if (columns == 0)
            return;

        if (_x < 0 || _x + columns > Width || _y < 0 || _y >= Height)
            throw new InvalidOperationException($"'{c}' was printed outside the {Width}x{Height} screen at ({_x},{_y}).");

        Unpair(_x);
        if (columns == 2) Unpair(_x + 1);

        int i = _y * Width + _x;
        _cells[i] = new Cell(c, _fg, _bg);
        if (columns == 2) _cells[i + 1] = new Cell(TerminalColumns.WideTail, _fg, _bg);
        TouchedRows.Add(_y);
        _x += columns;
    }

    // Printing over either half of a wide character erases the whole character, as terminals do.
    private void Unpair(int x)
    {
        int i = _y * Width + x;
        if (_cells[i].Character == TerminalColumns.WideTail && x > 0)
            _cells[i - 1] = new Cell(' ', _cells[i - 1].Foreground, _cells[i - 1].Background);
        else if (x + 1 < Width && _cells[i + 1].Character == TerminalColumns.WideTail)
            _cells[i + 1] = new Cell(' ', _cells[i + 1].Foreground, _cells[i + 1].Background);
    }

    private static int SkipUntilStringTerminator(string s, int i)
    {
        int st = s.IndexOf(StringTerminator, i, StringComparison.Ordinal);
        if (st < 0) throw new FormatException("Unterminated DCS/APC payload.");
        return st + StringTerminator.Length;
    }

    private static int SkipOsc(string s, int i)
    {
        int bel = s.IndexOf('\a', i);
        int st = s.IndexOf(StringTerminator, i, StringComparison.Ordinal);
        if (bel < 0 && st < 0) throw new FormatException("Unterminated OSC payload.");
        if (bel >= 0 && (st < 0 || bel < st)) return bel + 1;
        return st + StringTerminator.Length;
    }
}
