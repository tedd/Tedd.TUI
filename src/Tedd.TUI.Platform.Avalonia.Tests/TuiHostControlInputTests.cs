using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.Avalonia.Tests;

/// <summary>
/// Input injected through Avalonia's headless window (pointer, wheel, keys, text) and the
/// hosted TUI's reaction to it.
/// </summary>
public class TuiHostControlInputTests
{
    private sealed class Counter
    {
        public int Value;
    }

    private static (TuiWindow Window, Button Button, Counter Clicks) ButtonScene()
    {
        var button = new Button { Content = "OK" };
        var clicks = new Counter();
        button.Click += (_, _) => clicks.Value++;
        return (new TuiWindow { Content = button }, button, clicks);
    }

    // ---------------------------------------------------------------- pointer

    [AvaloniaFact]
    public void Click_OnButtonCell_RaisesClick()
    {
        var (window, button, clicks) = ButtonScene();
        using var fixture = new HeadlessTuiHost(window, 20, 5);

        // The button is a 4x3 box; (1, 1) is the "O" of its label.
        fixture.Click(fixture.CenterOf(button, 1, 1));

        Assert.Equal(1, clicks.Value);
        Assert.True(button.IsFocused);
    }

    [AvaloniaFact]
    public void Click_OutsideTheButton_DoesNotRaiseClick()
    {
        var (window, _, clicks) = ButtonScene();
        using var fixture = new HeadlessTuiHost(window, 20, 5);

        fixture.Click(15, 4);

        Assert.Equal(0, clicks.Value);
    }

    [AvaloniaFact]
    public void RightButton_IsIgnoredByTheHost()
    {
        var (window, button, clicks) = ButtonScene();
        using var fixture = new HeadlessTuiHost(window, 20, 5);
        var point = fixture.CenterOf(button, 1, 1);

        fixture.MouseDown(point, MouseButton.Right);
        fixture.MouseUp(point, MouseButton.Right);

        Assert.Equal(0, clicks.Value);
        Assert.False(button.IsPressed);
    }

