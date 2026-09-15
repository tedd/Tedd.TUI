using System.Text;

namespace Tedd.TUI.Platform.Console.Tests;

/// <summary>One call the renderer made on the console. Records compare by value, so a whole frame can be asserted with <c>Assert.Equal</c>.</summary>
internal abstract record ConsoleOp;

internal sealed record WriteOp(string Text) : ConsoleOp;

internal sealed record CursorOp(int Left, int Top) : ConsoleOp;

internal sealed record ForegroundOp(ConsoleColor Color) : ConsoleOp;

internal sealed record BackgroundOp(ConsoleColor Color) : ConsoleOp;

internal sealed record ResetColorOp : ConsoleOp;

/// <summary>
/// An <see cref="IConsole"/> that records every write, cursor move and colour change in
/// call order, so a test can assert the exact sequence a frame produced.
/// </summary>
internal sealed class RecordingConsole : IConsole
{
    public RecordingConsole(int width = 80, int height = 25)
    {
        WindowWidth = BufferWidth = width;
        WindowHeight = BufferHeight = height;
    }

    public int WindowWidth { get; set; }
    public int WindowHeight { get; set; }
    public int BufferWidth { get; set; }
    public int BufferHeight { get; set; }

    public bool CursorVisible { get; set; } = true;
    public Encoding OutputEncoding { get; set; } = Encoding.Latin1;

    /// <summary>Every operation since construction or the last <see cref="Clear"/>, in order.</summary>
    public List<ConsoleOp> Ops { get; } = new();

    /// <summary>Just the text chunks, in order.</summary>
    public IReadOnlyList<string> Writes => Ops.OfType<WriteOp>().Select(w => w.Text).ToList();

    public void Clear() => Ops.Clear();

    public void SetCursorPosition(int left, int top)
    {
        // Mirror System.Console: positions outside the buffer are rejected.
        if (left < 0 || left >= BufferWidth || top < 0 || top >= BufferHeight)
            throw new ArgumentOutOfRangeException(nameof(left), $"({left},{top}) is outside the {BufferWidth}x{BufferHeight} console buffer.");
        Ops.Add(new CursorOp(left, top));
    }

    public void Write(string value) => Ops.Add(new WriteOp(value));

    public void Write(char value) => Ops.Add(new WriteOp(value.ToString()));

    public void Write(ReadOnlySpan<char> value) => Ops.Add(new WriteOp(value.ToString()));

    public ConsoleColor ForegroundColor
    {
        set => Ops.Add(new ForegroundOp(value));
    }

    public ConsoleColor BackgroundColor
    {
        set => Ops.Add(new BackgroundOp(value));
    }

    public void ResetColor() => Ops.Add(new ResetColorOp());
}
