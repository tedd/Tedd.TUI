using System.Text;
using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests.Composition;

/// <summary>
/// Overlays composed over XAML pages: a modal DialogBox holding a scrollable form, and a
/// ComboBox dropdown opened from inside a scrolled ScrollViewer. Focus, keyboard, wheel and
/// clicks have to stay inside the overlay while it is up, land in the right control even
/// when that control is scrolled, and hand the page back untouched when it closes.
/// </summary>
public class OverlayCompositionTests
{
    private const string PageXaml = @"
<StackPanel xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <TextBlock Text='Background page' />
  <Button x:Name='Bg' Content='Background button' Click='OnBackground' />
</StackPanel>";

    private sealed class PageController
    {
        public Button Bg = null!;
        public int BackgroundClicks;

        private void OnBackground() => BackgroundClicks++;
    }

    private sealed class FormController
    {
        public TextBox F0 = null!, F1 = null!, F2 = null!, F3 = null!, F4 = null!, F5 = null!, F6 = null!, F7 = null!;
        public TextBox[] Fields => new[] { F0, F1, F2, F3, F4, F5, F6, F7 };
    }

    private static string FormXaml()
    {
        var sb = new StringBuilder("<StackPanel xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>");
        for (int i = 0; i < 8; i++)
            sb.Append($"<TextBox x:Name='F{i}' Width='20' Text='Field {i}' />");
        sb.Append("</StackPanel>");
        return sb.ToString();
    }

    private const int Width = 60;
    private const int Height = 20;

    private static (PageController Page, FormController Form, DialogBox Dialog, ControlTestHost Host) CreateDialogScene()
    {
        var page = new PageController();
        var form = new FormController();
        var root = XamlLoader.Load(PageXaml, page);
        var host = new ControlTestHost(root, Width, Height);
        host.RenderFrame();

        var dialog = new DialogBox
        {
            Title = "Form",
            Width = 30,
            Height = 8,
            Content = XamlLoader.Load(FormXaml(), form)
        };
        host.Window.PushOverlay(dialog);
        dialog.Show();
        host.RenderFrame();
        return (page, form, dialog, host);
    }

    [Fact]
    public void Dialog_IsDrawnCenteredOverThePage_WithTheFormAndAScrollBar()
    {
        var (_, _, dialog, host) = CreateDialogScene();

        var frame = host.RenderFrame();
        var text = VirtualBufferAssertions.GetText(frame);

        Assert.Equal(new Rect(15, 6, 30, 8), dialog.RenderSize);
        Assert.Contains("Form", ControlTestHost.Row(frame, 6));
        Assert.Contains("Field 0", text);
        Assert.DoesNotContain("Field 7", text);
        Assert.True(dialog.IsVerticalScrollBarShown);
        // The page is still visible around the dialog.
        Assert.StartsWith("Background page", ControlTestHost.Row(frame, 0));
        // The dialog's right edge is its frame plus scrollbar, never form text.
        for (int y = 7; y < 13; y++)
            Assert.Contains(frame.GetPixel(44, y).Character, "▲▼░█║│");
    }

    [Fact]
    public void Dialog_TabCyclesThroughTheFormOnly()
    {
        var (page, form, _, host) = CreateDialogScene();
        Assert.True(form.F0.IsFocused);

        for (int i = 1; i < 8; i++)
        {
            host.PressKey(ConsoleKey.Tab);
            Assert.True(form.Fields[i].IsFocused, $"F{i} should be focused after {i} tabs");
        }

        host.PressKey(ConsoleKey.Tab);
        Assert.True(form.F0.IsFocused);
        Assert.False(page.Bg.IsFocused);
    }

    [Fact]
    public void Dialog_TypingIntoAFieldBelowTheFold_LandsInThatField()
    {
        var (_, form, _, host) = CreateDialogScene();

        for (int i = 0; i < 7; i++)
            host.PressKey(ConsoleKey.Tab);
        Assert.True(form.F7.IsFocused);

        host.Type("x");

        Assert.Equal("Field 7x", form.F7.Text);
        Assert.Equal("Field 0", form.F0.Text);
    }

    [Fact]
    public void Dialog_WheelScrollsTheForm_AndTheScrolledFieldRendersInsideTheFrame()
    {
        var (_, form, dialog, host) = CreateDialogScene();

        host.MouseWheel(20, 9, -MouseWheelEventArgs.WheelNotch);

        Assert.Equal(ScrollViewer.WheelScrollLines, dialog.VerticalOffset);
        var frame = host.RenderFrame();
        var text = VirtualBufferAssertions.GetText(frame);
        Assert.DoesNotContain("Field 0", text);
        Assert.Contains("Field 4", text);
        var at = form.F4.PointToScreen(new Point(0, 0));
        Assert.InRange(at.Y, 8, 11);
        Assert.Contains("Field 4", ControlTestHost.Row(frame, at.Y));
    }

    [Fact]
    public void Dialog_ClickOnTheScrolledField_FocusesIt()
    {
        var (_, form, dialog, host) = CreateDialogScene();
        host.MouseWheel(20, 9, -MouseWheelEventArgs.WheelNotch);
        host.RenderFrame();

        host.Click(form.F4, 1, 0);

        Assert.True(form.F4.IsFocused);
        Assert.Equal(ScrollViewer.WheelScrollLines, dialog.VerticalOffset);
    }

