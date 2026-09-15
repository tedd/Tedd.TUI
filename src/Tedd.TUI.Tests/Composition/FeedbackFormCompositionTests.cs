using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Tests.Composition;

/// <summary>
/// A feedback window written in XAML the way a WPF developer would write it: an InfoBar across
/// the top, a form of access-key labels, a text box and a rating in the middle, a Send button
/// with a tooltip, a help popup, and a status bar with a spinner along the bottom. The tests use
/// only window input (keys, clicks, pointer moves) and read results back from the rendered frame.
/// </summary>
public class FeedbackFormCompositionTests
{
    private const string WindowXaml = @"
<DockPanel xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <InfoBar x:Name='Banner' DockPanel.Dock='Top' Severity='Informational' Title='We read every message' IsClosable='False' />
  <StatusBar x:Name='Status' DockPanel.Dock='Bottom'>
    <StatusBarItem x:Name='StatusText' Content='Ready' />
    <Separator />
    <StatusBarItem>
      <ActivityIndicator x:Name='Busy' Interval='600000' />
    </StatusBarItem>
    <StatusBarItem x:Name='Counter' DockPanel.Dock='Right' Content='0 sent' />
  </StatusBar>
  <StackPanel x:Name='Form'>
    <StackPanel Orientation='Horizontal'>
      <Label Content='_Name:' Width='10' Target='{Binding ElementName=NameBox}' />
      <TextBox x:Name='NameBox' Width='20' />
    </StackPanel>
    <StackPanel Orientation='Horizontal'>
      <Label x:Name='RatingLabel' Content='_Rating:' Width='10' Target='{Binding ElementName=Stars}' />
      <RatingControl x:Name='Stars' />
    </StackPanel>
    <StackPanel Orientation='Horizontal'>
      <Button x:Name='Send' Content='Send' Click='OnSend' ToolTip='Sends your rating to the team' ToolTipService.InitialShowDelay='0' />
      <ToggleButton x:Name='HelpToggle' Content='Help' />
      <Popup x:Name='Help' PlacementTarget='{Binding ElementName=HelpToggle}' Placement='Right' StaysOpen='False'
             IsOpen='{Binding IsChecked, ElementName=HelpToggle}'>
        <Border Background='DarkBlue'>
          <TextBlock x:Name='HelpText' Text='Alt+N name, Alt+R rate' />
        </Border>
      </Popup>
    </StackPanel>
  </StackPanel>
</DockPanel>";

    private sealed class FeedbackWindow
    {
        public InfoBar Banner = null!;
        public StatusBar Status = null!;
        public StatusBarItem StatusText = null!;
        public StatusBarItem Counter = null!;
        public ActivityIndicator Busy = null!;
        public TextBox NameBox = null!;
        public Label RatingLabel = null!;
        public RatingControl Stars = null!;
        public Button Send = null!;
        public ToggleButton HelpToggle = null!;
        public Popup Help = null!;
        public TextBlock HelpText = null!;
        public int Sent;

        private void OnSend()
        {
            Sent++;
            StatusText.Content = "Sending...";
            Busy.IsRunning = true;
            Counter.Content = Sent + " sent";
            Banner.Severity = InfoBarSeverity.Success;
            Banner.Title = "Thanks, " + NameBox.Text + "!";
            Banner.Message = "You rated us " + Stars.Value + " of " + Stars.MaxRating + ".";
        }
    }

    private const int Width = 60;
    private const int Height = 12;

    private static (FeedbackWindow Window, ControlTestHost Host) Open()
    {
        var window = new FeedbackWindow();
        var host = new ControlTestHost(XamlLoader.Load(WindowXaml, window), Width, Height);
        host.RenderFrame();
        return (window, host);
    }

    private static string RowOf(VirtualBuffer frame, UIElement element) =>
        ControlTestHost.Row(frame, element.PointToScreen(new Point(0, 0)).Y);

