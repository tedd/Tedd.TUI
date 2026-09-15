using System.IO;
using Tedd.TUI.Platform.Wpf.Tests.TestInfrastructure;

// Inside the Tedd.TUI.* namespace the TUI types win name lookups; alias the colliding
// WPF types explicitly, as TuiHostElement does.
using WpfColor = System.Windows.Media.Color;

namespace Tedd.TUI.Platform.Wpf.Tests;

/// <summary>
/// Content sources (<c>Window</c> / <c>Xaml</c> / <c>Source</c>), controller binding of
/// loaded markup, and load-error handling.
/// </summary>
public class TuiHostElementContentTests
{
    private const string XamlNs = "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
    private static readonly WpfColor OrangeRed = WpfColor.FromRgb(255, 69, 0); // DrawErrorText brush

    /// <summary>A TUI XAML file on disk for the lifetime of a test.</summary>
    private sealed class TempXaml : IDisposable
    {
        public TempXaml(string markup, string? directory = null)
        {
            FileName = $"tui-wpf-tests-{Guid.NewGuid():N}.xaml";
            Path = System.IO.Path.Combine(directory ?? System.IO.Path.GetTempPath(), FileName);
            File.WriteAllText(Path, markup);
        }

        public string FileName { get; }
        public string Path { get; }

        public void Dispose()
        {
            try { File.Delete(Path); } catch { /* best effort */ }
        }
    }

    private sealed class ClickController
    {
        public int Clicks;
#pragma warning disable CS0649 // assigned by XamlLoader through reflection (x:Name injection)
        public Button? Go;
        public TextBox? Input;
#pragma warning restore CS0649

        private void OnGo(object sender, RoutedEventArgs e) => Clicks++;
    }

    private const string ButtonMarkup = $$"""
        <TuiWindow {{XamlNs}}>
          <StackPanel>
            <Button x:Name="Go" Content="Go" Click="OnGo"/>
            <TextBox x:Name="Input" Width="10"/>
          </StackPanel>
        </TuiWindow>
        """;

    private static void Click(TuiWindow window, int x, int y)
    {
        window.ProcessMouse(new MouseEventArgs(UIElement.MouseDownEvent) { GlobalX = x, GlobalY = y });
        window.ProcessMouse(new MouseEventArgs(UIElement.MouseUpEvent) { GlobalX = x, GlobalY = y });
    }

    /// <summary>True when the error brush shows up anywhere in the top-left text area.</summary>
    private static bool HasErrorInk(HostFrame frame) =>
        frame.Fraction(HostFrame.Region(0, 0, Math.Min(frame.Width, 200), Math.Min(frame.Height, 48)), OrangeRed, tolerance: 48) > 0;

    [Fact]
    public void Window_TakesPrecedenceOverXaml_WhichTakesPrecedenceOverSource()
    {
        StaTest.Run(() =>
        {
            using var file = new TempXaml("<TuiWindow><TextBlock Text=\"from-source\"/></TuiWindow>");
            var explicitWindow = new TuiWindow { Content = new TextBlock { Text = "from-window" } };

            var host = new TuiHostElement
            {
                Window = explicitWindow,
                Xaml = "<TuiWindow><TextBlock Text=\"from-xaml\"/></TuiWindow>",
                Source = file.Path
            };
            Assert.Same(explicitWindow, host.HostedWindow);

            host.Window = null;
            var fromXaml = host.HostedWindow;
            Assert.NotSame(explicitWindow, fromXaml);
            Assert.Equal("from-xaml", Assert.IsType<TextBlock>(fromXaml.Content).Text);

            host.Xaml = null;
            var fromSource = host.HostedWindow;
            Assert.NotSame(fromXaml, fromSource);
            Assert.Equal("from-source", Assert.IsType<TextBlock>(fromSource.Content).Text);

            host.Source = null;
            var empty = host.HostedWindow;
            Assert.NotSame(fromSource, empty);
            Assert.Null(empty.Content);
        });
    }

    [Fact]
    public void HostedWindow_WithoutAnyContentSource_IsAnEmptyWindowThatStillRenders()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement();
            var window = host.HostedWindow;

            Assert.NotNull(window);
            Assert.Null(window.Content);
            Assert.Same(window, host.HostedWindow); // created once, then reused