    [Fact]
    public void Dialog_BlocksClicksOnThePageBehindIt()
    {
        var (page, form, _, host) = CreateDialogScene();

        host.Click(page.Bg, 2, 1);

        Assert.Equal(0, page.BackgroundClicks);
        Assert.True(form.F0.IsFocused);
    }

    [Fact]
    public void Dialog_OnceRemoved_ThePageIsInteractiveAndRedrawnCleanly()
    {
        var page = new PageController();
        var root = XamlLoader.Load(PageXaml, page);
        var host = new ControlTestHost(root, Width, Height);
        var before = host.RenderFrame();

        var dialog = new DialogBox { Title = "Form", Width = 30, Height = 8, Content = XamlLoader.Load(FormXaml(), new FormController()) };
        host.Window.PushOverlay(dialog);
        dialog.Show();
        Assert.NotEqual(VirtualBufferAssertions.GetText(before), VirtualBufferAssertions.GetText(host.RenderFrame()));

        host.Window.RemoveOverlay(dialog);
        var after = host.RenderFrame();

        Assert.Equal(VirtualBufferAssertions.GetText(before), VirtualBufferAssertions.GetText(after));
        host.Click(page.Bg, 2, 1);
        Assert.Equal(1, page.BackgroundClicks);
    }

    // ---- ComboBox dropdown inside a scrolled viewer -------------------------------------

    private const string ComboXaml = @"
<ScrollViewer xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
              x:Name='Viewer' Width='30' Height='8' VerticalScrollBarVisibility='Visible'>
  <StackPanel>
    <TextBlock Text='Line 0' /><TextBlock Text='Line 1' /><TextBlock Text='Line 2' /><TextBlock Text='Line 3' />
    <TextBlock Text='Line 4' /><TextBlock Text='Line 5' /><TextBlock Text='Line 6' /><TextBlock Text='Line 7' />
    <TextBlock Text='Colour:' />
    <ComboBox x:Name='Combo' Width='15' />
    <TextBlock Text='Below' />
  </StackPanel>
</ScrollViewer>";

    private sealed class ComboController
    {
        public ScrollViewer Viewer = null!;
        public ComboBox Combo = null!;
    }

    [Fact]
    public void ComboBoxInsideAScrolledViewer_OpensItsDropdownWhereItIsDrawn_AndPicksByClick()
    {
        var c = new ComboController();
        var root = XamlLoader.Load(ComboXaml, c);
        c.Combo.Items.Add("Red");
        c.Combo.Items.Add("Green");
        c.Combo.Items.Add("Blue");
        var host = new ControlTestHost(root, 40, 16);
        host.RenderFrame();

        c.Viewer.ScrollToVerticalOffset(3);
        var frame = host.RenderFrame();
        var at = c.Combo.PointToScreen(new Point(0, 0));
        Assert.Equal(6, at.Y); // row 9 of the content, minus the offset of 3
        Assert.Contains("Colour:", ControlTestHost.Row(frame, at.Y - 1));

        host.Click(c.Combo, 2, 0);

        var popup = Assert.IsAssignableFrom<Border>(host.Window.Overlay);
        var list = Assert.IsType<ListBox>(popup.Child);
        host.RenderFrame();
        Assert.Contains("Green", VirtualBufferAssertions.GetText(host.Render()));

        host.Click(list, 1, 1);

        Assert.Equal(1, c.Combo.SelectedIndex);
        Assert.Equal("Green", c.Combo.SelectedItem);
        Assert.Null(host.Window.Overlay);
        frame = host.RenderFrame();
        Assert.Contains("Green", ControlTestHost.Row(frame, at.Y));
        Assert.Equal(3, c.Viewer.VerticalOffset);
    }

    [Fact]
    public void ComboBoxInsideAScrolledViewer_KeyboardSelection_UpdatesTheRenderedText()
    {
        var c = new ComboController();
        var root = XamlLoader.Load(ComboXaml, c);
        c.Combo.Items.Add("Red");
        c.Combo.Items.Add("Green");
        c.Combo.Items.Add("Blue");
        var host = new ControlTestHost(root, 40, 16);
        host.RenderFrame();
        c.Viewer.ScrollToVerticalOffset(3);
        host.RenderFrame();

        host.Click(c.Combo, 2, 0);
        Assert.NotNull(host.Window.Overlay);

        // Arrows move the highlight inside the open list; nothing is committed yet.
        host.PressKey(ConsoleKey.DownArrow);
        host.PressKey(ConsoleKey.DownArrow);
        host.PressKey(ConsoleKey.DownArrow);
        Assert.NotNull(host.Window.Overlay);
        Assert.Null(c.Combo.SelectedItem);
        Assert.Contains("Blue", VirtualBufferAssertions.GetText(host.Render()));

        host.PressKey(ConsoleKey.Enter);

        Assert.Null(host.Window.Overlay);
        Assert.Equal("Blue", c.Combo.SelectedItem);
        var at = c.Combo.PointToScreen(new Point(0, 0));
        Assert.Contains("Blue", ControlTestHost.Row(host.RenderFrame(), at.Y));

        // Escape on a reopened list leaves the committed choice alone.
        host.Click(c.Combo, 2, 0);
        host.PressKey(ConsoleKey.UpArrow);
        host.PressKey(ConsoleKey.Escape);
        Assert.Null(host.Window.Overlay);
        Assert.Equal("Blue", c.Combo.SelectedItem);
    }
}
