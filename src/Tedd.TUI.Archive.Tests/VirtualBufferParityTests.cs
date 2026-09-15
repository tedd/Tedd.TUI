using Tedd.TUI.Archive.Tests.TestInfrastructure;

namespace Tedd.TUI.Archive.Tests;

/// <summary>
/// <see cref="VirtualBufferLegacy"/> (clip stack peeked per pixel) and <see cref="VirtualBufferBaseline"/>
/// (cached clip, per-pixel drawing only) versus the live <see cref="VirtualBuffer"/> with its bulk
/// primitives. The same scripted operations are applied to all three buffers; the archived buffers only
/// have SetPixel, so DrawString/FillRect/DrawHLine/DrawVLine are replayed on them as the per-pixel
/// SetPixel loops those primitives replaced (exactly what BulkRenderBenchmark measures). After every
/// operation all cells and the current clip must be identical.
/// </summary>
public class VirtualBufferParityTests
{
    private const int W = 24;
    private const int H = 12;

    private enum OpKind { SetPixel, DrawString, FillRect, HLine, VLine, PushClip, PopClip, Clear }

    private sealed record Op(OpKind Kind, int X = 0, int Y = 0, int Width = 0, int Height = 0, char Char = ' ',
        ConsoleColor Fg = ConsoleColor.White, ConsoleColor Bg = ConsoleColor.Black, string Text = "")
    {
        public override string ToString() => Kind switch
        {
            OpKind.SetPixel => $"SetPixel({X},{Y},'{Char}',{Fg},{Bg})",
            OpKind.DrawString => $"DrawString({X},{Y},{ParityAssert.Quote(Text)},{Fg},{Bg})",
            OpKind.FillRect => $"FillRect({X},{Y},{Width},{Height},'{Char}',{Fg},{Bg})",
            OpKind.HLine => $"DrawHLine({X},{Y},{Width},'{Char}',{Fg},{Bg})",
            OpKind.VLine => $"DrawVLine({X},{Y},{Height},'{Char}',{Fg},{Bg})",
            OpKind.PushClip => $"PushClip({X},{Y},{Width},{Height})",
            OpKind.PopClip => "PopClip()",
            _ => "Clear()",
        };
    }

    private static Op Set(int x, int y, char c = '*', ConsoleColor fg = ConsoleColor.Yellow, ConsoleColor bg = ConsoleColor.DarkBlue) => new(OpKind.SetPixel, x, y, Char: c, Fg: fg, Bg: bg);
    private static Op Str(int x, int y, string text, ConsoleColor fg = ConsoleColor.Green, ConsoleColor bg = ConsoleColor.Black) => new(OpKind.DrawString, x, y, Text: text, Fg: fg, Bg: bg);
    private static Op Fill(int x, int y, int w, int h, char c = '#', ConsoleColor fg = ConsoleColor.Red, ConsoleColor bg = ConsoleColor.Gray) => new(OpKind.FillRect, x, y, w, h, c, fg, bg);
    private static Op HLine(int x, int y, int length, char c = '-', ConsoleColor fg = ConsoleColor.Cyan, ConsoleColor bg = ConsoleColor.Black) => new(OpKind.HLine, x, y, length, 0, c, fg, bg);
    private static Op VLine(int x, int y, int length, char c = '|', ConsoleColor fg = ConsoleColor.Magenta, ConsoleColor bg = ConsoleColor.Black) => new(OpKind.VLine, x, y, 0, length, c, fg, bg);
    private static Op Push(int x, int y, int w, int h) => new(OpKind.PushClip, x, y, w, h);
    private static readonly Op Pop = new(OpKind.PopClip);
    private static readonly Op Clear = new(OpKind.Clear);

    /// <summary>The live buffer and the two archived buffers, driven in lockstep.</summary>
    private sealed class Trio
    {
        public readonly VirtualBuffer Live = new(W, H);
        public readonly VirtualBufferLegacy Legacy = new(W, H);
        public readonly VirtualBufferBaseline Baseline = new(W, H);

        private void SetArchived(int x, int y, char c, ConsoleColor fg, ConsoleColor bg)
        {
            Legacy.SetPixel(x, y, c, fg, bg);
            Baseline.SetPixel(x, y, c, fg, bg);
        }

