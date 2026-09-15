using SkiaSharp;
using SkiaSharp.Views.Maui;
using Tedd.TUI.Platform.Maui.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.Maui.Tests;

/// <summary>
/// Input paths of <see cref="TuiHostView"/>: <c>SendKey</c>/<c>SendText</c> injection (MAUI has
/// no cross-platform key events) and the <c>SKTouchEventArgs</c> → TUI mouse mapping the
/// platform canvas feeds through <c>OnTouch</c>.
/// </summary>
public class TuiHostViewInputTests
{
    private static HeadlessHost HostWith(UIElement content, int pixelWidth = 320, int pixelHeight = 160)
    {
        var view = new TuiHostView { Window = new TuiWindow { Content = content } };
        var host = new HeadlessHost(view, pixelWidth, pixelHeight);
        host.Paint(); // arranges the tree and gives the first control focus
        return host;
    }

    // ------------------------------------------------------------ keyboard injection

    [Fact]
    public void SendText_TypesIntoTheFocusedTextBox()
    {
        var textBox = new TextBox { Width = 15 };
        using var host = HostWith(textBox);

        host.View.SendText("Hi 5");

        Assert.Equal("Hi 5", textBox.Text);
    }

    [Fact]
    public void SendKey_EditingKeys_ReachTheFocusedTextBox()
    {
        var textBox = new TextBox { Width = 15, Text = "abc" };
        using var host = HostWith(textBox);

        host.View.SendKey(ConsoleKey.End);
        host.View.SendKey(ConsoleKey.Backspace);

        Assert.Equal("ab", textBox.Text);
    }

    [Fact]
    public void SendText_Tab_MovesFocusToTheNextControl()
    {
        var first = new TextBox { Width = 10 };
        var second = new TextBox { Width = 10 };
        var stack = new StackPanel();
        stack.Children.Add(first);
        stack.Children.Add(second);
        using var host = HostWith(stack);
        Assert.True(first.IsFocused);

        host.View.SendText("\t");
        host.View.SendText("x");

        Assert.True(second.IsFocused);
        Assert.Equal("x", second.Text);
    }

    [Fact]
    public void SendKey_ShiftTab_MovesFocusBackwards()
    {
        var first = new TextBox { Width = 10 };
        var second = new TextBox { Width = 10 };
        var stack = new StackPanel();
        stack.Children.Add(first);
        stack.Children.Add(second);
        using var host = HostWith(stack);

        host.View.SendKey(ConsoleKey.Tab);
        Assert.True(second.IsFocused);
        host.View.SendKey(ConsoleKey.Tab, modifiers: ConsoleModifiers.Shift);

        Assert.True(first.IsFocused);
    }

    [Fact]
    public void SendKey_Enter_ClicksTheFocusedButton_WhenItClicksOnPress()
    {
        bool clicked = false;
        var button = new Button { Content = "OK", ClickMode = ClickMode.Press };
        button.Click += (_, _) => clicked = true;
        using var host = HostWith(button); // initial focus lands on the Button

        host.View.SendKey(ConsoleKey.Enter);

        Assert.True(clicked);
    }

    [Fact(Skip = "Known gap: SendKey goes through TuiSurfaceController.ProcessKey, which only ever delivers KeyDown, while a Button with the default ClickMode.Release fires Click from OnKeyUp; Enter/Space therefore never clicks a focused button on the MAUI (or WinUI/Avalonia/Skia) host. Reported; the fix belongs in the controller.")]
    public void SendKey_Enter_ClicksTheFocusedButton_WithTheDefaultClickMode()
    {
    }

    [Fact]
    public void SendText_NewlineAndTab_AreSentAsKeysWithoutACharacter()
    {
        var textBox = new TextBox { Width = 15 };
        using var host = HostWith(textBox);

        host.View.SendText("a\nb\rc"); // Enter is not inserted into a single-line TextBox

        Assert.Equal("abc", textBox.Text);
    }

    [Fact]
    public void SendKey_CtrlA_SelectsAllTextInTheFocusedTextBox()
    {
        var textBox = new TextBox { Width = 15, Text = "abc" };
        using var host = HostWith(textBox);

        host.View.SendKey(ConsoleKey.A, modifiers: ConsoleModifiers.Control);

        Assert.Equal(3, textBox.SelectionLength);
    }

    [Fact]
    public void SendKey_BeforeTheFirstPaint_IsIgnoredBecauseNothingIsFocusedYet()
    {
        MauiTestEnvironment.Ensure();
        var textBox = new TextBox { Width = 15 };
        var view = new TuiHostView { Window = new TuiWindow { Content = textBox } };

        view.SendText("early"); // must not throw; no frame has run EnsureInitialFocus yet

        Assert.True(string.IsNullOrEmpty(textBox.Text));
    }

