using Tedd.TUI.Archive.Tests.TestInfrastructure;
using Tedd.TUI.Platform.Console;
using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Archive.Tests;

/// <summary>
/// <see cref="ParseMouseSGRLegacy.ParseMouseSGR_Legacy"/> (Substring/Split/int.Parse) versus the live
/// <see cref="ConsoleInputManager.ParseMouseSGR"/> (span scanning). The archived function is a pure
/// parser returning <c>(button, x, y, isDown)</c>; the live one parses and dispatches to the hosted
/// window. Parity is therefore checked through what a full-window control receives: for every
/// sequence the legacy tuple is mapped through the fixed SGR dispatch table -- left button 0 =>
/// down/up, motion bit 32 => move, 64/65 pressed => wheel, modifier bits 4/8/16 => Shift/Alt/Control,
/// anything else or off-window => nothing -- and the coordinates, modifiers, press/release state and
/// acceptance must match. Sequences the legacy parser rejects must deliver nothing.
/// </summary>
public class ParseMouseSgrParityTests
{
    private const int HostWidth = 200;
    private const int HostHeight = 100;

    private sealed record Delivery(string Kind, int X, int Y, ConsoleModifiers Modifiers, int Delta);

    private sealed class MouseRecorder : UIElement
    {
        public List<Delivery> Deliveries { get; } = new();

        public override void OnMouseDown(MouseEventArgs e) => Deliveries.Add(new Delivery("down", e.GlobalX, e.GlobalY, e.Modifiers, 0));
        public override void OnMouseUp(MouseEventArgs e) => Deliveries.Add(new Delivery("up", e.GlobalX, e.GlobalY, e.Modifiers, 0));
        public override void OnMouseMove(MouseEventArgs e) => Deliveries.Add(new Delivery("move", e.GlobalX, e.GlobalY, e.Modifiers, 0));
        public override void OnMouseWheel(MouseWheelEventArgs e) => Deliveries.Add(new Delivery("wheel", e.GlobalX, e.GlobalY, e.Modifiers, e.Delta));
    }

    private static Delivery? ExpectedFromLegacy((int btn, int x, int y, bool isDown)? legacy)
    {
        if (legacy is null) return null;
        var (btn, x, y, isDown) = legacy.Value;

        // Nothing can be delivered to a point outside the hosted window.
        if (x < 0 || y < 0 || x >= HostWidth || y >= HostHeight) return null;

        ConsoleModifiers mods = 0;
        if ((btn & 4) != 0) mods |= ConsoleModifiers.Shift;
        if ((btn & 8) != 0) mods |= ConsoleModifiers.Alt;
        if ((btn & 16) != 0) mods |= ConsoleModifiers.Control;
        int button = btn & ~28;

        if (button == 0) return new Delivery(isDown ? "down" : "up", x, y, mods, 0);
        if ((button & 32) != 0 && button < 64) return new Delivery("move", x, y, mods, 0);
        if ((button == 64 || button == 65) && isDown) return new Delivery("wheel", x, y, mods, button == 64 ? MouseWheelEventArgs.WheelNotch : -MouseWheelEventArgs.WheelNotch);
        return null; // middle/right buttons, horizontal wheel, wheel release, extra buttons: not dispatched
    }

    private static string Show(Delivery? d) => d is null ? "nothing" : $"{d.Kind}@({d.X},{d.Y}) mods={d.Modifiers} delta={d.Delta}";

    private static string ShowLegacy((int btn, int x, int y, bool isDown)? legacy) =>
        legacy is null ? "null" : $"(btn={legacy.Value.btn}, x={legacy.Value.x}, y={legacy.Value.y}, isDown={legacy.Value.isDown})";

    private static void RunCorpus(IEnumerable<string> sequences, List<string> mismatches, ref int comparisons)
    {
        var recorder = new MouseRecorder();
        var host = new ControlTestHost(recorder, HostWidth, HostHeight);
        var input = new ConsoleInputManager(host.Window);
        try
        {
            foreach (var seq in sequences)
            {
                recorder.Deliveries.Clear();
                input.ParseMouseSGR(seq);
                var legacy = ParseMouseSGRLegacy.ParseMouseSGR_Legacy(seq);
                var expected = ExpectedFromLegacy(legacy);

                comparisons++;
                Delivery? live = recorder.Deliveries.Count == 1 ? recorder.Deliveries[0] : null;
                if (recorder.Deliveries.Count > 1 || !Equals(live, expected))
                {
                    mismatches.Add($"sequence {ParityAssert.Quote(seq)}: legacy {ShowLegacy(legacy)} => expected {Show(expected)}, live delivered [{string.Join("; ", recorder.Deliveries.Select(d => Show(d)))}]");
                }
            }
        }
        finally
        {
            input.Stop();
        }
    }

