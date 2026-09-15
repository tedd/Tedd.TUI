using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Tests;

/// <summary>
/// Label as a WPF form caption: access-key markup, Alt+key focus routing through the window,
/// click-to-focus, and the cases where an access key must not fire. Everything is driven through
/// <see cref="TuiWindow.ProcessKey"/> and <see cref="TuiWindow.ProcessMouse"/>, as a host would.
/// </summary>
public class LabelTests
{
    private const string X = "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    private const string FormXaml = @"
<StackPanel " + X + @">
  <Label x:Name='NameLabel' Content='_Name:' Target='{Binding ElementName=NameBox}' />
  <TextBox x:Name='NameBox' Width='20' />
  <Label x:Name='EmailLabel' Content='_Email:' Target='{Binding ElementName=EmailBox}' />
  <TextBox x:Name='EmailBox' Width='20' />
  <Button x:Name='Ok' Content='OK' Click='OnOk' />
</StackPanel>";

    private sealed class FormController
    {
        public Label NameLabel = null!;
        public Label EmailLabel = null!;
        public TextBox NameBox = null!;
        public TextBox EmailBox = null!;
        public Button Ok = null!;
        public int OkClicks;

        private void OnOk() => OkClicks++;
    }

    private static (FormController Form, ControlTestHost Host) CreateForm()
    {
        var form = new FormController();
        var host = new ControlTestHost(XamlLoader.Load(FormXaml, form), 40, 12);
        host.RenderFrame();
        return (form, host);
    }

    [Theory]
    [InlineData("_Name:", "Name:", 0, 'N')]
    [InlineData("Save _as", "Save as", 5, 'A')]
    [InlineData("file__name", "file_name", -1, '\0')]
    [InlineData("_x_y", "x_y", 0, 'X')]
    [InlineData("trailing_", "trailing_", -1, '\0')]
    [InlineData("", "", -1, '\0')]
    public void AccessTextMarkup_IsParsedLikeWpf(string source, string text, int keyIndex, char key)
    {
        var parsed = Label.ParseAccessText(source);

        Assert.Equal(text, parsed.Text);
        Assert.Equal(keyIndex, parsed.KeyIndex);
        Assert.Equal(key, parsed.Key);
    }