            var frame = HostRender.RenderCells(host, 10, 3);
            Assert.False(HasErrorInk(frame));
            Assert.Equal(10, host.Columns);
        });
    }

    [Fact]
    public void Xaml_WindowRoot_IsHostedDirectly()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Xaml = "<TuiWindow><TextBlock Text=\"hi\"/></TuiWindow>" };

            var window = host.HostedWindow;
            Assert.Equal("hi", Assert.IsType<TextBlock>(window.Content).Text);
            Assert.Same(window, host.HostedWindow);
        });
    }

    [Fact]
    public void Xaml_NonWindowRoot_IsWrappedInAHostedWindow()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Xaml = "<TextBlock Text=\"bare\"/>" };

            var window = host.HostedWindow;
            var text = Assert.IsType<TextBlock>(window.Content);
            Assert.Equal("bare", text.Text);
            Assert.Same(window, text.Parent);
        });
    }

    [Fact]
    public void Xaml_EventAttributes_BindToTheController_AndFireWhenClickedThroughTheHostedWindow()
    {
        StaTest.Run(() =>
        {
            var controller = new ClickController();
            var host = new TuiHostElement { Xaml = ButtonMarkup, Controller = controller };
            HostRender.RenderCells(host, 20, 8); // lays the TUI tree out so hit testing works

            // The button sizes to "Go" plus its frame: cells (0..3, 0..2). Click inside it.
            Click(host.HostedWindow, 1, 1);
            Assert.Equal(1, controller.Clicks);

            // A click well outside the button does nothing.
            Click(host.HostedWindow, 15, 6);
            Assert.Equal(1, controller.Clicks);
        });
    }

    [Fact]
    public void Xaml_NamedElements_AreInjectedIntoControllerFields()
    {
        StaTest.Run(() =>
        {
            var controller = new ClickController();
            var host = new TuiHostElement { Xaml = ButtonMarkup, Controller = controller };

            var window = host.HostedWindow;
            var panel = Assert.IsType<StackPanel>(window.Content);
            Assert.NotNull(controller.Go);
            Assert.NotNull(controller.Input);
            Assert.Same(panel.Children[0], controller.Go);
            Assert.Same(panel.Children[1], controller.Input);
            Assert.Equal("Go", controller.Go.Name);
            Assert.Equal("Input", controller.Input.Name);
        });
    }

    [Fact]
    public void ChangingTheController_ReloadsTheMarkupAgainstTheNewController()
    {
        StaTest.Run(() =>
        {
            var first = new ClickController();
            var second = new ClickController();
            var host = new TuiHostElement { Xaml = ButtonMarkup, Controller = first };

            HostRender.RenderCells(host, 20, 8);
            var firstWindow = host.HostedWindow;
            Click(firstWindow, 1, 1);
            Assert.Equal(1, first.Clicks);

            host.Controller = second;
            HostRender.RenderCells(host, 20, 8);
            var secondWindow = host.HostedWindow;
            Assert.NotSame(firstWindow, secondWindow);
            Assert.NotNull(second.Go);
            Assert.NotSame(first.Go, second.Go);

            Click(secondWindow, 1, 1);
            Assert.Equal(1, second.Clicks);
            Assert.Equal(1, first.Clicks);
        });
    }

    [Fact]
    public void Source_LoadsAnAbsoluteFilePath()
    {
        StaTest.Run(() =>
        {
            using var file = new TempXaml("<TuiWindow><TextBlock Text=\"from-file\"/></TuiWindow>");
            var host = new TuiHostElement { Source = file.Path };

            Assert.Equal("from-file", Assert.IsType<TextBlock>(host.HostedWindow.Content).Text);
            Assert.False(HasErrorInk(HostRender.RenderCells(host, 20, 4)));
        });
    }

    [Fact]
    public void Source_ResolvesABareFileNameAgainstTheApplicationBaseDirectory()
    {
        StaTest.Run(() =>
        {
            using var file = new TempXaml("<TuiWindow><TextBlock Text=\"from-base\"/></TuiWindow>", AppContext.BaseDirectory);
            var host = new TuiHostElement { Source = file.FileName };

            Assert.Equal("from-base", Assert.IsType<TextBlock>(host.HostedWindow.Content).Text);
        });
    }

    [Fact]
    public void Source_MissingFile_PaintsAnErrorInsteadOfThrowing()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Source = $"tui-wpf-tests-missing-{Guid.NewGuid():N}.xaml" };

            var frame = HostRender.RenderCells(host, 40, 6); // must not throw
            Assert.NotNull(host.HostedWindow);
            Assert.Null(host.HostedWindow.Content);
            Assert.True(HasErrorInk(frame), "the load error should be painted in the error colour");
        });
    }

    [Fact]
    public void BrokenXaml_PaintsAnErrorInsteadOfThrowing()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Xaml = "<Not-Valid-Xaml<" };

            var frame = HostRender.RenderCells(host, 40, 6); // must not throw
            Assert.NotNull(host.HostedWindow);
            Assert.Null(host.HostedWindow.Content);
            Assert.True(HasErrorInk(frame), "the load error should be painted in the error colour");
        });
    }

    [Fact]
    public void UnknownElementInXaml_PaintsAnErrorInsteadOfThrowing()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Xaml = "<TuiWindow><NoSuchControl/></TuiWindow>" };

            var frame = HostRender.RenderCells(host, 40, 6);
            Assert.Null(host.HostedWindow.Content);
            Assert.True(HasErrorInk(frame));
        });
    }

    [Fact]
    public void ReplacingBrokenXaml_ClearsTheErrorAndRendersTheNewContent()
    {
        StaTest.Run(() =>
        {
            var host = new TuiHostElement { Xaml = "<Not-Valid-Xaml<" };
            Assert.True(HasErrorInk(HostRender.RenderCells(host, 40, 6)));

            host.Xaml = "<TuiWindow><TextBlock Text=\"fixed\" Foreground=\"White\"/></TuiWindow>";
            var frame = HostRender.RenderCells(host, 40, 6);

            Assert.False(HasErrorInk(frame));
            Assert.Equal("fixed", Assert.IsType<TextBlock>(host.HostedWindow.Content).Text);
            var black = WpfColor.FromRgb(0, 0, 0);
            var white = WpfColor.FromRgb(255, 255, 255);
            Assert.True(frame.Coverage(frame.Cell(0, 0), black, white) >= 0.05, "the new text should be drawn");
        });
    }

    [Fact]
    public void FirstRender_GivesTheHostedWindowItsInitialFocus()
    {
        StaTest.Run(() =>
        {
            var first = new TextBox { Width = 8 };
            var second = new TextBox { Width = 8 };
            var panel = new StackPanel();
            panel.Children.Add(first);
            panel.Children.Add(second);
            var host = new TuiHostElement { Window = new TuiWindow { Content = panel } };

            Assert.False(first.IsFocused);
            HostRender.RenderCells(host, 20, 5);

            Assert.True(first.IsFocused);
            Assert.False(second.IsFocused);
        });
    }
}
