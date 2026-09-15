using System.Windows.Input;
using System.Windows.Interop;
using Tedd.TUI.Platform.Wpf.Tests.TestInfrastructure;

// Inside the Tedd.TUI.* namespace the TUI types win name lookups; alias the colliding
// WPF types explicitly, as TuiHostElement does.
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Tedd.TUI.Platform.Wpf.Tests;

/// <summary>
/// Routes real WPF keyboard events through <see cref="TuiHostElement"/>'s KeyDown /
/// TextInput handlers. The element is made the root visual of a hidden
/// <see cref="HwndSource"/> only because WPF key events need a presentation source;
/// no window is ever shown and no real key is pressed.
/// </summary>
public class TuiHostElementKeyboardTests
{
    private const int WS_POPUP = unchecked((int)0x80000000);

    /// <summary>Attaches the host to a hidden HWND and runs the first layout/render pass (which gives the TUI its initial focus).</summary>
    private static HwndSource Attach(TuiHostElement host)
    {
        var parameters = new HwndSourceParameters("Tedd.TUI.Platform.Wpf.Tests", 480, 320)
        {
            WindowStyle = WS_POPUP // without WS_VISIBLE the window never appears
        };
        var source = new HwndSource(parameters) { RootVisual = host };

        StaTest.Pump();
        host.UpdateLayout();
        Assert.True(host.Columns > 0, "the host must have rendered once before input is routed");
        return source;
    }

    private static WpfKeyEventArgs KeyDown(HwndSource source, Key key) =>
        new(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = Keyboard.KeyDownEvent };

    private static TextCompositionEventArgs TextInput(TuiHostElement host, string text) =>
        new(Keyboard.PrimaryDevice, new TextComposition(InputManager.Current, host, text))
        {
            RoutedEvent = TextCompositionManager.TextInputEvent
        };

    [Fact]
    public void EnterKeyDown_WithClickModePress_ClicksTheFocusedButton()
    {
        StaTest.Run(() =>
        {
            int clicks = 0;
            // ClickMode.Press fires on the key press itself. (The default ClickMode.Release
            // waits for a KeyUp, which this host never forwards — see the test report.)
            var button = new Button { Content = "OK", ClickMode = ClickMode.Press };
            button.Click += (_, _) => clicks++;
            var host = new TuiHostElement { Window = new TuiWindow { Content = button } };
            using var source = Attach(host);
            Assert.True(button.IsFocused);

            var enter = KeyDown(source, Key.Enter);
            host.RaiseEvent(enter);

            Assert.True(enter.Handled);
            Assert.Equal(1, clicks);
        });
    }

    [Fact]
    public void EnterKeyDown_WithDefaultClickMode_ClicksAndReleasesTheFocusedButton()
    {
        StaTest.Run(() =>
        {
            var button = new Button { Content = "OK" };
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            var host = new TuiHostElement { Window = new TuiWindow { Content = button } };
            using var source = Attach(host);
            Assert.False(button.IsPressed);

            // ButtonBase arms on KeyDown and clicks on KeyUp; the host delivers both for
            // one WPF key press, so the button is clicked and released again.
            host.RaiseEvent(KeyDown(source, Key.Enter));

            Assert.Equal(1, clicks);
            Assert.False(button.IsPressed);
        });
    }

    [Fact]
    public void TextInput_TypesIntoTheFocusedTextBox()
    {
        StaTest.Run(() =>
        {
            var textBox = new TextBox { Width = 15 };
            var host = new TuiHostElement { Window = new TuiWindow { Content = textBox } };
            using var source = Attach(host);
            Assert.True(textBox.IsFocused);

            var typed = TextInput(host, "Hi 5!");
            host.RaiseEvent(typed);

            Assert.True(typed.Handled);
            Assert.Equal("Hi 5!", textBox.Text);
        });
    }

    [Fact]
    public void BackspaceKeyDown_EditsTheFocusedTextBox()
    {
        StaTest.Run(() =>
        {
            var textBox = new TextBox { Width = 15, Text = "abc" };
            var host = new TuiHostElement { Window = new TuiWindow { Content = textBox } };
            using var source = Attach(host);

            var backspace = KeyDown(source, Key.Back);
            host.RaiseEvent(backspace);

            Assert.True(backspace.Handled);
            Assert.Equal("ab", textBox.Text);
        });
    }

