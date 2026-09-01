using Microsoft.JSInterop;
using Moq;
using Tedd.TUI;
using Tedd.TUI.Platform.Blazor;

namespace Tedd.TUI.Platform.Blazor.Tests;

[Collection("ClipboardRegistration")]
public sealed class BlazorClipboardRegistrationTests : IDisposable
{
    private readonly IClipboard? _originalProvider = Clipboard.Provider;

    public void Dispose() => Clipboard.Provider = _originalProvider;

    [Fact]
    public void DomRenderer_DoesNotRegisterBrowserClipboard_DuringPrerenderConstruction()
    {
        Clipboard.Provider = null;
        var js = new Mock<IJSRuntime>();

        _ = new DomRenderer(js.Object);

        Assert.Null(Clipboard.Provider);
    }

    [Fact]
    public async Task DomRenderer_RegistersBrowserClipboard_WhenInitializedInteractively()
    {
        Clipboard.Provider = null;
        var js = new Mock<IJSRuntime>();
        var renderer = new DomRenderer(js.Object);

        await renderer.InitAsync(80, 25);
        Clipboard.SetText("copied text");

        Assert.IsType<BlazorClipboard>(Clipboard.Provider);
        Assert.Contains(js.Invocations, invocation =>
            Equals(invocation.Arguments[0], "navigator.clipboard.writeText") &&
            invocation.Arguments[1] is object?[] { Length: 1 } args &&
            Equals(args[0], "copied text"));
    }

    [Fact]
    public void DomRenderer_WithoutJsRuntime_DoesNotReplaceClipboard()
    {
        var existing = new StubClipboard();
        Clipboard.Provider = existing;

        _ = new DomRenderer();

        Assert.Same(existing, Clipboard.Provider);
    }

    private sealed class StubClipboard : IClipboard
    {
        public string? GetText() => null;
        public void SetText(string text) { }
    }
}

[CollectionDefinition("ClipboardRegistration", DisableParallelization = true)]
public sealed class ClipboardRegistrationCollection;