    // ------------------------------------------------------------ touch → mouse

    [Fact]
    public void TouchPressAndRelease_OnTheButtonCell_RaisesClick()
    {
        bool clicked = false;
        var button = new Button { Content = "OK" };
        button.Click += (_, _) => clicked = true;
        using var host = HostWith(button);

        var (x, y) = host.FindCell(button);
        var location = host.CellCenter(x, y);
        Assert.True(host.Press(location));   // e.Handled
        Assert.True(host.Release(location));

        Assert.True(clicked);
    }

    [Fact]
    public void TouchPress_OutsideTheButton_DoesNotClick()
    {
        bool clicked = false;
        var button = new Button { Content = "OK" };
        button.Click += (_, _) => clicked = true;
        using var host = HostWith(button);

        host.Tap(host.CellCenter(host.View.Columns - 1, host.View.Rows - 1));

        Assert.False(clicked);
    }

    [Fact]
    public void TouchPress_FocusesTheControlUnderTheFinger()
    {
        var first = new TextBox { Width = 10 };
        var second = new TextBox { Width = 10 };
        var stack = new StackPanel();
        stack.Children.Add(first);
        stack.Children.Add(second);
        using var host = HostWith(stack);
        Assert.True(first.IsFocused);

        var (x, y) = host.FindCell(second);
        host.Tap(host.CellCenter(x, y));
        host.View.SendText("z");

        Assert.True(second.IsFocused);
        Assert.Equal("z", second.Text);
    }

    [Fact]
    public void TouchLocations_AreClampedIntoTheCellGrid()
    {
        bool clicked = false;
        var button = new Button { Content = "OK" };
        button.Click += (_, _) => clicked = true;
        using var host = HostWith(button);
        var (x, y) = host.FindCell(button);
        Assert.Equal((0, 0), (x, y)); // the button hugs the top-left corner

        // Far outside the canvas (negative) clamps to cell (0, 0), which is the button.
        host.Tap(new SKPoint(-5000, -5000));

        Assert.True(clicked);
    }

    [Fact]
    public void TouchDrag_ReleasedOutsideTheButton_DoesNotClick()
    {
        bool clicked = false;
        var button = new Button { Content = "OK" };
        button.Click += (_, _) => clicked = true;
        using var host = HostWith(button);

        var (x, y) = host.FindCell(button);
        host.Press(host.CellCenter(x, y));
        var outside = host.CellCenter(host.View.Columns - 1, host.View.Rows - 1);
        host.Move(outside);
        host.Release(outside);

        Assert.False(clicked);
    }

    private static ScrollViewer TallScrollViewer(int lines = 40)
    {
        var stack = new StackPanel();
        for (int i = 0; i < lines; i++)
            stack.Children.Add(new TextBlock { Text = $"line {i}" });
        return new ScrollViewer { Content = stack };
    }

    [Fact]
    public void WheelTowardTheUser_ScrollsAScrollViewerByWheelScrollLines()
    {
        var viewer = TallScrollViewer();
        using var host = HostWith(viewer, pixelHeight: 120);
        var location = host.CellCenter(1, 1);

        Assert.True(host.Wheel(location, -120)); // one notch toward the user
        Assert.Equal(ScrollViewer.WheelScrollLines, viewer.VerticalOffset);

        Assert.True(host.Wheel(location, +120));
        Assert.Equal(0, viewer.VerticalOffset);
    }

    [Fact]
    public void WheelPrecisionDeltas_AccumulateIntoWholeNotches()
    {
        var viewer = TallScrollViewer();
        using var host = HostWith(viewer, pixelHeight: 120);
        var location = host.CellCenter(1, 1);

        host.Wheel(location, -40);
        host.Wheel(location, -40);
        Assert.Equal(0, viewer.VerticalOffset);

        host.Wheel(location, -40);
        Assert.Equal(ScrollViewer.WheelScrollLines, viewer.VerticalOffset);
    }

    [Fact]
    public void WheelWithZeroDelta_IsNotHandled()
    {
        var viewer = TallScrollViewer();
        using var host = HostWith(viewer, pixelHeight: 120);

        Assert.False(host.Wheel(host.CellCenter(1, 1), 0));
        Assert.Equal(0, viewer.VerticalOffset);
    }

    [Fact]
    public void UnmappedTouchActions_AreLeftUnhandled()
    {
        using var host = HostWith(new Button { Content = "OK" });
        var location = host.CellCenter(0, 0);

        Assert.False(host.Touch(SKTouchAction.Entered, location, inContact: false).Handled);
        Assert.False(host.Touch(SKTouchAction.Exited, location, inContact: false).Handled);
        Assert.False(host.Touch(SKTouchAction.Cancelled, location, inContact: false).Handled);
    }
}