        public void Apply(Op op)
        {
            switch (op.Kind)
            {
                case OpKind.SetPixel:
                    Live.SetPixel(op.X, op.Y, op.Char, op.Fg, op.Bg);
                    SetArchived(op.X, op.Y, op.Char, op.Fg, op.Bg);
                    break;
                case OpKind.DrawString:
                    Live.DrawString(op.X, op.Y, op.Text, op.Fg, op.Bg);
                    for (int i = 0; i < op.Text.Length; i++) SetArchived(op.X + i, op.Y, op.Text[i], op.Fg, op.Bg);
                    break;
                case OpKind.FillRect:
                    Live.FillRect(op.X, op.Y, op.Width, op.Height, op.Char, op.Fg, op.Bg);
                    for (int y = op.Y; y < op.Y + op.Height; y++)
                        for (int x = op.X; x < op.X + op.Width; x++)
                            SetArchived(x, y, op.Char, op.Fg, op.Bg);
                    break;
                case OpKind.HLine:
                    Live.DrawHLine(op.X, op.Y, op.Width, op.Char, op.Fg, op.Bg);
                    for (int i = 0; i < op.Width; i++) SetArchived(op.X + i, op.Y, op.Char, op.Fg, op.Bg);
                    break;
                case OpKind.VLine:
                    Live.DrawVLine(op.X, op.Y, op.Height, op.Char, op.Fg, op.Bg);
                    for (int i = 0; i < op.Height; i++) SetArchived(op.X, op.Y + i, op.Char, op.Fg, op.Bg);
                    break;
                case OpKind.PushClip:
                    var rect = new Rect(op.X, op.Y, op.Width, op.Height);
                    Live.PushClip(rect);
                    Legacy.PushClip(rect);
                    Baseline.PushClip(rect);
                    break;
                case OpKind.PopClip:
                    Live.PopClip();
                    Legacy.PopClip();
                    Baseline.PopClip();
                    break;
                case OpKind.Clear:
                    Live.Clear();
                    Legacy.Clear();
                    Baseline.Clear();
                    break;
            }
        }

        /// <summary>Null when all three buffers agree on every cell (including out-of-range reads) and on the clip.</summary>
        public string? Difference()
        {
            Rect live = Live.GetClip(), legacy = Legacy.GetClip(), baseline = Baseline.GetClip();
            if (!SameRect(live, legacy) || !SameRect(live, baseline))
                return $"clip: live {R(live)}, legacy {R(legacy)}, baseline {R(baseline)}";

            for (int y = -1; y <= H; y++)
            {
                for (int x = -1; x <= W; x++)
                {
                    Cell l = Live.GetPixel(x, y), g = Legacy.GetPixel(x, y), b = Baseline.GetPixel(x, y);
                    if (!SameCell(l, g) || !SameCell(l, b))
                        return $"cell ({x},{y}): live {C(l)}, legacy {C(g)}, baseline {C(b)}";
                }
            }
            return null;
        }

        private static bool SameRect(Rect a, Rect b) => a.X == b.X && a.Y == b.Y && a.Width == b.Width && a.Height == b.Height;
        private static bool SameCell(Cell a, Cell b) => a.Character == b.Character && a.Foreground.Packed == b.Foreground.Packed && a.Background.Packed == b.Background.Packed;
        private static string R(Rect r) => $"({r.X},{r.Y} {r.Width}x{r.Height})";
        private static string C(Cell c) => $"['{c.Character}' {c.Foreground}/{c.Background}]";
    }

    private static void RunScript(string name, IReadOnlyList<Op> script, List<string> mismatches, ref int comparisons)
    {
        var trio = new Trio();
        for (int i = 0; i < script.Count; i++)
        {
            string? failure;
            try
            {
                trio.Apply(script[i]);
                failure = trio.Difference();
            }
            catch (Exception ex)
            {
                failure = $"threw {ex.GetType().Name}: {ex.Message}";
            }

            comparisons++;
            if (failure != null)
            {
                var preceding = string.Join(", ", script.Take(i).TakeLast(4));
                mismatches.Add($"{name}, op #{i} {script[i]} (preceded by {preceding}): {failure}");
                return; // the rest of the script would only repeat the divergence
            }
        }
    }

