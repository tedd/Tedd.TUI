using SkiaSharp;
using Tedd.TUI.Platform.Maui.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.Maui.Tests;

/// <summary>
/// How <see cref="TuiHostView"/> resolves what it hosts: <c>Window</c> beats <c>Xaml</c> beats
/// <c>Source</c>, markup binds against <c>Controller</c>, and broken input never throws out of
/// a bindable property setter or a paint.
/// </summary>
public class TuiHostViewContentTests
{
    private sealed class ClickController
    {
        public int Clicks;
        public void OnGo() => Clicks++;
    }

    private static string WriteTempXaml(string markup, string? directory = null)
    {
        var path = Path.Combine(directory ?? Path.GetTempPath(), $"tui_maui_host_{Guid.NewGuid():N}.xaml");
        File.WriteAllText(path, markup);
        return path;
    }

    [Fact]
    public void ExplicitWindow_IsTheHostedWindow()
    {
        MauiTestEnvironment.Ensure();
        var window = new TuiWindow { Content = new TextBlock { Text = "explicit" } };
        var view = new TuiHostView { Window = window };

        Assert.Same(window, view.HostedWindow);
    }

    [Fact]
    public void NoContent_StillYieldsAnImplicitEmptyWindow()
    {
        MauiTestEnvironment.Ensure();
        var view = new TuiHostView();

        Assert.NotNull(view.HostedWindow);
        Assert.Null(view.HostedWindow.Content);
    }

    [Fact]
    public void Xaml_LoadsInlineMarkupAsTheWindowContent()
    {
        MauiTestEnvironment.Ensure();
        var view = new TuiHostView { Xaml = "<TextBlock Text='inline' />" };

        var text = Assert.IsType<TextBlock>(view.HostedWindow.Content);
        Assert.Equal("inline", text.Text);
    }

    [Fact]
    public void Xaml_WithATuiWindowRoot_HostsThatWindowDirectly()
    {
        MauiTestEnvironment.Ensure();
        var view = new TuiHostView { Xaml = "<TuiWindow><TextBlock Text='root' /></TuiWindow>" };

        var text = Assert.IsType<TextBlock>(view.HostedWindow.Content);
        Assert.Equal("root", text.Text);
    }

    [Fact]
    public void Window_TakesPrecedenceOverXaml()
    {
        MauiTestEnvironment.Ensure();
        var window = new TuiWindow { Content = new TextBlock { Text = "explicit" } };
        var view = new TuiHostView { Xaml = "<TextBlock Text='inline' />", Window = window };

        Assert.Same(window, view.HostedWindow);
        Assert.Equal("explicit", Assert.IsType<TextBlock>(view.HostedWindow.Content).Text);
    }

    [Fact]
    public void Xaml_TakesPrecedenceOverSource()
    {
        MauiTestEnvironment.Ensure();
        var path = WriteTempXaml("<TextBlock Text='from file' />");
        try
        {
            var view = new TuiHostView { Source = path, Xaml = "<TextBlock Text='inline' />" };

            Assert.Equal("inline", Assert.IsType<TextBlock>(view.HostedWindow.Content).Text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ClearingTheWindow_FallsBackToXaml()
    {
        MauiTestEnvironment.Ensure();
        var view = new TuiHostView { Xaml = "<TextBlock Text='inline' />", Window = new TuiWindow() };

        view.Window = null;

        Assert.Equal("inline", Assert.IsType<TextBlock>(view.HostedWindow.Content).Text);
    }

    [Fact]
    public void Source_LoadsAnAbsoluteXamlFile()
    {
        MauiTestEnvironment.Ensure();
        var path = WriteTempXaml("<TextBlock Text='from file' />");
        try
        {
            var view = new TuiHostView { Source = path };

            Assert.Equal("from file", Assert.IsType<TextBlock>(view.HostedWindow.Content).Text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Source_ResolvesRelativePathsAgainstTheApplicationBaseDirectory()
    {
        MauiTestEnvironment.Ensure();
        var path = WriteTempXaml("<TextBlock Text='beside the app' />", AppContext.BaseDirectory);
        try
        {
            var view = new TuiHostView { Source = Path.GetFileName(path) };

            Assert.Equal("beside the app", Assert.IsType<TextBlock>(view.HostedWindow.Content).Text);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Source_MissingFile_LeavesAnEmptyWindow_AndPaintingDoesNotThrow()
    {
        var view = new TuiHostView { Source = Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.xaml") };
        using var host = new HeadlessHost(view);

        Assert.NotNull(view.HostedWindow);
        Assert.Null(view.HostedWindow.Content);
        host.Paint(); // draws the error text instead of throwing
    }

    [Fact]
    public void InvalidXaml_StillYieldsAHostedWindow_AndNothingEscapesThePropertySetterOrThePaint()
    {
        var view = new TuiHostView();
        using var host = new HeadlessHost(view, 800, 120);

        view.Xaml = "<Not-Valid-Xaml<"; // setter must not throw

        Assert.NotNull(view.HostedWindow);
        Assert.Null(view.HostedWindow.Content);

        // The first paint resolves the window (and records the load error); the host only
        // switches to its error text on the following paint, so paint twice before looking.
        host.Paint();
        var frame = host.Paint();

        bool orangeInk = false;
        for (int y = 0; y < (int)(host.CellHeight * 2) && !orangeInk; y++)
            for (int x = 0; x < frame.Width && !orangeInk; x++)
            {
                var p = frame.GetPixel(x, y);
                orangeInk = p.Red > 180 && p.Green < 140 && p.Blue < 80; // DrawError paints #FF4500 text
            }
        Assert.True(orangeInk, "expected the load error to be painted in orange on the first line");
    }

    [Fact]
    public void Controller_BindsMarkupEventHandlers_SoTappingTheButtonRunsTheControllerMethod()
    {
        var controller = new ClickController();
        var view = new TuiHostView { Controller = controller, Xaml = "<Button Content='Go' Click='OnGo' />" };
        using var host = new HeadlessHost(view);
        host.Paint();

        var button = Assert.IsType<Button>(view.HostedWindow.Content);
        var (x, y) = host.FindCell(button);
        host.Tap(host.CellCenter(x, y));

        Assert.Equal(1, controller.Clicks);
    }

    [Fact]
    public void Controller_SetAfterXaml_RebindsTheMarkup()
    {
        var controller = new ClickController();
        var view = new TuiHostView { Xaml = "<Button Content='Go' Click='OnGo' />" };
        _ = view.HostedWindow; // resolve once without a controller
        view.Controller = controller;
        using var host = new HeadlessHost(view);
        host.Paint();

        var button = Assert.IsType<Button>(view.HostedWindow.Content);
        host.Tap(host.CellCenter(host.FindCell(button).X, host.FindCell(button).Y));

        Assert.Equal(1, controller.Clicks);
    }

    [Fact]
    public void ChangingContent_RaisesNoExceptionWhenNoHandlerIsAttached()
    {
        // InvalidateSurface() and the dispatcher round-trip must be no-ops without a platform view.
        MauiTestEnvironment.Ensure();
        var view = new TuiHostView();
        view.Xaml = "<TextBlock Text='one' />";
        view.Window = new TuiWindow();
        view.Window = null;
        view.Source = null;
        view.FontSize = 20;
        view.FontFamily = "Consolas";

        Assert.NotNull(view.HostedWindow);
    }
}
