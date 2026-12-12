using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Tedd.TUI.Media;

/// <summary>
/// A single character cell in the rendering grid. Stores the glyph plus a 32-bit RGBA
/// foreground and background <see cref="TuiColor"/>. Backwards-compatible
/// <see cref="ConsoleColor"/> overloads convert implicitly via <see cref="TuiColor"/>.
/// </summary>
public struct Cell : IEquatable<Cell>
{
    public char Character;
    public TuiColor Foreground;
    public TuiColor Background;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Cell(char character, TuiColor foreground, TuiColor background)
    {
        Character = character;
        Foreground = foreground;
        Background = background;
    }

    /// <summary>
    /// Convenience constructor preserving the original <see cref="ConsoleColor"/>
    /// signature so callers that haven't migrated yet keep compiling.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Cell(char character, ConsoleColor foreground, ConsoleColor background)
        : this(character, TuiColor.FromConsole(foreground), TuiColor.FromConsole(background))
    {
    }

    /// <summary>
    /// Returns true when both cells are visually identical. Compares the glyph and the
    /// packed color words directly rather than enum-by-enum so the diff loop costs the
    /// same as the old <see cref="ConsoleColor"/> path.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(Cell other) =>
        Character == other.Character &&
        Foreground.Packed == other.Foreground.Packed &&
        Background.Packed == other.Background.Packed;

    public override bool Equals(object? obj) => obj is Cell c && Equals(c);
    public override int GetHashCode() => HashCode.Combine(Character, Foreground.Packed, Background.Packed);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(Cell a, Cell b) => a.Equals(b);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(Cell a, Cell b) => !a.Equals(b);
}

// Intent: Optimize VirtualBuffer using linear arrays and Span for better runtime performance
// Why:
// - Removing multidimensional arrays eliminates consecutive bounds checking overhead.
// - Flattening array layout maps efficiently to memory for predictable access.
// - Inlining hot paths like SetPixel/GetPixel removes call frame overhead during rendering.
// - Caching the current clip rectangle avoids Stack<T>.TryPeek overhead on every pixel set.
// Constraints/Invariants:
// - Buffer bounds logic `y * Width + x` must strictly constrain array indices correctly.
// - _currentClip must always represent the top of the clip stack, or the full buffer if stack is empty.
// Failure modes:
// - UI tearing or IndexOutOfRangeException if x/y bound validations fail.
// Verification:
// - Verify screen draw remains fully correct visibly while performance profiler shows less overhead in TUI layout phase.
public class VirtualBuffer
{
    private static void FillCells(Span<Cell> cells, Cell cell)
    {
        if (!Vector256.IsHardwareAccelerated || !BitConverter.IsLittleEndian ||
            Unsafe.SizeOf<Cell>() != 12 || cells.Length < 8)
        {
            cells.Fill(cell);
            return;
        }

        // A cell occupies three words (padded glyph, foreground, background).
        // Three consecutive vectors repeat the pattern exactly eight times.
        uint c = cell.Character, f = cell.Foreground.Packed, b = cell.Background.Packed;
        var a = Vector128.Create(c, f, b, c);
        var middle = Vector128.Create(f, b, c, f);
        var end = Vector128.Create(b, c, f, b);
        var first = Vector256.Create(a, middle);
        var second = Vector256.Create(end, a);
        var third = Vector256.Create(middle, end);

        ref uint start = ref Unsafe.As<Cell, uint>(ref MemoryMarshal.GetReference(cells));
        nuint last = (nuint)(cells.Length - 8) * 3;
        nuint offset = 0;
        while (true)
        {
            first.StoreUnsafe(ref start, offset);
            second.StoreUnsafe(ref start, offset + 8);
            third.StoreUnsafe(ref start, offset + 16);
            if (offset == last) break;

            // The final group may overlap earlier cells, always on a cell boundary.
            offset = Math.Min(offset + 24, last);
        }
    }

    private readonly Cell[] _buffer;
    public int Width { get; }
    public int Height { get; }

    // Direct access to buffer for optimized rendering
    public ReadOnlySpan<Cell> Cells => _buffer;

    /// <summary>
    /// Optional bitmap-graphic overlay channel. When non-null, the surface hosting this buffer
    /// supports compositing bitmaps over the character grid; graphics-aware controls (e.g.
    /// <see cref="Tedd.TUI.Markdown.Image"/>) append <see cref="GraphicPlacement"/> entries here
    /// during render, and the surface renderer draws them after the text cells. When null the
    /// surface is text-only and controls fall back to character-based rendering.
    /// </summary>
    public IList<GraphicPlacement>? Graphics { get; set; }

