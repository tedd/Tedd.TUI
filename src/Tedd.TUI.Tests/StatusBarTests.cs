using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Tests;

/// <summary>
/// StatusBar docked along the bottom of a XAML page: items flow from the left, a right-docked
/// item sits at the far end, a Separator becomes a vertical bar, and the bar colour fills the
/// whole row in every theme.
/// </summary>
public class StatusBarTests
{
    private const string X = "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    private const string PageXaml = @"
<DockPanel " + X + @">
  <StatusBar x:Name='Bar' DockPanel.Dock='Bottom'>
    <StatusBarItem x:Name='State' Content='Ready' />
    <Separator />
    <StatusBarItem Content='Ln 12' />
    <StatusBarItem DockPanel.Dock='Right' Content='UTF-8' />
  </StatusBar>
  <TextBlock Text='Body' />
</DockPanel>";

    private sealed class PageController
    {
        public StatusBar Bar = null!;
        public StatusBarItem State = null!;
    }

    private static (PageController Page, ControlTestHost Host) CreatePage()
    {
        var page = new PageController();
        var host = new ControlTestHost(XamlLoader.Load(PageXaml, page), 40, 5);
        return (page, host);
    }

    [Fact]
    public void TheBar_SpansTheBottomRow_WithTheRightDockedItemAtTheFarEnd()
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.Dark);
        var (page, host) = CreatePage();

        var frame = host.RenderFrame();

        Assert.Equal(" Ready │ Ln 12 " + new string(' ', 18) + " UTF-8 ", ControlTestHost.Row(frame, 4));
        Assert.StartsWith("Body", ControlTestHost.Row(frame, 0));
        Assert.Equal(new Rect(0, 4, 40, 1), page.Bar.RenderSize);
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("TurboPascal")]
    [InlineData("QuickBasic")]
    public void EveryTheme_PaintsTheWholeBar_AndKeepsItsTextReadable(string themeName)
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.FromName(themeName)!);
        var (page, host) = CreatePage();

        var frame = host.RenderFrame();

        var background = page.Bar.Background;
        Assert.NotNull(background);
        for (int x = 0; x < 40; x++)
            Assert.Equal(background!.Value, frame.GetPixel(x, 4).Background);

        // The item text and the separator take the bar's colour, whatever the page uses.
        Assert.Equal(page.Bar.Foreground, frame.GetPixel(1, 4).Foreground);
        Assert.Equal(page.Bar.Foreground, frame.GetPixel(7, 4).Foreground);
        Assert.NotEqual(background.Value, page.Bar.Foreground);
    }

    [Fact]
    public void ChangingAnItem_UpdatesTheBar()
    {
        var (page, host) = CreatePage();
        host.RenderFrame();

        page.State.Content = "Saving...";
        var frame = host.RenderFrame();

        Assert.StartsWith(" Saving... │ Ln 12 ", ControlTestHost.Row(frame, 4));
        Assert.EndsWith(" UTF-8 ", ControlTestHost.Row(frame, 4));
    }

    private sealed class StackController
    {
        public StatusBar Bar = null!;
        public TextBlock After = null!;
    }

    [Fact]
    public void InAHorizontalStack_TheBarIsExactlyAsWideAsItsItems()
    {
        const string xaml = @"
<StackPanel Orientation='Horizontal' " + X + @">
  <StatusBar x:Name='Bar'><StatusBarItem Content='A' /></StatusBar>
  <TextBlock x:Name='After' Text='X' />
</StackPanel>";
        var controller = new StackController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, controller), 20, 2);

        host.RenderFrame();

        Assert.Equal(3, controller.Bar.RenderSize.Width);
        Assert.Equal(3, controller.After.RenderSize.X);
    }

    [Fact]
    public void AnEmptyBar_StillTakesOneRow()
    {
        const string xaml = @"
<DockPanel " + X + @">
  <StatusBar x:Name='Bar' DockPanel.Dock='Bottom' />
  <TextBlock Text='Body' />
</DockPanel>";
        var controller = new StackController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, controller), 40, 5);

        host.RenderFrame();

        Assert.Equal(new Rect(0, 4, 40, 1), controller.Bar.RenderSize);
    }

    [Fact]
    public void ASeparatorOutsideAStatusBar_IsStillAHorizontalRule()
    {
        var panel = new StackPanel();
        panel.AddChild(new Separator { Width = 5 });
        var host = new ControlTestHost(panel, 10, 2);

        var frame = host.RenderFrame();

        Assert.StartsWith("─────", ControlTestHost.Row(frame, 0));
    }
}
