using System.Text;

namespace Tedd.TUI.Archive.Tests.TestInfrastructure;

/// <summary>
/// An <see cref="IConsole"/> that records every operation a renderer performs, in call order, and
/// simulates the character/colour screen those operations produce. Parity tests compare either the
/// operation log (implementations that must emit the same commands) or the screen (implementations
/// that intentionally emit different commands but must draw the same picture).
/// </summary>
internal sealed class RecordingConsole : IConsole
{
    public const int ScreenWidth = 256;
    public const int ScreenHeight = 128;

    private readonly char[] _chars = new char[ScreenWidth * ScreenHeight];
    private readonly ConsoleColor[] _fg = new ConsoleColor[ScreenWidth * ScreenHeight];
    private readonly ConsoleColor[] _bg = new ConsoleColor[ScreenWidth * ScreenHeight];
    private int _cursorX;
    private int _cursorY;
    private ConsoleColor _currentFg = ConsoleColor.Gray;
    private ConsoleColor _currentBg = ConsoleColor.Black;

    public RecordingConsole(int width = 80, int height = 25)
    {
        Resize(width, height);
        Array.Fill(_chars, ' ');
        Array.Fill(_fg, ConsoleColor.Gray);
        Array.Fill(_bg, ConsoleColor.Black);
    }

    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public int BufferWidth { get; set; }
    public int BufferHeight { get; set; }
    public bool CursorVisible { get; set; }
    public Encoding OutputEncoding { get; set; } = Encoding.UTF8;

    /// <summary>Every operation since the last <see cref="ClearOperations"/>, in call order.</summary>
    public List<string> Operations { get; } = new();

    public void Resize(int width, int height)
    {
        WindowWidth = BufferWidth = width;
        WindowHeight = BufferHeight = height;
    }

    public void ClearOperations() => Operations.Clear();

    public void SetCursorPosition(int left, int top)
    {
        // System.Console rejects positions outside the buffer; both renderers catch that.
        if (left < 0 || left >= BufferWidth) throw new ArgumentOutOfRangeException(nameof(left));
        if (top < 0 || top >= BufferHeight) throw new ArgumentOutOfRangeException(nameof(top));
        Operations.Add($"pos({left},{top})");
        _cursorX = left;
        _cursorY = top;
    }

    // The three write overloads are recorded as the same operation, so a renderer that hands over
    // a string and one that hands over a span are compared on the written text only.
    public void Write(string value)
    {
        Operations.Add("write(" + ParityAssert.Quote(value) + ")");
        Paint(value);
    }

    public void Write(char value) => Write(value.ToString());

    public void Write(ReadOnlySpan<char> value) => Write(value.ToString());

    public ConsoleColor ForegroundColor
    {
        set { Operations.Add("fg(" + value + ")"); _currentFg = value; }
    }

    public ConsoleColor BackgroundColor
    {
        set { Operations.Add("bg(" + value + ")"); _currentBg = value; }
    }

    public void ResetColor()
    {
        Operations.Add("reset");
        _currentFg = ConsoleColor.Gray;
        _currentBg = ConsoleColor.Black;
    }

    public char CharAt(int x, int y) => _chars[y * ScreenWidth + x];
    public ConsoleColor ForegroundAt(int x, int y) => _fg[y * ScreenWidth + x];
    public ConsoleColor BackgroundAt(int x, int y) => _bg[y * ScreenWidth + x];

    /// <summary>One string per screen row: the glyphs followed by the colour pair of every cell.</summary>
    public string[] Screen(int width, int height)
    {
        var rows = new string[height];
        var sb = new StringBuilder();
        for (int y = 0; y < height; y++)
        {
            sb.Clear();
            for (int x = 0; x < width; x++) sb.Append(_chars[y * ScreenWidth + x]);
            sb.Append(" |");
            for (int x = 0; x < width; x++)
            {
                int idx = y * ScreenWidth + x;
                sb.Append(' ').Append((int)_fg[idx]).Append('/').Append((int)_bg[idx]);
            }
            rows[y] = sb.ToString();
        }
        return rows;
    }

    private void Paint(string text)
    {
        foreach (char c in text)
        {
            if (_cursorX >= BufferWidth)
            {
                // A real console wraps to the next line when a write runs past the right edge.
                _cursorX = 0;
                _cursorY++;
            }

            if (_cursorX < ScreenWidth && _cursorY < ScreenHeight)
            {
                int idx = _cursorY * ScreenWidth + _cursorX;
                _chars[idx] = c;
                _fg[idx] = _currentFg;
                _bg[idx] = _currentBg;
            }

            _cursorX++;
        }
    }
}
