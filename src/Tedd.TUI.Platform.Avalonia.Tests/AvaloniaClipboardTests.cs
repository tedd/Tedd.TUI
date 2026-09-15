using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure;
using AvTopLevel = Avalonia.Controls.TopLevel;

namespace Tedd.TUI.Platform.Avalonia.Tests;

/// <summary>
/// The clipboard bridge. The headless platform has no system clipboard to round-trip
/// through, so these check what is deterministic: registration with the Tedd.TUI clipboard
/// service, the buffer fallback and that writes never throw.
/// </summary>
public class AvaloniaClipboardTests
{
    [AvaloniaFact]
    public void AttachingTheHost_RegistersTheAvaloniaClipboardProvider()
    {
        Clipboard.Provider = null;
        using var fixture = new HeadlessTuiHost(new TuiWindow(), 10, 3);

        Assert.IsType<AvaloniaClipboard>(Clipboard.Provider);
    }

    [AvaloniaFact]
    public void TheFirstRegisteredProvider_SurvivesFurtherHosts()
    {
        Clipboard.Provider = null;
        using var first = new HeadlessTuiHost(new TuiWindow(), 10, 3);
        var provider = Clipboard.Provider;
        Assert.NotNull(provider);

        using var second = new HeadlessTuiHost(new TuiWindow(), 10, 3);

        Assert.Same(provider, Clipboard.Provider);
    }

    [AvaloniaFact]
    public void ClipboardService_RoundTripsThroughItsBuffer_WithTheAvaloniaProviderRegistered()
    {
        Clipboard.Provider = null;
        using var fixture = new HeadlessTuiHost(new TuiWindow(), 10, 3);
        Assert.IsType<AvaloniaClipboard>(Clipboard.Provider);

        Clipboard.SetText("copied text");
        Dispatcher.UIThread.RunJobs(); // runs the posted Avalonia write

        Assert.Equal("copied text", Clipboard.GetText());
    }

    [AvaloniaFact]
    public void GetText_ReturnsNull_SoTheServiceFallsBackToItsBuffer()
    {
        var clipboard = new AvaloniaClipboard(() => null);

        Assert.Null(clipboard.GetText());
    }

    [AvaloniaFact]
    public void SetText_WithoutATopLevel_DoesNotThrow()
    {
        var clipboard = new AvaloniaClipboard(() => null);

        var exception = Record.Exception(() =>
        {
            clipboard.SetText("hello");
            Dispatcher.UIThread.RunJobs();
        });

        Assert.Null(exception);
    }

    [AvaloniaFact]
    public void SetText_WhenTheResolverThrows_IsSwallowed()
    {
        var clipboard = new AvaloniaClipboard(() => throw new InvalidOperationException("no clipboard"));

        var exception = Record.Exception(() =>
        {
            clipboard.SetText("hello");
            Dispatcher.UIThread.RunJobs();
        });

        Assert.Null(exception);
    }

    [AvaloniaFact]
    public void SetText_WithTheHeadlessTopLevelClipboard_DoesNotThrow()
    {
        using var fixture = new HeadlessTuiHost(new TuiWindow(), 10, 3);
        var clipboard = new AvaloniaClipboard(() => AvTopLevel.GetTopLevel(fixture.Host)?.Clipboard);

        var exception = Record.Exception(() =>
        {
            clipboard.SetText("hello");
            Dispatcher.UIThread.RunJobs();
        });

        Assert.Null(exception);
    }

    [AvaloniaFact]
    public void SetText_Null_IsTreatedAsEmpty()
    {
        var clipboard = new AvaloniaClipboard(() => null);

        var exception = Record.Exception(() =>
        {
            clipboard.SetText(null!);
            Dispatcher.UIThread.RunJobs();
        });

        Assert.Null(exception);
    }
}