    /// <summary>
    /// Optional pre-rendered scroll region channel. When non-null, the surface hosting this
    /// buffer can position and clip sub-regions independently, so
    /// <see cref="Tedd.TUI.Controls.ScrollViewer"/> and its derivatives render their content
    /// at full extent into a <see cref="ScrollPane"/> appended here instead of clipping it to
    /// the viewport. When null the surface is flat and controls take the ordinary
    /// <see cref="PushClip"/> path — which is what every terminal and canvas host does.
    /// </summary>
    public IList<ScrollPane>? ScrollPanes { get; set; }

    private Stack<Rect> _clipStack = new Stack<Rect>();
    private Rect _currentClip;
    private bool _isClipped;

    public VirtualBuffer(int width, int height)
    {
        Width = width;
        Height = height;
        _buffer = new Cell[width * height];
        Clear();
    }

    // Intent: make the clip stack apply to bitmaps, not just to text cells.
    // Why:
    // - SetPixel and friends reject writes outside the clip, but graphics placements used to be
    //   appended straight to the list, so an image inside a ScrollViewer was drawn at its
    //   absolute position no matter where the viewport was. Scrolling one out of view left it
    //   painted over whatever surrounded the viewport, scrollbars included.
    // Constraints/Invariants:
    // - The placement keeps its full rectangle; only ClipChar* narrows. A surface that ignores
    //   the clip fields therefore behaves exactly as it did before, and one that honours them
    //   crops rather than squashes, so the bitmap keeps its aspect ratio.
    // - _currentClip is the whole buffer when nothing is pushed, so this also stops a placement
    //   spilling past the surface edge.
    // Failure modes:
    // - A surface that reads ClipChar* without checking IsClipped would crop everything to
    //   (0,0,0,0), since those fields are only populated when the clip actually cuts.
    // Verification: src/Tedd.TUI.Tests/GraphicClippingTests.cs
    /// <summary>
    /// Adds a bitmap placement, clipped to the active clip rectangle. Placements entirely
    /// outside it are dropped; partly visible ones are marked
    /// <see cref="GraphicPlacement.IsClipped"/> with the visible region.
    /// </summary>
    /// <returns>True when the placement was added, false when it was invisible or the surface has no graphics channel.</returns>
    public bool AddGraphic(GraphicPlacement placement)
    {
        var graphics = Graphics;
        if (graphics == null) return false;
        if (placement.CharWidth <= 0 || placement.CharHeight <= 0) return false;

        int left = Math.Max(placement.CharX, _currentClip.X);
        int top = Math.Max(placement.CharY, _currentClip.Y);
        int right = Math.Min(placement.CharX + placement.CharWidth, _currentClip.X + _currentClip.Width);
        int bottom = Math.Min(placement.CharY + placement.CharHeight, _currentClip.Y + _currentClip.Height);

        if (right <= left || bottom <= top)
            return false; // Entirely outside the viewport: nothing to draw.

        if (left != placement.CharX || top != placement.CharY
            || right != placement.CharX + placement.CharWidth
            || bottom != placement.CharY + placement.CharHeight)
        {
            placement.IsClipped = true;
            placement.ClipCharX = left;
            placement.ClipCharY = top;
            placement.ClipCharWidth = right - left;
            placement.ClipCharHeight = bottom - top;
        }

        graphics.Add(placement);
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PushClip(Rect clip)
    {
        if (_clipStack.Count > 0)
        {
            // Intersect new clip with current clip
            int x = Math.Max(_currentClip.X, clip.X);
            int y = Math.Max(_currentClip.Y, clip.Y);
            int r = Math.Min(_currentClip.X + _currentClip.Width, clip.X + clip.Width);
            int b = Math.Min(_currentClip.Y + _currentClip.Height, clip.Y + clip.Height);

            var newClip = new Rect(x, y, Math.Max(0, r - x), Math.Max(0, b - y));
            _clipStack.Push(newClip);
            _currentClip = newClip;
        }
        else
        {
            _clipStack.Push(clip);
            _currentClip = clip;
        }
        _isClipped = true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void PopClip()
    {
        if (_clipStack.Count > 0)
        {
            _clipStack.Pop();
            if (_clipStack.Count > 0)
            {
                _currentClip = _clipStack.Peek();
                _isClipped = true;
            }
            else
            {
                _currentClip = new Rect(0, 0, Width, Height);
                _isClipped = false;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Rect GetClip()
    {
        return _currentClip;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Clear()
    {
        _clipStack.Clear();
        _currentClip = new Rect(0, 0, Width, Height);
        _isClipped = false;
        FillCells(_buffer, new Cell(' ', TuiColor.White, TuiColor.Black));
    }

    /// <summary>
    /// Clears the buffer to the given background color. Useful for layer buffers that
    /// want a fully transparent default so blank cells don't paint over lower layers.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Clear(TuiColor background)
    {
        _clipStack.Clear();
        _currentClip = new Rect(0, 0, Width, Height);
        _isClipped = false;
        FillCells(_buffer, new Cell(' ', background.IsTransparent ? TuiColor.Transparent : TuiColor.White, background));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetPixel(int x, int y, char c, TuiColor fg, TuiColor bg)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            return;
        }

        // Optimization: Check _isClipped first to skip bounds check if no clip is active
        if (_isClipped)
        {
            if (x < _currentClip.X || x >= _currentClip.X + _currentClip.Width || y < _currentClip.Y || y >= _currentClip.Y + _currentClip.Height)
            {
                return;
            }
        }

        _buffer[y * Width + x] = new Cell(c, fg, bg);
    }

    // ConsoleColor compatibility trampoline.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetPixel(int x, int y, char c, ConsoleColor fg, ConsoleColor bg) =>
        SetPixel(x, y, c, TuiColor.FromConsole(fg), TuiColor.FromConsole(bg));

    /// <summary>
    /// Alpha-aware pixel write: composes (fg, bg) over the existing cell using
    /// Porter-Duff "over". When either incoming channel is opaque the corresponding
    /// channel is written verbatim; when the glyph is a space the original glyph stays.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void BlendPixel(int x, int y, char c, TuiColor fg, TuiColor bg)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height) return;
        if (_isClipped)
        {
            if (x < _currentClip.X || x >= _currentClip.X + _currentClip.Width || y < _currentClip.Y || y >= _currentClip.Y + _currentClip.Height) return;
        }

        int idx = y * Width + x;
        ref Cell dst = ref _buffer[idx];

        TuiColor newBg = bg.IsOpaque ? bg : bg.Blend(dst.Background);
        TuiColor newFg;
        char newChar;

        // Bug: Underlying characters bleed through menu items and overlay borders when spaces are rendered with an opaque background.
        // Root cause: BlendPixel treats space (' ') and null ('\0') as "background only" paints, preserving the destination cell character even if the source background color is completely opaque.
        // Fix: Only treat space/null as background-only paints when the background is semi-transparent or transparent (not opaque).
        // Regression: Addressed by verifying that space characters drawn with opaque backgrounds overwrite the underlying characters.
        if ((c == ' ' || c == '\0') && !bg.IsOpaque)
        {
            // Pure background paint: keep the existing glyph and tint the foreground.
            newChar = dst.Character;
            newFg = fg.IsTransparent ? dst.Foreground : fg.Blend(dst.Foreground);
        }
        else
        {
            newChar = c;
            // The new glyph is rendered against the freshly composited background.
            newFg = fg.IsOpaque ? fg : fg.Blend(newBg);
        }

        dst.Character = newChar;
        dst.Foreground = newFg;
        dst.Background = newBg;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Cell GetPixel(int x, int y)
    {
        if ((uint)x < (uint)Width && (uint)y < (uint)Height)
        {
            return _buffer[y * Width + x];
        }
        return new Cell(' ', TuiColor.White, TuiColor.Black);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DrawString(int x, int y, string text, TuiColor fg, TuiColor bg) =>
        DrawString(x, y, text.AsSpan(), fg, bg);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DrawString(int x, int y, string text, ConsoleColor fg, ConsoleColor bg) =>
        DrawString(x, y, text.AsSpan(), TuiColor.FromConsole(fg), TuiColor.FromConsole(bg));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DrawString(int x, int y, ReadOnlySpan<char> text, ConsoleColor fg, ConsoleColor bg) =>
        DrawString(x, y, text, TuiColor.FromConsole(fg), TuiColor.FromConsole(bg));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DrawString(int x, int y, ReadOnlySpan<char> text, TuiColor fg, TuiColor bg)
    {
        if ((uint)y >= (uint)Height) return;

        int startX = x;
        int endX = x + text.Length;

        if (_isClipped)
        {
            if (y < _currentClip.Y || y >= _currentClip.Y + _currentClip.Height) return;

            // The clip's own left edge can sit left of column 0 (a clip rect that extends past the
            // buffer). Clamping only to _currentClip.X then leaves startX negative, which lands the
            // write in the tail of the previous row (or, on row 0, outside the array). Clamp to
            // whichever edge is more restrictive, exactly like the unclipped branch below.
            int clipLeft = Math.Max(_currentClip.X, 0);
            if (startX < clipLeft)
            {
                int diff = clipLeft - startX;
                if (diff >= text.Length) return;
                text = text.Slice(diff);
                startX = clipLeft;
            }

            int clipRight = _currentClip.X + _currentClip.Width;
            if (endX > clipRight)
            {
                int visibleLen = clipRight - startX;
                if (visibleLen <= 0) return;
                if (visibleLen < text.Length)
                    text = text.Slice(0, visibleLen);
            }
        }
        else if (startX < 0)
        {
            int diff = -startX;
            if (diff >= text.Length) return;
            text = text.Slice(diff);
            startX = 0;
        }

        if (startX + text.Length > Width)
        {
            int visibleLen = Width - startX;
            if (visibleLen <= 0) return;
            if (visibleLen < text.Length)
                text = text.Slice(0, visibleLen);
        }

        int bufferIdx = y * Width + startX;
        for (int i = 0; i < text.Length; i++)
        {
            _buffer[bufferIdx + i] = new Cell(text[i], fg, bg);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DrawHLine(int x, int y, int length, char c, TuiColor fg, TuiColor bg)
    {
        if ((uint)y >= (uint)Height) return;

        int startX = x;
        int endX = x + length;

        if (_isClipped)
        {
            if (y < _currentClip.Y || y >= _currentClip.Y + _currentClip.Height) return;
            startX = Math.Max(startX, _currentClip.X);
            endX = Math.Min(endX, _currentClip.X + _currentClip.Width);
        }

        startX = Math.Max(startX, 0);
        endX = Math.Min(endX, Width);

        if (endX <= startX) return;

        int len = endX - startX;
        int bufferIdx = y * Width + startX;

        _buffer.AsSpan(bufferIdx, len).Fill(new Cell(c, fg, bg));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DrawHLine(int x, int y, int length, char c, ConsoleColor fg, ConsoleColor bg) =>
        DrawHLine(x, y, length, c, TuiColor.FromConsole(fg), TuiColor.FromConsole(bg));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DrawVLine(int x, int y, int length, char c, TuiColor fg, TuiColor bg)
    {
        if ((uint)x >= (uint)Width) return;

        int startY = y;
        int endY = y + length;

        if (_isClipped)
        {
            if (x < _currentClip.X || x >= _currentClip.X + _currentClip.Width) return;
            startY = Math.Max(startY, _currentClip.Y);
            endY = Math.Min(endY, _currentClip.Y + _currentClip.Height);
        }

        startY = Math.Max(startY, 0);
        endY = Math.Min(endY, Height);

        if (endY <= startY) return;

        var cell = new Cell(c, fg, bg);
        int stride = Width;
        int bufferIdx = startY * stride + x;

        for (int i = startY; i < endY; i++)
        {
            _buffer[bufferIdx] = cell;
            bufferIdx += stride;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void DrawVLine(int x, int y, int length, char c, ConsoleColor fg, ConsoleColor bg) =>
        DrawVLine(x, y, length, c, TuiColor.FromConsole(fg), TuiColor.FromConsole(bg));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void FillRect(int x, int y, int width, int height, char c, TuiColor fg, TuiColor bg)
    {
        int startX = x;
        int startY = y;
        int endX = x + width;
        int endY = y + height;

        if (_isClipped)
        {
            startX = Math.Max(startX, _currentClip.X);
            startY = Math.Max(startY, _currentClip.Y);
            endX = Math.Min(endX, _currentClip.X + _currentClip.Width);
            endY = Math.Min(endY, _currentClip.Y + _currentClip.Height);
        }

        startX = Math.Max(startX, 0);
        startY = Math.Max(startY, 0);
        endX = Math.Min(endX, Width);
        endY = Math.Min(endY, Height);

        if (endX <= startX || endY <= startY) return;

        int rowWidth = endX - startX;
        var cell = new Cell(c, fg, bg);

        for (int row = startY; row < endY; row++)
        {
            int idx = row * Width + startX;
            FillCells(_buffer.AsSpan(idx, rowWidth), cell);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void FillRect(int x, int y, int width, int height, char c, ConsoleColor fg, ConsoleColor bg) =>
        FillRect(x, y, width, height, c, TuiColor.FromConsole(fg), TuiColor.FromConsole(bg));
}
