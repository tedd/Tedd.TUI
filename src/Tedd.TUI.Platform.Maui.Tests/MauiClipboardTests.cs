using Tedd.TUI.Platform.Maui.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.Maui.Tests;

/// <summary>
/// <see cref="MauiClipboard"/> bridges to MAUI Essentials, whose plain <c>net10.0</c> build has
/// no platform implementation (its APIs throw the internal <c>NotImplementedInReferenceAssemblyException</c>,
/// a <see cref="NotImplementedException"/>).
/// What can be checked here is the contract the TUI <see cref="Clipboard"/> service relies on:
/// registration by the host view, the write-only read contract, and that a failing platform
/// write never breaks in-process copy/paste. All tests that touch the global service live in
/// this class so they run sequentially and restore the previous provider.
/// </summary>
public class MauiClipboardTests
{
    private sealed class FakeClipboard : IClipboard
    {
        public string? GetText() => "fake";
        public void SetText(string text) { }
    }

    [Fact]
    public void GetText_ReturnsNull_TheDocumentedWriteOnlyContract()
    {
        Assert.Null(new MauiClipboard().GetText());
    }

    [Fact]
    public void TuiHostView_RegistersTheMauiClipboard_WhenNoProviderExistsYet()
    {
        MauiTestEnvironment.Ensure();
        var previous = Clipboard.Provider;
        try
        {
            Clipboard.Provider = null;

            _ = new TuiHostView();

            Assert.IsType<MauiClipboard>(Clipboard.Provider);
        }
        finally
        {
            Clipboard.Provider = previous;
        }
    }

    [Fact]
    public void TuiHostView_DoesNotReplaceAnExistingProvider()
    {
        MauiTestEnvironment.Ensure();
        var previous = Clipboard.Provider;
        try
        {
            var existing = new FakeClipboard();
            Clipboard.Provider = existing;

            _ = new TuiHostView();

            Assert.Same(existing, Clipboard.Provider);
        }
        finally
        {
            Clipboard.Provider = previous;
        }
    }

    [Fact]
    public void SetText_OnThePlainNet10Build_ThrowsFromMainThread_AndTheServiceKeepsItsBuffer()
    {
        // MainThread.BeginInvokeOnMainThread has no implementation outside a platform head;
        // the Clipboard service treats provider failures as best-effort, so text controls
        // still copy and paste in-process.
        var thrown = Assert.ThrowsAny<NotImplementedException>(() => new MauiClipboard().SetText("x"));
        Assert.Equal("NotImplementedInReferenceAssemblyException", thrown.GetType().Name);

        var previous = Clipboard.Provider;
        try
        {
            Clipboard.Provider = new MauiClipboard();
            Clipboard.SetText("kept in buffer");

            Assert.Equal("kept in buffer", Clipboard.GetText());
        }
        finally
        {
            Clipboard.Provider = previous;
        }
    }
}
