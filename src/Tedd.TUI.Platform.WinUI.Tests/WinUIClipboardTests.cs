using System.Runtime.InteropServices;
using Tedd.TUI.Platform.WinUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.WinUI.Tests;

/// <summary>
/// <see cref="WinUIClipboard"/> talks to <c>Windows.ApplicationModel.DataTransfer.Clipboard</c>,
/// an OS WinRT API that does not need the WinUI XAML runtime -- it works from a plain process as
/// long as the calling thread is an STA (a WinUI UI thread is one); from an MTA test-runner
/// thread it fails with CO_E_NOTINITIALIZED (0x800401F0). The tests that touch the global
/// <see cref="Clipboard"/> service live in this one class so they run sequentially and can
/// restore the previous provider.
/// </summary>
public class WinUIClipboardTests
{
    private sealed class FakeClipboard : IClipboard
    {
        public string? GetText() => "fake";
        public void SetText(string text) { }
    }

    [Fact]
    public void GetText_ReturnsNull_TheDocumentedWriteOnlyContract()
    {
        Assert.Null(new WinUIClipboard().GetText());
    }

    [Fact]
    public void RegisteredProvider_LetsTheServiceFallBackToItsBufferForReads()
    {
        var previous = Clipboard.Provider;
        try
        {
            Clipboard.Provider = null;
            Clipboard.SetText("buffered text");           // buffer only, no platform provider yet
            Clipboard.Provider = new WinUIClipboard();     // as TuiHostControl's constructor would

            // GetText() of the bridge is null, so the service must answer from its buffer.
            Assert.Equal("buffered text", Clipboard.GetText());
        }
        finally
        {
            Clipboard.Provider = previous;
        }
    }

    [Fact]
    public void RegisterProvider_KeepsTheFirstProvider_SoTheHostDoesNotStealAnEarlierRegistration()
    {
        var previous = Clipboard.Provider;
        try
        {
            Clipboard.Provider = null;
            var winui = new WinUIClipboard();
            Clipboard.RegisterProvider(winui);
            Clipboard.RegisterProvider(new FakeClipboard());
            Assert.Same(winui, Clipboard.Provider);

            Clipboard.Provider = null;
            var first = new FakeClipboard();
            Clipboard.RegisterProvider(first);
            Clipboard.RegisterProvider(new WinUIClipboard());
            Assert.Same(first, Clipboard.Provider);
        }
        finally
        {
            Clipboard.Provider = previous;
        }
    }

    [Fact]
    public void SetText_FromAnMtaThread_FailsWithCoNotInitialized_AndTheServiceSwallowsIt()
    {
        // Test-runner threads are not STA; the WinRT static throws. The Clipboard service
        // treats provider failures as best-effort and keeps its buffer, so text controls
        // still copy/paste in-process.
        var previous = Clipboard.Provider;
        try
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { new WinUIClipboard().SetText("mta"); }
                catch (Exception ex) { failure = ex; }
            });
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
            thread.Join();

            var com = Assert.IsType<COMException>(failure);
            Assert.Equal(unchecked((int)0x800401F0), com.HResult); // CO_E_NOTINITIALIZED

            Clipboard.Provider = new WinUIClipboard();
            Clipboard.SetText("kept in buffer"); // provider throws on this thread; service must not
            Assert.Equal("kept in buffer", Clipboard.GetText());
        }
        finally
        {
            Clipboard.Provider = previous;
        }
    }

    [SkippableFact]
    public void SetText_OnAnStaThread_PlacesTheTextOnTheSystemClipboard()
    {
        Win32Clipboard.Snapshot before;
        try
        {
            before = Win32Clipboard.Take();
        }
        catch (InvalidOperationException ex)
        {
            throw new SkipException("The system clipboard could not be opened: " + ex.Message);
        }

        Skip.If(before.Kind == Win32Clipboard.ContentKind.Other,
            "The system clipboard holds non-text content that this test could not restore afterwards; not overwriting it.");

        string marker = $"Tedd.TUI WinUIClipboard test {Guid.NewGuid():N}";
        try
        {
            // Read back on the same STA thread: the DataPackage the bridge hands to the OLE
            // clipboard lives in that apartment (the host never calls Clipboard.Flush(), a real
            // UI thread simply stays alive), so it is only observable while the thread runs.
            string? observed = null;
            var failure = StaThread.Run(() =>
            {
                new WinUIClipboard().SetText(marker);
                observed = Win32Clipboard.ReadText();
            });
            Skip.If(failure is COMException,
                "Windows.ApplicationModel.DataTransfer.Clipboard.SetContent is unavailable in this process: " + failure);
            if (failure != null)
                throw failure;

            Assert.Equal(marker, observed);
        }
        finally
        {
            Win32Clipboard.Restore(before);
        }
    }
}
