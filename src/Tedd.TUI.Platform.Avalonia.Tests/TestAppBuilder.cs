using Avalonia;
using Avalonia.Headless;
using Avalonia.Platform;
using Avalonia.Themes.Fluent;

// The headless xunit adapter starts one Avalonia application per test assembly from this
// builder and runs every [AvaloniaFact]/[AvaloniaTheory] on its dispatcher thread.
[assembly: AvaloniaTestApplication(typeof(Tedd.TUI.Platform.Avalonia.Tests.TestAppBuilder))]

// The UI tests share process-wide state (the single headless dispatcher, the static
// Tedd.TUI.Clipboard provider registration), so the collections run one after another.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Tedd.TUI.Platform.Avalonia.Tests;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<TestApp>()
            // Real Skia rendering, so CaptureRenderedFrame returns the pixels TuiHostControl painted.
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions
            {
                UseHeadlessDrawing = false,
                FrameBufferFormat = PixelFormat.Bgra8888,
            });
}

public sealed class TestApp : Application
{
    public override void Initialize()
    {
        // A code-only application has no theme; without one the headless Window has no
        // template and presents nothing (the same note as HumanTests' AvaloniaTarget).
        Styles.Add(new FluentTheme());
    }
}