    private static readonly (string Name, Op[] Ops)[] HandPicked =
    {
        ("edges without clip", new[]
        {
            Set(0, 0), Set(W - 1, H - 1), Set(W, 0), Set(0, H), Set(-1, 0), Set(0, -1), Set(int.MaxValue, 0), Set(0, int.MinValue),
        }),
        ("strings crossing edges", new[]
        {
            Str(-3, 0, "abcdefg"), Str(W - 3, 1, "abcdefg"), Str(-10, 2, "abc"), Str(W, 3, "abc"), Str(0, -1, "abc"), Str(0, H, "abc"),
            Str(5, 5, ""), Str(-40, 6, new string('z', 100)), Str(0, 7, new string('q', W)), Str(-W, 8, new string('r', 2 * W)),
        }),
        ("fill rects", new[]
        {
            Fill(-2, -2, 5, 5), Fill(W - 2, H - 2, 5, 5), Fill(3, 3, 0, 4), Fill(3, 3, 4, 0), Fill(3, 3, -2, -2),
            Fill(0, 0, W, H, '.'), Fill(-100, -100, 300, 300, '@'),
        }),
        ("lines", new[]
        {
            HLine(-3, 2, 10), HLine(W - 4, 3, 10), HLine(2, 4, 0), HLine(2, 5, -3), HLine(2, -1, 5), HLine(2, H, 5),
            VLine(2, -3, 10), VLine(3, H - 4, 10), VLine(4, 2, 0), VLine(5, 2, -3), VLine(-1, 2, 5), VLine(W, 2, 5),
        }),
        ("clip fully inside", new[]
        {
            Push(4, 3, 10, 5), Fill(0, 0, W, H, 'x'), Str(0, 4, "0123456789abcdefghijklmnopqrstuv"), Set(3, 3), Set(4, 3), Set(13, 7), Set(14, 8),
            HLine(0, 5, W), VLine(6, 0, H), Pop, Set(0, 0, 'p'),
        }),
        ("clip partly outside on the positive side", new[]
        {
            Push(W - 5, H - 3, 20, 20), Fill(0, 0, W, H, 'x'), Str(W - 8, H - 2, "abcdefghijkl"), HLine(0, H - 1, W + 10), VLine(W - 1, -5, H + 10), Pop,
        }),
        ("clip partly outside on the negative side", new[]
        {
            Push(-5, -4, 12, 9), Fill(-10, -10, W + 20, H + 20, 'x'), Str(2, 2, "hello"), Str(0, 3, "at the edge"), HLine(-8, 3, 20), VLine(3, -8, 20), Pop,
        }),
        ("nested clips intersect", new[]
        {
            Push(2, 2, 15, 8), Push(5, 0, 6, 20), Fill(0, 0, W, H, 'n'), Pop, Fill(0, 0, W, H, 'm'), Pop, Str(0, 0, "after"),
        }),
        ("nested disjoint clips are empty", new[]
        {
            Push(0, 0, 5, 5), Push(10, 10, 5, 5), Fill(0, 0, W, H, 'd'), Set(2, 2, '!'), Pop, Set(2, 2, '?'), Pop,
        }),
        ("zero-size clip", new[]
        {
            Push(3, 3, 0, 0), Fill(0, 0, W, H, 'z'), Set(3, 3), Pop, Push(3, 3, 0, 5), Set(3, 4), Str(0, 4, "zzzz"), Pop,
        }),
        ("pop underflow and clear resets the clip", new[]
        {
            Pop, Pop, Push(1, 1, 3, 3), Clear, Fill(0, 0, W, H, 'c'), Push(0, 0, 2, 2), Push(1, 1, 5, 5), Clear, Set(10, 10, 'k'),
        }),
        ("wide clip beyond the buffer", new[]
        {
            Push(-100, -100, 1000, 1000), Fill(-5, -5, W + 10, H + 10, 'w'), Str(2, 1, "xyz"), Pop,
        }),
    };

