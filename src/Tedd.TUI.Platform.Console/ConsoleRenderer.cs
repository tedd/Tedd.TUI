using System;
using System.Text;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Tedd.TUI;

namespace Tedd.TUI.Platform.Console;

public class ConsoleRenderer : IRenderer
{
    private readonly IConsole _console;
    private int _width;
    private int _height;

    // Double buffering state
    private Cell[]? _backBuffer;
    private int _backBufferWidth;
    private int _backBufferHeight;

    // Cursor tracking
    private int _consoleCursorX = -1;
    private int _consoleCursorY = -1;

    // Console color state tracking to minimize API calls
    private int _consoleCurrentFg = -1;
    private int _consoleCurrentBg = -1;

    // Rendering optimization
    private char[] _charBuffer = new char[1024];
    private int _charBufferPos = 0;

    public ConsoleRenderer() : this(new SystemConsoleWrapper())
    {
    }

    public ConsoleRenderer(IConsole console)
    {
        _console = console;
        _width = _console.WindowWidth;
        _height = _console.WindowHeight;
        _console.CursorVisible = false;
        _console.OutputEncoding = Encoding.UTF8;
    }

    /// <summary>
    /// Renders the virtual buffer to the console using double-buffering optimization.
    /// Time Complexity: O(W * H) - Iterates over every cell in the buffer.
    /// Space Complexity: O(W * H) - Maintains a backbuffer of the same size.
    /// </summary>
    public void Render(VirtualBuffer buffer)
    {
        // Check buffer dimensions
        int bufW = Math.Min(buffer.Width, Math.Min(_console.WindowWidth, _console.BufferWidth));
        int bufH = Math.Min(buffer.Height, Math.Min(_console.WindowHeight, _console.BufferHeight));

        // Reallocate backbuffer if needed
        if (_backBuffer == null || _backBufferWidth != bufW || _backBufferHeight != bufH)
        {
            _backBufferWidth = bufW;
            _backBufferHeight = bufH;
            _backBuffer = new Cell[bufW * bufH];
            // Initialize with cells whose packed color is guaranteed not to match any TuiColor
            // produced by user code (alpha=0 but R/G/B != 0). Forces a full redraw on first frame.
            var sentinel = TuiColor.FromArgb(0x00010203u);
            Array.Fill(_backBuffer, new Cell('\0', sentinel, sentinel));

            // Invalidate cursor tracking on resize/reset
            _consoleCursorX = -1;
            _consoleCursorY = -1;

            // Resize char buffer if it's too small for a full row (unlikely but safe)
            if (_charBuffer.Length < bufW)
            {
                _charBuffer = new char[Math.Max(1024, bufW)];
            }
        }

        // Reset color state tracking at start of frame as we don't know external state
        // (or we reset it at end of last frame)
        _consoleCurrentFg = -1;
        _consoleCurrentBg = -1;

        int lastFg = -1;
        int lastBg = -1;

        // Start of the pending write chunk
        int pendingX = -1;
        int pendingY = -1;

        ref Cell bufferRef = ref MemoryMarshal.GetReference(buffer.Cells);
        ref Cell backBufferRef = ref MemoryMarshal.GetArrayDataReference(_backBuffer);

        int bufferWidth = buffer.Width;

        for (int y = 0; y < bufH; y++)
        {
            int rowOffset = y * bufW;
            int sourceRowOffset = y * bufferWidth;

            // Set after a character the console does not print one column wide; see below.
            bool forceNext = false;

            for (int x = 0; x < bufW; x++)
            {
                int idx = rowOffset + x;

                ref Cell newCell = ref Unsafe.Add(ref bufferRef, sourceRowOffset + x);
                ref Cell backCell = ref Unsafe.Add(ref backBufferRef, idx);

                // Inline same-cell comparison: a single packed uint equality per channel.
                bool unchanged =
                    !forceNext &&
                    newCell.Character == backCell.Character &&
                    newCell.Foreground.Packed == backCell.Foreground.Packed &&
                    newCell.Background.Packed == backCell.Background.Packed;
                forceNext = false;

                // The high half of a surrogate pair is re-sent whenever its low half changed:
                // the console can only decode the character from both halves together.
                if (unchanged && char.IsHighSurrogate(newCell.Character) && x + 1 < bufW &&
                    Unsafe.Add(ref bufferRef, sourceRowOffset + x + 1) != Unsafe.Add(ref backBufferRef, idx + 1))
                {
                    unchanged = false;
                }

                if (unchanged)
                {
                    // If we were accumulating a chunk, flush it now because we hit a gap (unchanged cell)
                    if (_charBufferPos > 0)
                    {
                        FlushBuffer(pendingX, pendingY, lastFg, lastBg);
                    }
                    continue;
                }

                // Update backbuffer
                backCell = newCell;

                // Quantize to the legacy 16-color palette for the System.Console output API.
                // Truecolor terminals are handled by the dedicated platform renderers; this
                // path remains the safe lowest-common-denominator fallback.
                int newFg = (int)newCell.Foreground.ToNearestConsoleColor();
                int newBg = (int)newCell.Background.ToNearestConsoleColor();
                bool colorChanged = newFg != lastFg || newBg != lastBg;

                if (_charBufferPos > 0)
                {
                    // We have a pending chunk.
                    if (colorChanged)
                    {
                        // Flush current chunk
                        FlushBuffer(pendingX, pendingY, lastFg, lastBg);

                        // Start new chunk
                        pendingX = x;
                        pendingY = y;
                        lastFg = newFg;
                        lastBg = newBg;

                        AppendChar(newCell.Character);
                    }
                    else
                    {
                        // Append to current chunk
                        AppendChar(newCell.Character);
                    }
                }
                else
                {
                    // Start new pending chunk
                    pendingX = x;
                    pendingY = y;
                    lastFg = newFg;
                    lastBg = newBg;

                    AppendChar(newCell.Character);
                }

                char glyph = CellGlyph.ToPrintable(newCell.Character);

                // Both halves of a surrogate pair (most emoji) go into the same write.
                bool pair = false;
                if (char.IsHighSurrogate(glyph) && x + 1 < bufW)
                {
                    ref Cell lowCell = ref Unsafe.Add(ref bufferRef, sourceRowOffset + x + 1);
                    if (char.IsLowSurrogate(lowCell.Character))
                    {
                        pair = true;
                        AppendChar(lowCell.Character);
                        Unsafe.Add(ref backBufferRef, idx + 1) = lowCell;
                        x++;
                    }
                }

                // A character the console does not print one column wide (a CJK ideograph, an
                // emoji, a combining mark) leaves its cursor off the next cell. Write what is
                // pending and position the next chunk explicitly, forcing the next cell out even
                // if unchanged, so the rest of the row -- a frame, a container's scrollbar --
                // stays in its own columns. AnsiTrueColorRenderer explains the failure in full.
                if (!CellGlyph.IsSingleColumn(glyph))
                {
                    FlushBuffer(pendingX, pendingY, lastFg, lastBg);
                    _consoleCursorX = -1;
                    // A pair already covers both of its cells; only a lone wide character can
                    // have spilled onto the next one.
                    forceNext = !pair;
                }
            }

            // End of line flush
            if (_charBufferPos > 0)
            {
                FlushBuffer(pendingX, pendingY, lastFg, lastBg);
            }
        }

        _console.ResetColor();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AppendChar(char c)
    {
        if (_charBufferPos >= _charBuffer.Length)
        {
            var newBuffer = new char[_charBuffer.Length * 2];
            _charBuffer.CopyTo(newBuffer, 0);
            _charBuffer = newBuffer;
        }
        // A control character would move the console's cursor (a tab to the next tab stop) and
        // drag the rest of the row with it; it is written as the blank the cell stands for.
        _charBuffer[_charBufferPos++] = CellGlyph.ToPrintable(c);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void FlushBuffer(int startX, int startY, int fg, int bg)
    {
        if (_charBufferPos == 0) return;

        // Optimization: Only move cursor if not already there
        if (_consoleCursorX != startX || _consoleCursorY != startY)
        {
            try
            {
                _console.SetCursorPosition(startX, startY);
                _consoleCursorX = startX;
                _consoleCursorY = startY;
            }
            catch (ArgumentOutOfRangeException)
            {
                _charBufferPos = 0;
                return;
            }
        }

        // Apply colors only if changed from current console state
        if (fg != -1 && fg != _consoleCurrentFg)
        {
            _console.ForegroundColor = (ConsoleColor)fg;
            _consoleCurrentFg = fg;
        }

        if (bg != -1 && bg != _consoleCurrentBg)
        {
            _console.BackgroundColor = (ConsoleColor)bg;
            _consoleCurrentBg = bg;
        }

        _console.Write(new ReadOnlySpan<char>(_charBuffer, 0, _charBufferPos));

        // Update tracked cursor position
        _consoleCursorX += _charBufferPos;
        // _consoleCursorY stays same assuming no wrap/newline

        _charBufferPos = 0;
    }
}