    [Fact]
    public void TheWindow_LaysOutBannerFormAndStatusBar()
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.Dark);
        var (window, host) = Open();

        var frame = host.RenderFrame();

        Assert.StartsWith("▌ i We read every message", ControlTestHost.Row(frame, 0));
        Assert.StartsWith("Name:     ", RowOf(frame, window.NameBox));
        Assert.Equal(10, window.NameBox.PointToScreen(new Point(0, 0)).X);
        Assert.StartsWith("Rating:   ☆☆☆☆☆", RowOf(frame, window.Stars));
        string status = ControlTestHost.Row(frame, Height - 1);
        Assert.StartsWith(" Ready │", status);
        Assert.EndsWith(" 0 sent ", status);
        Assert.Equal(Height - 1, window.Status.RenderSize.Y);
    }

    [Fact]
    public void KeyboardOnly_FillsTheFormAndSends()
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.Dark);
        var (window, host) = Open();

        host.PressKey(ConsoleKey.N, 'n', ConsoleModifiers.Alt);
        host.Type("Ada");
        host.PressKey(ConsoleKey.R, 'r', ConsoleModifiers.Alt);
        for (int i = 0; i < 4; i++)
            host.PressKey(ConsoleKey.RightArrow);
        host.PressKey(ConsoleKey.Tab);
        Assert.True(window.Send.IsFocused);
        host.PressKey(ConsoleKey.Enter);

        Assert.Equal(1, window.Sent);
        var frame = host.RenderFrame();
        Assert.StartsWith("▌ √ Thanks, Ada!", ControlTestHost.Row(frame, 0));
        Assert.StartsWith("▌   You rated us 4 of 5.", ControlTestHost.Row(frame, 1));
        Assert.Equal(window.Banner.SuccessColor, frame.GetPixel(2, 0).Foreground);
        // The banner grew a row and pushed the form down with it.
        Assert.Equal(2, window.NameBox.PointToScreen(new Point(0, 0)).Y);
        string status = ControlTestHost.Row(frame, Height - 1);
        Assert.StartsWith(" Sending... │ ⠋ ", status);
        Assert.EndsWith(" 1 sent ", status);
    }

    [Fact]
    public void TheSpinnerInTheStatusBar_Animates()
    {
        var (window, host) = Open();
        window.Busy.IsRunning = true;
        var spinnerAt = window.Busy.PointToScreen(new Point(0, 0));
        Assert.Equal('⠋', host.RenderFrame().GetPixel(spinnerAt.X, spinnerAt.Y).Character);

        window.Busy.Tick();

        Assert.Equal('⠙', host.RenderFrame().GetPixel(spinnerAt.X, spinnerAt.Y).Character);
    }

    [Fact]
    public void HoveringSend_ShowsItsTip_AndClickingSendsAndHidesIt()
    {
        var (window, host) = Open();
        var p = window.Send.PointToScreen(new Point(1, 0));

        host.MouseMove(p.X, p.Y);
        var frame = host.RenderFrame();

        Assert.Contains(" Sends your rating to the team ", ControlTestHost.Row(frame, p.Y + 1));

        host.Click(p.X, p.Y);

        Assert.Equal(1, window.Sent);
        Assert.DoesNotContain("Sends your rating", VirtualBufferAssertions.GetText(host.RenderFrame()));
    }

    [Fact]
    public void TheHelpPopup_OpensBesideItsToggle_AndEscapeClosesIt()
    {
        var (window, host) = Open();

        host.Click(window.HelpToggle, 1, 0);
        var frame = host.RenderFrame();

        Assert.True(window.Help.IsOpen);
        var toggleAt = window.HelpToggle.PointToScreen(new Point(0, 0));
        var textAt = window.HelpText.PointToScreen(new Point(0, 0));
        Assert.True(textAt.X >= toggleAt.X + window.HelpToggle.RenderSize.Width);
        Assert.Contains("Alt+N name, Alt+R rate", ControlTestHost.Row(frame, textAt.Y));

        host.PressKey(ConsoleKey.Escape);

        Assert.False(window.Help.IsOpen);
        Assert.Equal(false, window.HelpToggle.IsChecked);
        Assert.True(window.HelpToggle.IsFocused);
        Assert.DoesNotContain("Alt+N name", VirtualBufferAssertions.GetText(host.RenderFrame()));
    }

    [Fact]
    public void ClickingTheRatingLabel_FocusesTheStars_AndClickingAStarRates()
    {
        var (window, host) = Open();

        host.Click(window.RatingLabel, 1, 0);
        Assert.True(window.Stars.IsFocused);

        host.Click(window.Stars, 2, 0);

        Assert.Equal(3, window.Stars.Value);
        Assert.StartsWith("Rating:   ★★★☆☆", RowOf(host.RenderFrame(), window.Stars));
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("TurboPascal")]
    [InlineData("QuickBasic")]
    public void EveryTheme_RendersTheWholeWindow(string themeName)
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.FromName(themeName)!);
        var (window, host) = Open();

        var text = VirtualBufferAssertions.GetText(host.RenderFrame());

        Assert.Contains("We read every message", text);
        Assert.Contains("Name:", text);
        Assert.Contains("Rating:", text);
        Assert.Contains("☆☆☆☆☆", text);
        Assert.Contains(" Ready ", text);
        Assert.Contains(" 0 sent ", text);
        Assert.NotNull(window.Status.Background);
    }
}