    private static readonly string[] HandPicked =
    {
        // well-formed presses and releases
        "[<0;1;1M", "[<0;1;1m", "[<0;15;32M", "[<0;15;32m", "[<0;200;100M", "[<0;201;100M", "[<0;200;101M",
        "[<0;0;0M", "[<0;0;5M", "[<0;5;0M",
        // modifiers on the left button
        "[<4;10;10M", "[<8;10;10M", "[<16;10;10M", "[<12;10;10m", "[<20;10;10M", "[<24;10;10M", "[<28;10;10M",
        // motion / drag reports
        "[<32;10;10M", "[<33;10;10M", "[<34;10;10M", "[<35;10;10M", "[<36;10;10M", "[<40;10;10M", "[<48;10;10M", "[<60;10;10M", "[<63;10;10M",
        // wheel
        "[<64;10;10M", "[<65;10;10M", "[<64;10;10m", "[<65;10;10m", "[<66;10;10M", "[<67;10;10M", "[<68;10;10M", "[<96;10;10M",
        // buttons the window does not act on
        "[<1;10;10M", "[<2;10;10M", "[<3;10;10m", "[<128;10;10M", "[<129;10;10M",
        // odd but accepted forms
        "[<0;10;10X", "[<0;10;10", "[<0; 10;10M", "[<0;+10;10M", "[<0;-10;10M", "[<0;10;10 M", "[<00;010;0010M",
        // malformed: both must reject
        "", "[", "[<", "[<M", "[<0M", "[<0;M", "[<0;10M", "[<0;10;M", "[<0;;10M", "[<;10;10M", "[<;;M", "[<0;10;10MM",
        "[<0;99999999999;10M", "[<0;1.5;10M", "[<a;10;10M", "[<0x1;10;10M", "[<0;10;10\n", "[<0;10;1a0M", "[<0;10;;10M",
    };

    [Fact]
    public void HandPickedSequences_AreParsedAndDispatchedIdentically()
    {
        // Sequences with extra fields or a foreign prefix are handled differently on purpose; see
        // KnownDifferences_ExtraFieldsAndForeignPrefix_AreAcceptedOnlyByTheLegacyParser.
        var mismatches = new List<string>();
        int comparisons = 0;
        RunCorpus(HandPicked, mismatches, ref comparisons);
        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void SeededRandomSequences_AreParsedAndDispatchedIdentically()
    {
        var rng = new Random(0x53C7);
        int[] buttons = { 0, 0, 0, 1, 2, 3, 4, 8, 16, 20, 28, 32, 33, 34, 35, 36, 40, 48, 60, 63, 64, 65, 66, 67, 68, 96, 128, 129, 255 };
        var sequences = new List<string>();

        for (int i = 0; i < 4000; i++)
        {
            int btn = buttons[rng.Next(buttons.Length)];
            int x = rng.Next(0, HostWidth + 6);
            int y = rng.Next(0, HostHeight + 6);
            char terminator = rng.Next(2) == 0 ? 'M' : 'm';
            string seq = $"[<{btn};{x};{y}{terminator}";

            switch (rng.Next(12))
            {
                case 0: seq = seq.Remove(rng.Next(seq.Length), 1); break;          // drop a character
                case 1: seq = seq.Insert(rng.Next(seq.Length + 1), "x"); break;   // insert garbage
                case 2: seq = seq[..^1] + "Z"; break;                              // unknown terminator
            }

            // The two documented divergent classes are covered by their own test.
            if (!seq.StartsWith("[<", StringComparison.Ordinal) || seq.Count(c => c == ';') > 2) continue;
            sequences.Add(seq);
        }

        var mismatches = new List<string>();
        int comparisons = 0;
        RunCorpus(sequences, mismatches, ref comparisons);
        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void KnownDifferences_ExtraFieldsAndForeignPrefix_AreAcceptedOnlyByTheLegacyParser()
    {
        // GENUINE DIFFERENCE (input validation only). The archived parser splits on ';' and uses
        // the first three fields, and it blindly strips the first two characters instead of
        // checking for "[<". The live parser requires exactly three fields and the "[<" prefix.
        // In production the live method is only reached for sequences that start with "[<", so
        // the prefix case is unreachable there; the extra-field case is a real (harmless)
        // tightening. Both behaviours are pinned here so a change on either side is noticed.
        var recorder = new MouseRecorder();
        var host = new ControlTestHost(recorder, HostWidth, HostHeight);
        var input = new ConsoleInputManager(host.Window);
        try
        {
            foreach (var seq in new[] { "[<0;10;10;5M", "[<0;10;10;M", "XX0;10;10M", "<[0;10;10M", "ab0;10;10m" })
            {
                var legacy = ParseMouseSGRLegacy.ParseMouseSGR_Legacy(seq);
                Assert.True(legacy.HasValue, $"legacy should accept {ParityAssert.Quote(seq)}");
                Assert.Equal((9, 9), (legacy!.Value.x, legacy.Value.y));

                recorder.Deliveries.Clear();
                input.ParseMouseSGR(seq);
                // <-- differing assertion: the live parser rejects these while the legacy parser accepts them.
                Assert.Empty(recorder.Deliveries);
            }
        }
        finally
        {
            input.Stop();
        }
    }
}
