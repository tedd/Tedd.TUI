using Avalonia.Headless.XUnit;
using Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure;
using static Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure.Scenes;

namespace Tedd.TUI.Platform.Avalonia.Tests;

/// <summary>How the host resolves its content from Window, Xaml and Source.</summary>
public class TuiHostControlContentTests
{
    private const string InlineXaml = "<TuiWindow><TextBlock Text=\"inline\"/></TuiWindow>";
    private const string FileXaml = "<TuiWindow><TextBlock Text=\"file\"/></TuiWindow>";

    private static string WriteTempXaml(string xaml)
    {
        var path = Path.Combine(Path.GetTempPath(), $"tui-avalonia-{Guid.NewGuid():N}.xaml");
        File.WriteAllText(path, xaml);
        return path;
    }

    private static string TextOf(TuiWindow window) => Assert.IsType<TextBlock>(window.Content).Text;

    private sealed class Controller
    {
        public Button? Go = null; // injected by x:Name
        public int Calls;

        private void OnGo(object sender, RoutedEventArgs e) => Calls++;
    }

    [AvaloniaFact]
    public void Window_BeatsXaml_WhichBeatsSource()
    {
        var path = WriteTempXaml(FileXaml);
        try
        {
            var explicitWindow = new TuiWindow();
            var host = new TuiHostControl { Window = explicitWindow, Xaml = InlineXaml, Source = path };
            Assert.Same(explicitWindow, host.HostedWindow);

            host.Window = null;
            Assert.NotSame(explicitWindow, host.HostedWindow);
            Assert.Equal("inline", TextOf(host.HostedWindow));

            host.Xaml = null;
            Assert.Equal("file", TextOf(host.HostedWindow));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public void Source_LoadsTheXamlFile()
    {
        var path = WriteTempXaml(FileXaml);
        try
        {
            var host = new TuiHostControl { Source = path };

            Assert.Equal("file", TextOf(host.HostedWindow));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [AvaloniaFact]
    public void ChangingXaml_ReloadsTheHostedWindow()
    {
        var host = new TuiHostControl { Xaml = InlineXaml };
        var first = host.HostedWindow;
        Assert.Equal("inline", TextOf(first));

        host.Xaml = "<TuiWindow><TextBlock Text=\"second\"/></TuiWindow>";

        Assert.NotSame(first, host.HostedWindow);
        Assert.Equal("second", TextOf(host.HostedWindow));
    }

    [AvaloniaFact]
    public void NoContent_HostsAnEmptyWindow()
    {
        var host = new TuiHostControl();

        Assert.NotNull(host.HostedWindow);
        Assert.Null(host.HostedWindow.Content);
        Assert.Same(host.HostedWindow, host.HostedWindow);
    }

    [AvaloniaFact]
    public void Xaml_BindsControllerFields_AndHostedClicksRunControllerMethods()
    {
        const string xaml = """
            <StackPanel xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <TextBlock Text="Press:"/>
              <Button x:Name="Go" Content="Go" Click="OnGo"/>
            </StackPanel>
            """;
        var controller = new Controller();
        var host = new TuiHostControl { Xaml = xaml, Controller = controller };
        using var fixture = new HeadlessTuiHost(host, 20, 6);

        Assert.NotNull(controller.Go);
        Assert.Equal("Go", controller.Go!.Content);
        Assert.IsType<StackPanel>(fixture.Host.HostedWindow.Content);

        fixture.Click(fixture.CenterOf(controller.Go, 1, 1));

        Assert.Equal(1, controller.Calls);
    }

    [AvaloniaFact]
    public void InvalidXaml_IsDrawnAsAnErrorInsteadOfThrowing()
    {
        var host = new TuiHostControl { Xaml = "<Not-Valid-Xaml<" };
        using var fixture = new HeadlessTuiHost(host, 40, 4);

        fixture.Capture(); // layout and the first render must not throw

        Assert.NotNull(fixture.Host.HostedWindow);
        Assert.Null(fixture.Host.HostedWindow.Content);
        AssertErrorTextIsPainted(CaptureRepaint(fixture));
    }

    [AvaloniaFact]
    public void MissingSourceFile_IsDrawnAsAnErrorInsteadOfThrowing()
    {
        var host = new TuiHostControl { Source = $"missing-{Guid.NewGuid():N}.xaml" };
        using var fixture = new HeadlessTuiHost(host, 40, 4);

        fixture.Capture();

        Assert.NotNull(fixture.Host.HostedWindow);
        Assert.Null(fixture.Host.HostedWindow.Content);
        AssertErrorTextIsPainted(CaptureRepaint(fixture));
    }

    /// <summary>
    /// Captures the frame after one more repaint. The host only learns about a load error
    /// while rendering the frame that resolves the window (LoadError is checked before
    /// RenderFrame), so the message appears from the following repaint on.
    /// </summary>
    private static PixelFrame CaptureRepaint(HeadlessTuiHost fixture)
    {
        fixture.Host.InvalidateVisual();
        return fixture.Capture();
    }

    [AvaloniaFact]
    public void ReplacingTheWindow_SwapsTheHostedContentOnScreen()
    {
        var a = new TuiWindow { Content = new TextBlock { Text = "AAAA", Foreground = Red } };
        var b = new TuiWindow { Content = new TextBlock { Text = "BBBB", Foreground = Green } };
        using var fixture = new HeadlessTuiHost(a, 10, 3);
        var first = fixture.Capture();
        PixelAssert.Ink(first, 0, 0, Black, Red);

        fixture.Host.Window = b;
        var second = fixture.Capture();

        Assert.Same(b, fixture.Host.HostedWindow);
        PixelAssert.Ink(second, 0, 0, Black, Green);
    }

    /// <summary>The load error is drawn in OrangeRed on the black host: reddish pixels without blue.</summary>
    private static void AssertErrorTextIsPainted(PixelFrame frame)
    {
        int reddish = frame.CountPixels(p => p.R > 120 && p.G < p.R / 2 + 10 && p.B < 40);
        Assert.True(reddish > 20, $"expected the error message to be painted in OrangeRed, found {reddish} reddish pixels");
    }
}
