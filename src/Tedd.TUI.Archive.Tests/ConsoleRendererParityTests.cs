using Tedd.TUI.Archive.Tests.TestInfrastructure;
using Tedd.TUI.Platform.Console;
using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Archive.Tests;

/// <summary>
/// The two archived console renderers versus the live <see cref="ConsoleRenderer"/>, all driving a
/// <see cref="RecordingConsole"/> through the same sequence of frames (first frame, unchanged frame,
/// single-cell change, a scrolled ScrollViewer, colour noise, console resizes, a buffer larger than
/// the console, truecolor cells that must quantize).
/// <list type="bullet">
/// <item><see cref="ConsoleRendererArchive"/> is the previous delta renderer: it must emit exactly the
/// same console operations, in the same order, as the live renderer.</item>
/// <item><see cref="ConsoleRendererLegacy"/> repaints every frame in full; it was replaced precisely to
/// cut those operations, so it is compared on the resulting screen instead.</item>
/// </list>
/// </summary>
public class ConsoleRendererParityTests
{
    private sealed record Frame(string Name, VirtualBuffer Buffer, (int Width, int Height)? ConsoleSize);

    private static List<Frame> BuildFrames()
    {
        var frames = new List<Frame>();

        var lines = new StackPanel();
        for (int i = 0; i < 40; i++)
        {
            lines.AddChild(new TextBlock
            {
                Text = $"Row {i:00} - the quick brown fox jumps over the lazy dog {new string('=', i % 7)}",
                Foreground = TuiColor.FromConsole((ConsoleColor)(i % 16)),
                Background = TuiColor.FromConsole((ConsoleColor)((i / 4) % 16)),
            });
        }
        var scroll = new ScrollViewer { Content = lines };
        var host = new ControlTestHost(new Border { Child = scroll }, 80, 25);

        var first = host.Render();
        frames.Add(new Frame("first frame", first, null));
        frames.Add(new Frame("unchanged frame", first, null));

        var changed = host.Render();
        changed.SetPixel(10, 10, 'X', ConsoleColor.Red, ConsoleColor.Black);
        frames.Add(new Frame("single cell change", changed, null));

        scroll.ScrollToVerticalOffset(7);
        host.Window.Measure(new Size(80, 25));
        host.Window.Arrange(new Rect(0, 0, 80, 25));
        frames.Add(new Frame("scroll viewer scrolled down", host.Render(), null));

        scroll.ScrollToVerticalOffset(0);
        host.Window.Measure(new Size(80, 25));
        host.Window.Arrange(new Rect(0, 0, 80, 25));
        frames.Add(new Frame("scroll viewer scrolled back", host.Render(), null));

        var rng = new Random(0xC0105);
        var noise = new VirtualBuffer(80, 25);
        for (int i = 0; i < 900; i++)
            noise.SetPixel(rng.Next(80), rng.Next(25), (char)('!' + rng.Next(90)), (ConsoleColor)rng.Next(16), (ConsoleColor)rng.Next(16));
        frames.Add(new Frame("random colour noise", noise, null));
        frames.Add(new Frame("noise unchanged", noise, null));

        frames.Add(new Frame("console shrunk to 60x20", host.Render(), (60, 20)));
        frames.Add(new Frame("unchanged after shrink", frames[^1].Buffer, null));
        frames.Add(new Frame("console grown to 100x30 (larger than the buffer)", host.Render(), (100, 30)));

        var big = new VirtualBuffer(120, 40);
        for (int y = 0; y < 40; y++)
            big.DrawString(0, y, new string((char)('a' + y % 26), 120), (ConsoleColor)(y % 16), ConsoleColor.DarkBlue);
        frames.Add(new Frame("120x40 buffer on the 100x30 console", big, null));

        var trueColor = new VirtualBuffer(80, 25);
        trueColor.FillRect(0, 0, 80, 25, '#', TuiColor.FromRgb(200, 10, 10), TuiColor.FromRgb(10, 10, 90));
        trueColor.DrawString(2, 2, "truecolor text quantized to the 16-colour palette", TuiColor.FromRgb(1, 2, 3), TuiColor.FromRgb(250, 250, 250));
        trueColor.DrawString(2, 4, "semi-transparent", TuiColor.FromRgb(255, 255, 0, 40), TuiColor.FromRgb(0, 128, 128, 0));
        frames.Add(new Frame("truecolor cells on a 80x25 console again", trueColor, (80, 25)));
        frames.Add(new Frame("truecolor unchanged", trueColor, null));

        return frames;
    }

    private static void Prepare(RecordingConsole console, Frame frame)
    {
        if (frame.ConsoleSize.HasValue) console.Resize(frame.ConsoleSize.Value.Width, frame.ConsoleSize.Value.Height);
        console.ClearOperations();
    }

    private static string Describe(string frame, IReadOnlyList<string> a, string aName, IReadOnlyList<string> b, string bName)
    {
        int firstDiff = 0;
        while (firstDiff < a.Count && firstDiff < b.Count && a[firstDiff] == b[firstDiff]) firstDiff++;
        string Window(IReadOnlyList<string> ops) => string.Join(Environment.NewLine + "    ", ops.Skip(Math.Max(0, firstDiff - 2)).Take(8));
        return $"frame '{frame}': {aName} emitted {a.Count} operations, {bName} emitted {b.Count}; first difference at #{firstDiff}.{Environment.NewLine}  {aName}:{Environment.NewLine}    {Window(a)}{Environment.NewLine}  {bName}:{Environment.NewLine}    {Window(b)}";
    }