    [Fact]
    public void Label_DrawsItsTextWithoutTheMarker_AndColoursTheAccessKey()
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.Dark);
        var (form, host) = CreateForm();

        var frame = host.RenderFrame();

        Assert.StartsWith("Name: ", ControlTestHost.Row(frame, 0));
        Assert.Equal('N', form.NameLabel.AccessKey);
        Assert.Equal(form.NameLabel.AccessKeyForeground, frame.GetPixel(0, 0).Foreground);
        Assert.Equal(form.NameLabel.Foreground, frame.GetPixel(1, 0).Foreground);
        Assert.NotEqual(frame.GetPixel(0, 0).Foreground, frame.GetPixel(1, 0).Foreground);
    }

    [Fact]
    public void AltAndTheAccessKey_FocusTheTarget()
    {
        var (form, host) = CreateForm();

        host.PressKey(ConsoleKey.E, 'e', ConsoleModifiers.Alt);
        Assert.True(form.EmailBox.IsFocused);

        host.PressKey(ConsoleKey.N, 'n', ConsoleModifiers.Alt);
        Assert.True(form.NameBox.IsFocused);
        Assert.False(form.EmailBox.IsFocused);
    }

    [Fact]
    public void TheAccessKey_IsClaimedBeforeTheFocusedTextBox_SoNoLetterIsTyped()
    {
        var (form, host) = CreateForm();
        host.PressKey(ConsoleKey.N, 'n', ConsoleModifiers.Alt);
        host.Type("ada");

        var down = host.KeyDown(ConsoleKey.E, 'e', ConsoleModifiers.Alt);
        var up = host.KeyUp(ConsoleKey.E, 'e', ConsoleModifiers.Alt);

        Assert.True(down.Handled);
        Assert.True(up.Handled);
        Assert.Equal("ada", form.NameBox.Text);
        Assert.True(string.IsNullOrEmpty(form.EmailBox.Text));
        Assert.True(form.EmailBox.IsFocused);
    }

    [Fact]
    public void ALetterWithoutAlt_IsTypedIntoTheFocusedControl()
    {
        var (form, host) = CreateForm();
        host.PressKey(ConsoleKey.N, 'n', ConsoleModifiers.Alt);

        host.PressKey(ConsoleKey.E, 'e');

        Assert.Equal("e", form.NameBox.Text);
        Assert.True(form.NameBox.IsFocused);
    }

    [Fact]
    public void ClickingTheLabel_FocusesItsTarget()
    {
        var (form, host) = CreateForm();

        host.Click(form.EmailLabel, 2, 0);

        Assert.True(form.EmailBox.IsFocused);
    }

    [Fact]
    public void AnAccessKeyNoLabelClaims_ReachesTheFocusedControl()
    {
        var (form, host) = CreateForm();
        form.Ok.Focus();

        var down = host.KeyDown(ConsoleKey.Q, 'q', ConsoleModifiers.Alt);

        Assert.False(down.Handled);
        Assert.True(form.Ok.IsFocused);
    }

    private sealed class PairController
    {
        public TextBox A = null!;
        public TextBox B = null!;
    }

    [Fact]
    public void LabelsSharingAKey_TakeTurns()
    {
        const string xaml = @"
<StackPanel " + X + @">
  <Label Content='_First' Target='{Binding ElementName=A}' />
  <TextBox x:Name='A' Width='10' />
  <Label Content='_Find' Target='{Binding ElementName=B}' />
  <TextBox x:Name='B' Width='10' />
</StackPanel>";
        var controller = new PairController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, controller), 30, 8);
        host.RenderFrame();

        host.PressKey(ConsoleKey.F, 'f', ConsoleModifiers.Alt);
        Assert.True(controller.A.IsFocused);

        host.PressKey(ConsoleKey.F, 'f', ConsoleModifiers.Alt);
        Assert.True(controller.B.IsFocused);

        host.PressKey(ConsoleKey.F, 'f', ConsoleModifiers.Alt);
        Assert.True(controller.A.IsFocused);
    }

    private sealed class HiddenController
    {
        public TextBox Hidden = null!;
        public Button Ok = null!;
    }

    [Fact]
    public void ALabelInAHiddenPanel_DoesNotClaimItsKey()
    {
        const string xaml = @"
<StackPanel " + X + @">
  <StackPanel Visibility='False'>
    <Label Content='_Secret' Target='{Binding ElementName=Hidden}' />
    <TextBox x:Name='Hidden' Width='10' />
  </StackPanel>
  <Button x:Name='Ok' Content='OK' />
</StackPanel>";
        var controller = new HiddenController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, controller), 30, 8);
        host.RenderFrame();
        controller.Ok.Focus();

        var down = host.KeyDown(ConsoleKey.S, 's', ConsoleModifiers.Alt);

        Assert.False(down.Handled);
        Assert.True(controller.Ok.IsFocused);
        Assert.False(controller.Hidden.IsFocused);
    }

    private sealed class GroupController
    {
        public StackPanel Group = null!;
        public TextBox Street = null!;
    }

    [Fact]
    public void ATargetThatCannotTakeFocus_HandsFocusToTheFirstControlInside()
    {
        const string xaml = @"
<StackPanel " + X + @">
  <Label Content='_Address' Target='{Binding ElementName=Group}' />
  <StackPanel x:Name='Group'>
    <TextBlock Text='Street' />
    <TextBox x:Name='Street' Width='10' />
  </StackPanel>
</StackPanel>";
        var controller = new GroupController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, controller), 30, 8);
        host.RenderFrame();

        host.PressKey(ConsoleKey.A, 'a', ConsoleModifiers.Alt);

        Assert.True(controller.Street.IsFocused);
    }

    [Fact]
    public void AccessKeysOfThePageBehindAModalDialog_AreIgnored()
    {
        var (form, host) = CreateForm();
        var dialog = new DialogBox { Title = "Modal", Width = 24, Height = 5, Content = new TextBox { Width = 10 } };
        host.Window.PushOverlay(dialog);
        dialog.Show();
        host.RenderFrame();

        host.PressKey(ConsoleKey.N, 'n', ConsoleModifiers.Alt);

        Assert.False(form.NameBox.IsFocused);
    }

    [Fact]
    public void ElementContent_IsPresentedLikeAContentControl_WithoutAnAccessKey()
    {
        var label = new Label { Content = new TextBlock { Text = "Hi" } };
        var host = new ControlTestHost(label, 10, 2);

        var frame = host.RenderFrame();

        Assert.StartsWith("Hi", ControlTestHost.Row(frame, 0));
        Assert.Equal('\0', label.AccessKey);
    }

    [Fact]
    public void ADoubledUnderscore_IsDrawnAsOne()
    {
        var host = new ControlTestHost(new Label { Content = "file__name" }, 20, 1);

        var frame = host.RenderFrame();

        Assert.StartsWith("file_name ", ControlTestHost.Row(frame, 0));
    }

    private sealed class AfterController
    {
        public TextBlock After = null!;
    }

    [Fact]
    public void TheLabel_MeasuresToItsTextWithoutTheMarker()
    {
        const string xaml = @"
<StackPanel Orientation='Horizontal' " + X + @">
  <Label Content='_City:' />
  <TextBlock x:Name='After' Text='X' />
</StackPanel>";
        var controller = new AfterController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, controller), 20, 1);

        var frame = host.RenderFrame();

        Assert.Equal(5, controller.After.RenderSize.X);
        Assert.StartsWith("City:X", ControlTestHost.Row(frame, 0));
    }
}