    [Fact]
    public void ArrowKeysAndTextInput_Cooperate()
    {
        StaTest.Run(() =>
        {
            var textBox = new TextBox { Width = 15 };
            var host = new TuiHostElement { Window = new TuiWindow { Content = textBox } };
            using var source = Attach(host);

            host.RaiseEvent(TextInput(host, "ac"));
            host.RaiseEvent(KeyDown(source, Key.Left));
            host.RaiseEvent(TextInput(host, "b"));
            Assert.Equal("abc", textBox.Text);

            // Caret is after 'b'; two steps left puts it at the start, Delete removes 'a'.
            host.RaiseEvent(KeyDown(source, Key.Left));
            host.RaiseEvent(KeyDown(source, Key.Left));
            host.RaiseEvent(KeyDown(source, Key.Delete));
            Assert.Equal("bc", textBox.Text);

            host.RaiseEvent(KeyDown(source, Key.Right));
            host.RaiseEvent(KeyDown(source, Key.Right));
            host.RaiseEvent(TextInput(host, "d"));
            Assert.Equal("bcd", textBox.Text);
        });
    }

    [Fact]
    public void PlainLetterKeyDown_IsLeftForTextInput()
    {
        StaTest.Run(() =>
        {
            var textBox = new TextBox { Width = 15 };
            var host = new TuiHostElement { Window = new TuiWindow { Content = textBox } };
            using var source = Attach(host);

            // Without Ctrl/Alt a printable key must not be delivered from KeyDown: the
            // translated character arrives through TextInput instead.
            var letter = KeyDown(source, Key.A);
            host.RaiseEvent(letter);

            Assert.False(letter.Handled);
            Assert.Equal("", textBox.Text);
        });
    }

    [Fact]
    public void ControlCharactersInTextInput_AreDropped()
    {
        StaTest.Run(() =>
        {
            var textBox = new TextBox { Width = 15 };
            var host = new TuiHostElement { Window = new TuiWindow { Content = textBox } };
            using var source = Attach(host);

            // Enter/Tab/Backspace also surface as TextInput ("\r", "\t", "\b"); those were
            // already delivered from KeyDown and must not become text.
            host.RaiseEvent(TextInput(host, "\r"));
            host.RaiseEvent(TextInput(host, "\t"));
            host.RaiseEvent(TextInput(host, "\b"));
            host.RaiseEvent(TextInput(host, "\x7f"));
            Assert.Equal("", textBox.Text);

            host.RaiseEvent(TextInput(host, "a\rb"));
            Assert.Equal("ab", textBox.Text);
        });
    }

    [Fact]
    public void TabKeyDown_MovesFocusToTheNextControl()
    {
        StaTest.Run(() =>
        {
            var first = new TextBox { Width = 8 };
            var second = new TextBox { Width = 8 };
            var panel = new StackPanel();
            panel.Children.Add(first);
            panel.Children.Add(second);
            var host = new TuiHostElement { Window = new TuiWindow { Content = panel } };
            using var source = Attach(host);
            Assert.True(first.IsFocused);

            var tab = KeyDown(source, Key.Tab);
            host.RaiseEvent(tab);

            Assert.True(tab.Handled);
            Assert.False(first.IsFocused);
            Assert.True(second.IsFocused);

            host.RaiseEvent(TextInput(host, "x"));
            Assert.Equal("", first.Text);
            Assert.Equal("x", second.Text);
        });
    }

    [Fact]
    public void KeyDown_BeforeAnyRender_IsIgnored()
    {
        StaTest.Run(() =>
        {
            var button = new Button { Content = "OK", ClickMode = ClickMode.Press };
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            var host = new TuiHostElement { Window = new TuiWindow { Content = button } };

            // A presentation source is needed to build the event, but the host is never
            // laid out or rendered, so it has no attached window and nothing to focus.
            var parameters = new HwndSourceParameters("Tedd.TUI.Platform.Wpf.Tests", 100, 100) { WindowStyle = WS_POPUP };
            using var source = new HwndSource(parameters);

            var enter = KeyDown(source, Key.Enter);
            host.RaiseEvent(enter);

            Assert.False(enter.Handled);
            Assert.Equal(0, clicks);
        });
    }
}