    [Fact]
    public void HandPickedScripts_ProduceIdenticalCellsAndClips()
    {
        // A string starting left of the buffer while a clip with a negative X is active is the one
        // documented divergence; see KnownDifference_DrawStringLeftOfTheBufferUnderAClipWithNegativeX.
        var mismatches = new List<string>();
        int comparisons = 0;
        foreach (var (name, ops) in HandPicked) RunScript(name, ops, mismatches, ref comparisons);
        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void SeededRandomScripts_ProduceIdenticalCellsAndClips()
    {
        var rng = new Random(0xB0FF);
        var mismatches = new List<string>();
        int comparisons = 0;

        for (int s = 0; s < 80; s++)
            RunScript($"random script #{s}", RandomScript(rng, 120), mismatches, ref comparisons);

        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void KnownDifference_DrawStringLeftOfTheBufferUnderAClipWithNegativeX_WritesIntoThePreviousRowOnTheLiveBuffer()
    {
        // GENUINE LIVE DIFFERENCE. VirtualBuffer.DrawString clamps a negative start column to 0 only
        // when no clip is active. With a clip whose X is negative the clipped branch keeps startX
        // negative (it only shifts up to clip.X), so the cell index y * Width + startX lands in the
        // tail of the previous row -- and on row 0 it is outside the array altogether. The archived
        // per-pixel SetPixel loop rejects every cell with x < 0. FillRect, DrawHLine and DrawVLine
        // clamp to 0 after clipping and are not affected.
        var trio = new Trio();
        trio.Apply(Push(-5, -4, 12, 9));
        trio.Apply(Str(-3, 2, "abcdefgh"));

        // All three buffers paint the visible part of the string ...
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal("defgh"[i], trio.Live.GetPixel(i, 2).Character);
            Assert.Equal("defgh"[i], trio.Legacy.GetPixel(i, 2).Character);
            Assert.Equal("defgh"[i], trio.Baseline.GetPixel(i, 2).Character);
        }

        // <-- differing assertions: the live buffer also wrote "abc" over the end of row 1.
        string Tail(Func<int, int, Cell> getPixel) => new(new[] { getPixel(W - 3, 1).Character, getPixel(W - 2, 1).Character, getPixel(W - 1, 1).Character });
        Assert.Equal("abc", Tail(trio.Live.GetPixel));
        Assert.Equal("   ", Tail(trio.Legacy.GetPixel));
        Assert.Equal("   ", Tail(trio.Baseline.GetPixel));

        // On row 0 the negative index is outside the array: the live buffer throws, the archived
        // buffers silently skip the off-buffer cells.
        Assert.Throws<IndexOutOfRangeException>(() => trio.Live.DrawString(-3, 0, "abc", ConsoleColor.Green, ConsoleColor.Black));
        for (int i = 0; i < 3; i++)
        {
            trio.Legacy.SetPixel(-3 + i, 0, "abc"[i], ConsoleColor.Green, ConsoleColor.Black);
            trio.Baseline.SetPixel(-3 + i, 0, "abc"[i], ConsoleColor.Green, ConsoleColor.Black);
        }
        Assert.Equal(' ', trio.Legacy.GetPixel(0, 0).Character);
        Assert.Equal(' ', trio.Baseline.GetPixel(0, 0).Character);
    }

    private static List<Op> RandomScript(Random rng, int length)
    {
        const string glyphs = "abcXYZ.#*+-|~ ";
        var script = new List<Op>(length);
        // The X of every pushed clip; the effective clip X is their maximum (clips intersect).
        var clipXs = new List<int>();

        for (int i = 0; i < length; i++)
        {
            ConsoleColor fg = (ConsoleColor)rng.Next(16), bg = (ConsoleColor)rng.Next(16);
            char c = glyphs[rng.Next(glyphs.Length)];
            int x = rng.Next(-6, W + 6), y = rng.Next(-4, H + 4);

            int roll = rng.Next(100);
            if (roll < 20) script.Add(Set(x, y, c, fg, bg));
            else if (roll < 40)
            {
                // Keep the documented DrawString divergence out of the random corpus: no negative
                // start column while the effective clip X is negative.
                if (clipXs.Count > 0 && clipXs.Max() < 0 && x < 0) x = rng.Next(0, W + 6);
                script.Add(Str(x, y, new string(Enumerable.Range(0, rng.Next(0, 31)).Select(_ => glyphs[rng.Next(glyphs.Length)]).ToArray()), fg, bg));
            }
            else if (roll < 55) script.Add(Fill(x, y, rng.Next(-3, W + 8), rng.Next(-3, H + 6), c, fg, bg));
            else if (roll < 65) script.Add(HLine(x, y, rng.Next(-3, W + 8), c, fg, bg));
            else if (roll < 75) script.Add(VLine(x, y, rng.Next(-3, H + 6), c, fg, bg));
            else if (roll < 90 && clipXs.Count < 4)
            {
                int clipX = rng.Next(-8, W + 4);
                script.Add(Push(clipX, rng.Next(-6, H + 3), rng.Next(-2, W + 10), rng.Next(-2, H + 8)));
                clipXs.Add(clipX);
            }
            else if (roll < 97) { script.Add(Pop); if (clipXs.Count > 0) clipXs.RemoveAt(clipXs.Count - 1); }
            else { script.Add(Clear); clipXs.Clear(); }
        }
        return script;
    }
}