    [Fact]
    public void ArchiveRenderer_EmitsTheSameConsoleOperations_AsTheLiveRenderer()
    {
        var archiveConsole = new RecordingConsole();
        var liveConsole = new RecordingConsole();
        var archive = new ConsoleRendererArchive(archiveConsole);
        var live = new ConsoleRenderer(liveConsole);

        foreach (var frame in BuildFrames())
        {
            Prepare(archiveConsole, frame);
            Prepare(liveConsole, frame);

            archive.Render(frame.Buffer);
            live.Render(frame.Buffer);

            Assert.True(archiveConsole.Operations.SequenceEqual(liveConsole.Operations),
                Describe(frame.Name, archiveConsole.Operations, "archive", liveConsole.Operations, "live"));
            Assert.Equal(archiveConsole.Screen(128, 48), liveConsole.Screen(128, 48));
        }
    }

    [Fact]
    public void LegacyFullRedrawRenderer_ProducesTheSameScreen_AsTheLiveRenderer()
    {
        // ConsoleRendererLegacy has no back buffer: it positions the cursor on every row and rewrites
        // every cell of every frame, so its operation stream is intentionally larger than the live
        // renderer's (that is what the double-buffered generations removed). Parity is asserted on
        // the simulated screen after each frame; the operation counts are only checked for the
        // direction of that intended difference.
        var legacyConsole = new RecordingConsole();
        var liveConsole = new RecordingConsole();
        var legacy = new ConsoleRendererLegacy(legacyConsole);
        var live = new ConsoleRenderer(liveConsole);

        foreach (var frame in BuildFrames())
        {
            Prepare(legacyConsole, frame);
            Prepare(liveConsole, frame);

            legacy.Render(frame.Buffer);
            live.Render(frame.Buffer);

            var legacyScreen = legacyConsole.Screen(128, 48);
            var liveScreen = liveConsole.Screen(128, 48);
            for (int y = 0; y < legacyScreen.Length; y++)
            {
                Assert.True(legacyScreen[y] == liveScreen[y], $"frame '{frame.Name}', screen row {y} differs:{Environment.NewLine}  legacy {legacyScreen[y]}{Environment.NewLine}  live   {liveScreen[y]}");
            }

            Assert.True(legacyConsole.Operations.Count >= liveConsole.Operations.Count,
                $"frame '{frame.Name}': the full-redraw renderer emitted fewer operations ({legacyConsole.Operations.Count}) than the delta renderer ({liveConsole.Operations.Count})");
        }
    }

    [Fact]
    public void KnownDifference_CellEqualToTheArchiveSentinel_IsSkippedOnTheFirstFrameByTheArchiveOnly()
    {
        // GENUINE, INTENTIONAL DIFFERENCE. ConsoleRendererArchive initialises its back buffer with
        // ('\0', (ConsoleColor)-1, (ConsoleColor)-1); TuiColor.FromConsole maps the invalid enum
        // value to Transparent, so a real cell ('\0', Transparent, Transparent) compares equal to
        // the sentinel and is never painted on the first frame. The live renderer uses the packed
        // sentinel 0x00010203 (alpha 0 with non-zero RGB), which no user-facing colour produces,
        // and paints the cell. Ordinary buffers never contain such a cell (Clear fills with ' ').
        var buffer = new VirtualBuffer(20, 3);
        buffer.DrawString(0, 1, "abcdefghij", ConsoleColor.White, ConsoleColor.Black);
        buffer.SetPixel(5, 1, '\0', TuiColor.Transparent, TuiColor.Transparent);

        var archiveConsole = new RecordingConsole(20, 3);
        var liveConsole = new RecordingConsole(20, 3);
        new ConsoleRendererArchive(archiveConsole).Render(buffer);
        new ConsoleRenderer(liveConsole).Render(buffer);

        // <-- differing assertions: live paints the sentinel-like cell, the archive leaves it untouched.
        // Live paints it as a blank: it never sends a raw control character, NUL included, because
        // one would move the console's cursor and drag the rest of the row with it.
        Assert.Equal(' ', liveConsole.CharAt(5, 1));
        Assert.Equal(' ', archiveConsole.CharAt(5, 1));
        Assert.NotEqual(archiveConsole.Operations, liveConsole.Operations);

        // Every other cell is identical.
        for (int y = 0; y < 3; y++)
            for (int x = 0; x < 20; x++)
                if (!(x == 5 && y == 1))
                    Assert.Equal(liveConsole.CharAt(x, y), archiveConsole.CharAt(x, y));

        // The same cell on a later frame is an ordinary change for both renderers.
        var second = new VirtualBuffer(20, 3);
        second.DrawString(0, 1, "abcdefghij", ConsoleColor.White, ConsoleColor.Black);
        var archive2 = new RecordingConsole(20, 3);
        var live2 = new RecordingConsole(20, 3);
        var archiveRenderer = new ConsoleRendererArchive(archive2);
        var liveRenderer = new ConsoleRenderer(live2);
        archiveRenderer.Render(second);
        liveRenderer.Render(second);
        archive2.ClearOperations();
        live2.ClearOperations();
        archiveRenderer.Render(buffer);
        liveRenderer.Render(buffer);
        // Both repaint the cell. The archive sends the NUL as is (logged as \0); live sends the
        // blank it stands for.
        Assert.Equal(live2.Operations, archive2.Operations.Select(op => op.Replace(@"\0", " ")).ToList());
    }
}
