using System.Runtime.InteropServices;
using Tedd.TUI.Platform.Wpf.Tests.TestInfrastructure;
using Xunit.Abstractions;

// Same namespace-collision rule as WpfClipboard: unqualified Clipboard is Tedd.TUI.Clipboard.
using SysClipboard = System.Windows.Clipboard;

namespace Tedd.TUI.Platform.Wpf.Tests;

/// <summary>
/// <see cref="WpfClipboard"/> as registered by <see cref="TuiHostElement"/>: text placed
/// through <see cref="Tedd.TUI.Clipboard"/> must reach the desktop clipboard and vice versa.
/// </summary>
/// <remarks>
/// <para>The desktop clipboard is a shared, lockable OS resource. When it cannot be opened
/// at all (another process holds it, or the session has no interactive clipboard) the
/// affected test writes a SKIPPED line to its output and returns; xUnit v2 has no dynamic
/// skip. The previous text content is restored after each test.</para>
/// <para>Right after a write, clipboard listeners (clipboard history, sync tools) open the
/// clipboard to read the new content; a read that collides with them comes back empty
/// rather than throwing, because WPF retries the OLE open but not the data render. Read-backs
/// therefore get a few short retries before the value is asserted.</para>
/// </remarks>
public class WpfClipboardTests
{
    private readonly ITestOutputHelper _output;

    public WpfClipboardTests(ITestOutputHelper output) => _output = output;

    /// <summary>Reads the clipboard, retrying briefly while the read comes back empty (see class remarks).</summary>
    private static string ReadBack(Func<string?> read)
    {
        string text = read() ?? string.Empty;
        for (int attempt = 0; attempt < 20 && text.Length == 0; attempt++)
        {
            Thread.Sleep(25);
            text = read() ?? string.Empty;
        }
        return text;
    }

    [Fact]
    public void TuiHostElement_RegistersTheWpfClipboardAsTheTuiClipboardProvider()
    {
        StaTest.Run(() =>
        {
            _ = new TuiHostElement();
            Assert.IsType<WpfClipboard>(Tedd.TUI.Clipboard.Provider);
        });
    }

    [Fact]
    public void SetText_ThroughTheTuiClipboard_ReachesTheDesktopClipboard()
    {
        RunWithDesktopClipboard(() =>
        {
            string expected = $"tui-wpf-copy-{Guid.NewGuid():N}";

            Tedd.TUI.Clipboard.SetText(expected);

            Assert.Equal(expected, ReadBack(SysClipboard.GetText));
            Assert.True(SysClipboard.ContainsText());
            Assert.Equal(expected, ReadBack(Tedd.TUI.Clipboard.GetText));
        });
    }

    [Fact]
    public void GetText_ThroughTheTuiClipboard_ReadsTheDesktopClipboard()
    {
        RunWithDesktopClipboard(() =>
        {
            string expected = $"tui-wpf-paste-{Guid.NewGuid():N}";

            SysClipboard.SetText(expected);

            Assert.Equal(expected, ReadBack(new WpfClipboard().GetText));
            Assert.Equal(expected, ReadBack(Tedd.TUI.Clipboard.GetText));
        });
    }

    [Fact]
    public void GetText_WhenTheDesktopClipboardHoldsNoText_IsEmptyRatherThanStale()
    {
        RunWithDesktopClipboard(() =>
        {
            // Fills both the in-process buffer and the desktop clipboard.
            Tedd.TUI.Clipboard.SetText("stale");
            Assert.Equal("stale", Tedd.TUI.Clipboard.GetText());

            SysClipboard.Clear();

            // An empty desktop clipboard is authoritative: the buffer must not resurface.
            Assert.Equal(string.Empty, new WpfClipboard().GetText());
            Assert.Equal(string.Empty, Tedd.TUI.Clipboard.GetText());
        });
    }

    private void RunWithDesktopClipboard(Action body)
    {
        StaTest.Run(() =>
        {
            _ = new TuiHostElement(); // registers WpfClipboard (first registration wins)
            Assert.IsType<WpfClipboard>(Tedd.TUI.Clipboard.Provider);

            string? previousText = null;
            bool hadText = false;
            try
            {
                hadText = SysClipboard.ContainsText();
                if (hadText) previousText = SysClipboard.GetText();

                body();
            }
            catch (COMException ex)
            {
                // CLIPBRD_E_CANT_OPEN (0x800401D0) and friends: the clipboard could not be
                // opened in this session. Not a WpfClipboard defect; skipped in effect.
                _output.WriteLine($"SKIPPED (in effect): desktop clipboard unavailable, HRESULT 0x{ex.HResult:X8}: {ex.Message}");
            }
            finally
            {
                try
                {
                    if (hadText) SysClipboard.SetText(previousText ?? string.Empty);
                    else SysClipboard.Clear();
                }
                catch (COMException) { /* best effort restore */ }
            }
        });
    }
}