    [AvaloniaFact]
    public void Click_FocusesTheHost_SoTypingReachesTheTui()
    {
        var textBox = new TextBox { Width = 12 };
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = textBox }, 20, 5);

        fixture.Click(fixture.CenterOf(textBox));
        Assert.True(fixture.Host.IsFocused);

        fixture.TypeText("ok");

        Assert.Equal("ok", textBox.Text);
    }

    [AvaloniaFact]
    public void Click_OnSliderTrack_SetsTheValueFromTheCell()
    {
        // Width 11 over 0..10 maps cell x directly to the value. Left alignment keeps the
        // track at 11 cells; the UIElement default (Stretch) would widen it to the window.
        var slider = new Slider { Width = 11, Minimum = 0, Maximum = 10, HorizontalAlignment = HorizontalAlignment.Left };
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = slider }, 20, 5);
        Assert.Equal(11, slider.RenderSize.Width);

        fixture.Click(fixture.CenterOf(slider, 7, 0));

        Assert.Equal(7, slider.Value);
        Assert.True(slider.IsFocused);
    }

    [AvaloniaFact]
    public void MouseMove_UpdatesTheHoverState()
    {
        var (window, button, _) = ButtonScene();
        using var fixture = new HeadlessTuiHost(window, 20, 5);

        fixture.MouseMove(fixture.CenterOf(button, 1, 1));
        Assert.True(button.IsMouseOver);

        fixture.MouseMove(fixture.CellCenter(15, 4));
        Assert.False(button.IsMouseOver);
    }

    [AvaloniaFact]
    public void Drag_OnScrollBarThumb_ScrollsTheViewer()
    {
        // 30 rows in a 6-row viewport: Maximum 24, one-cell thumb at row 1 with three cells of
        // travel, so one cell of drag is round(24 / 3) = 8 lines.
        var (window, viewer) = Scenes.ScrollScene();
        using var fixture = new HeadlessTuiHost(window, 12, 6);

        fixture.MouseDown(fixture.CellCenter(11, 1));
        Assert.NotNull(fixture.Host.HostedWindow.CapturedElement);
        Assert.Equal(0, viewer.VerticalOffset);

        fixture.MouseMove(fixture.CellCenter(11, 2));
        Assert.Equal(8, viewer.VerticalOffset);

        fixture.MouseMove(fixture.CellCenter(11, 3));
        Assert.Equal(16, viewer.VerticalOffset);

        fixture.MouseUp(fixture.CellCenter(11, 3));
        Assert.Null(fixture.Host.HostedWindow.CapturedElement);
        Assert.Equal(16, viewer.VerticalOffset);
    }

    [AvaloniaFact]
    public void Drag_OnScrollBarThumb_UsesSubCellPointerPrecision()
    {
        // A quarter of a cell is round(0.25 * 24 / 3) = 2 lines: the pixel host hands the
        // TUI fractional cell coordinates, not just the cell under the pointer.
        var (window, viewer) = Scenes.ScrollScene();
        using var fixture = new HeadlessTuiHost(window, 12, 6);

        fixture.MouseDown(fixture.CellPoint(11.5, 1.5));
        fixture.MouseMove(fixture.CellPoint(11.5, 1.75));
        Assert.Equal(2, viewer.VerticalOffset);

        fixture.MouseMove(fixture.CellPoint(11.5, 1.5 + 0.5));
        Assert.Equal(4, viewer.VerticalOffset);

        fixture.MouseUp(fixture.CellPoint(11.5, 2.0));
        Assert.Equal(4, viewer.VerticalOffset);
    }

    // ---------------------------------------------------------------- wheel

    [AvaloniaFact]
    public void Wheel_OverScrollViewer_ScrollsByWheelScrollLines()
    {
        var (window, viewer) = Scenes.ScrollScene();
        using var fixture = new HeadlessTuiHost(window, 12, 6);
        int lines = ScrollViewer.WheelScrollLines;

        fixture.Wheel(fixture.CellCenter(5, 2), -1);
        Assert.Equal(lines, viewer.VerticalOffset);

        fixture.Wheel(fixture.CellCenter(5, 2), -1);
        Assert.Equal(2 * lines, viewer.VerticalOffset);
    }

    [AvaloniaFact]
    public void Wheel_Up_ScrollsBackTowardsTheStart()
    {
        var (window, viewer) = Scenes.ScrollScene();
        using var fixture = new HeadlessTuiHost(window, 12, 6);
        int lines = ScrollViewer.WheelScrollLines;

        fixture.Wheel(fixture.CellCenter(5, 2), -2);
        Assert.Equal(2 * lines, viewer.VerticalOffset);

        fixture.Wheel(fixture.CellCenter(5, 2), +1);
        Assert.Equal(lines, viewer.VerticalOffset);

        fixture.Wheel(fixture.CellCenter(5, 2), +5);
        Assert.Equal(0, viewer.VerticalOffset);
    }

    // ---------------------------------------------------------------- keyboard

    [AvaloniaFact]
    public void KeyTextInput_TypesIntoTheFocusedTextBox()
    {
        var textBox = new TextBox { Width = 15 };
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = textBox }, 20, 5);
        Assert.True(textBox.IsFocused); // initial focus from the first frame
        fixture.FocusHost();

        fixture.TypeText("abc");

        Assert.Equal("abc", textBox.Text);
    }

    [AvaloniaFact]
    public void KeyPress_EditingKeys_ReachTheFocusedTextBox()
    {
        var textBox = new TextBox { Width = 15 };
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = textBox }, 20, 5);
        fixture.FocusHost();
        fixture.TypeText("abc"); // caret now sits after "c"

        fixture.KeyPress(Key.Back);
        Assert.Equal("ab", textBox.Text);

        fixture.KeyPress(Key.Left);
        fixture.KeyPress(Key.Left);
        fixture.TypeText("X");
        Assert.Equal("Xab", textBox.Text);

        fixture.KeyPress(Key.Delete);
        Assert.Equal("Xb", textBox.Text);
    }

    [AvaloniaFact]
    public void KeyPress_Tab_MovesFocusToTheNextControl()
    {
        var first = new TextBox { Width = 10 };
        var second = new TextBox { Width = 10 };
        var stack = new StackPanel();
        stack.AddChild(first);
        stack.AddChild(second);
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = stack }, 20, 5);
        Assert.True(first.IsFocused);
        fixture.FocusHost();

        fixture.KeyPress(Key.Tab);

        Assert.True(second.IsFocused);
        Assert.False(first.IsFocused);
    }

    [AvaloniaFact]
    public void KeyPress_ShiftTab_MovesFocusBack()
    {
        var first = new TextBox { Width = 10 };
        var second = new TextBox { Width = 10 };
        var stack = new StackPanel();
        stack.AddChild(first);
        stack.AddChild(second);
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = stack }, 20, 5);
        fixture.FocusHost();
        fixture.KeyPress(Key.Tab);
        Assert.True(second.IsFocused);

        fixture.KeyPress(Key.Tab, RawInputModifiers.Shift);

        Assert.True(first.IsFocused);
        Assert.False(second.IsFocused);
    }

    [AvaloniaFact]
    public void KeyPress_Arrows_ChangeTheFocusedSliderValue()
    {
        var slider = new Slider { Width = 11, Minimum = 0, Maximum = 10, Value = 5 };
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = slider }, 20, 5);
        Assert.True(slider.IsFocused);
        fixture.FocusHost();

        fixture.KeyPress(Key.Right);
        fixture.KeyPress(Key.Right);
        Assert.Equal(7, slider.Value);

        fixture.KeyPress(Key.Left);
        Assert.Equal(6, slider.Value);
    }

    [AvaloniaFact]
    public void KeyPress_ControlKeysAndChords_ArriveAsConsoleKeys()
    {
        var probe = new KeyProbe();
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = probe }, 10, 3);
        Assert.True(probe.IsFocused);
        fixture.FocusHost();

        fixture.KeyPress(Key.Enter);
        fixture.KeyPress(Key.Escape);
        fixture.KeyPress(Key.F5);
        fixture.KeyPress(Key.Down, RawInputModifiers.Shift);
        fixture.KeyPress(Key.A, RawInputModifiers.Control);
        fixture.KeyPress(Key.D1, RawInputModifiers.Alt);
        fixture.TypeText("q!");

        Assert.Equal(
            new[]
            {
                (ConsoleKey.Enter, '\0', ConsoleModifiers.None),
                (ConsoleKey.Escape, '\0', ConsoleModifiers.None),
                (ConsoleKey.F5, '\0', ConsoleModifiers.None),
                (ConsoleKey.DownArrow, '\0', ConsoleModifiers.Shift),
                (ConsoleKey.A, '\0', ConsoleModifiers.Control),
                (ConsoleKey.D1, '\0', ConsoleModifiers.Alt),
                (ConsoleKey.Q, 'q', ConsoleModifiers.None),
                (ConsoleKey.Packet, '!', ConsoleModifiers.None),
            },
            probe.Keys.Select(k => (k.Key, k.KeyChar, k.Modifiers)).ToArray());
    }

    [AvaloniaFact]
    public void PlainLetterKeyDown_IsLeftToTextInput()
    {
        var probe = new KeyProbe();
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = probe }, 10, 3);
        fixture.FocusHost();

        // A bare key-down for a printable key carries no character; the host must not
        // fabricate one (the character arrives through TextInput instead).
        fixture.KeyPress(Key.B);
        Assert.DoesNotContain(probe.Keys, k => k.Key == ConsoleKey.B && k.KeyChar == '\0');

        fixture.TypeText("b");
        Assert.Contains(probe.Keys, k => k.Key == ConsoleKey.B && k.KeyChar == 'b');
    }

    [AvaloniaFact]
    public void EnterKey_ClicksTheFocusedButton()
    {
        var (window, button, clicks) = ButtonScene();
        using var fixture = new HeadlessTuiHost(window, 20, 5);
        fixture.FocusHost();
        fixture.Flush();
        Assert.True(button.IsFocused);

        // ButtonBase arms on KeyDown and clicks on KeyUp; the host delivers both for one
        // Avalonia key press, so the button is clicked and released again.
        fixture.KeyPress(Key.Enter);

        Assert.Equal(1, clicks.Value);
        Assert.False(button.IsPressed);
    }

    [AvaloniaFact]
    public void SpaceTyped_ClicksTheFocusedCheckBox()
    {
        var checkBox = new CheckBox { Content = "Agree" };
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = checkBox }, 20, 5);
        fixture.FocusHost();
        fixture.Flush();
        Assert.True(checkBox.IsFocused);

        fixture.TypeText(" ");

        Assert.True(checkBox.IsChecked);
        Assert.False(checkBox.IsPressed);
    }
}
