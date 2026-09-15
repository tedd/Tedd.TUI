using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Tests;

/// <summary>
/// Tooltips set in XAML (<c>ToolTip</c> and <c>ToolTipService.*</c>) and driven by pointer and
/// key input through the window: when they show, where, what hides them, and that they never
/// take the pointer from what lies beneath them.
/// </summary>
public class ToolTipTests
{
    private const string X = "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    private const string PageXaml = @"
<StackPanel " + X + @">
  <Button x:Name='Save' Content='Save' ToolTip='Saves the file' ToolTipService.InitialShowDelay='0' Click='OnSave' />
  <Button x:Name='BelowButton' Content='Below the save button' Click='OnBelow' />
  <TextBlock x:Name='Plain' Text='No tip here' />
  <Border x:Name='Card' ToolTipService.ToolTip='Card details' ToolTipService.InitialShowDelay='0' Width='20' Height='3'>
    <TextBlock x:Name='CardText' Text='card' />
  </Border>
</StackPanel>";

    private sealed class PageController
    {
        public Button Save = null!;
        public Button BelowButton = null!;
        public TextBlock Plain = null!;
        public Border Card = null!;
        public TextBlock CardText = null!;
        public int SaveClicks;
        public int BelowClicks;

        private void OnSave() => SaveClicks++;

        private void OnBelow() => BelowClicks++;
    }

    private static (PageController Page, ControlTestHost Host) CreatePage()
    {
        var page = new PageController();
        var host = new ControlTestHost(XamlLoader.Load(PageXaml, page), 40, 14);
        host.RenderFrame();
        return (page, host);
    }

    private static Point Hover(ControlTestHost host, UIElement element, int x = 1, int y = 0)
    {
        var p = element.PointToScreen(new Point(x, y));
        host.MouseMove(p.X, p.Y);
        return p;
    }

    [Fact]
    public void HoveringAnElement_ShowsItsTipOneRowBelowThePointer()
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.Dark);
        var (page, host) = CreatePage();

        var p = Hover(host, page.Save);
        var frame = host.RenderFrame();

        var tip = host.Window.ToolTips.Current;
        Assert.NotNull(tip);
        Assert.Same(page.Save, host.Window.ToolTips.Owner);
        Assert.Equal(new Rect(p.X, p.Y + 1, 16, 1), tip!.RenderSize);
        Assert.Equal(" Saves the file ", ControlTestHost.Row(frame, p.Y + 1).Substring(p.X, 16));
        Assert.Equal(tip.Background!.Value, frame.GetPixel(p.X, p.Y + 1).Background);
    }

    [Fact]
    public void MovingToAnElementWithoutATip_HidesIt()
    {
        var (page, host) = CreatePage();
        Hover(host, page.Save);

        Hover(host, page.Plain);

        Assert.Null(host.Window.ToolTips.Current);
        Assert.DoesNotContain("Saves the file", VirtualBufferAssertions.GetText(host.RenderFrame()));
    }

    [Fact]
    public void AClick_HidesTheTip_UntilThePointerLeavesAndComesBack()
    {
        var (page, host) = CreatePage();
        var p = Hover(host, page.Save);

        host.Click(p.X, p.Y);

        Assert.Equal(1, page.SaveClicks);
        Assert.Null(host.Window.ToolTips.Current);

        host.MouseMove(p.X + 1, p.Y);
        Assert.Null(host.Window.ToolTips.Current);

        Hover(host, page.Plain);
        Hover(host, page.Save);
        Assert.NotNull(host.Window.ToolTips.Current);
    }

    [Fact]
    public void AKeyPress_HidesTheTip()
    {
        var (page, host) = CreatePage();
        Hover(host, page.Save);

        host.PressKey(ConsoleKey.A, 'a');

        Assert.Null(host.Window.ToolTips.Current);
    }

    [Fact]
    public void HoveringInsideAnElementWithATip_ShowsTheNearestAncestorsTip()
    {
        var (page, host) = CreatePage();

        var p = Hover(host, page.CardText);
        var frame = host.RenderFrame();

        Assert.Same(page.Card, host.Window.ToolTips.Owner);
        Assert.Contains("Card details", ControlTestHost.Row(frame, p.Y + 1));
    }

    [Fact]
    public void TheTip_NeverTakesTheClickMeantForWhatIsUnderIt()
    {
        var (page, host) = CreatePage();
        var lastSaveRow = page.Save.RenderSize.Height - 1;
        var p = Hover(host, page.Save, 1, lastSaveRow);
        var tip = host.Window.ToolTips.Current;
        Assert.NotNull(tip);
        Assert.Equal(page.BelowButton.PointToScreen(new Point(0, 0)).Y, tip!.RenderSize.Y);

        host.Click(p.X + 2, p.Y + 1);

        Assert.Equal(1, page.BelowClicks);
        Assert.Equal(0, page.SaveClicks);
        Assert.Null(host.Window.ToolTips.Current);
    }

    [Fact]
    public void TheDefaultDelay_KeepsTheTipBackUntilItRunsOut()
    {
        var plain = new TextBlock { Text = "hover me", ToolTip = "later" };
        var host = new ControlTestHost(plain, 30, 4);
        host.RenderFrame();

        host.MouseMove(1, 0);

        Assert.Null(host.Window.ToolTips.Current);
        Assert.Same(plain, host.Window.ToolTips.Owner);

        Assert.True(host.Window.ToolTips.ElapseInitialShowDelay());
        Assert.Contains("later", ControlTestHost.Row(host.RenderFrame(), 1));
    }

    [Fact]
    public void TheDelayTimer_ShowsTheTipOnALaterFrame()
    {
        var plain = new TextBlock { Text = "hover me", ToolTip = "soon" };
        ToolTipService.SetInitialShowDelay(plain, 20);
        var host = new ControlTestHost(plain, 30, 4);
        host.RenderFrame();
        int repaints = 0;
        host.Window.VisualChanged += (_, _) => Interlocked.Increment(ref repaints);

        host.MouseMove(1, 0);
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (host.Window.ToolTips.Current == null && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(10);
            // Hosts lay the window out before every frame; that pass shows a tip whose delay ran out.
            host.RenderFrame();
        }

        Assert.NotNull(host.Window.ToolTips.Current);
        Assert.True(Volatile.Read(ref repaints) > 0);
    }

    [Fact]
    public void ToolTipServiceIsEnabledFalse_SuppressesTheTip()
    {
        var plain = new TextBlock { Text = "x", ToolTip = "never" };
        ToolTipService.SetInitialShowDelay(plain, 0);
        ToolTipService.SetIsEnabled(plain, false);
        var host = new ControlTestHost(plain, 20, 3);
        host.RenderFrame();

        host.MouseMove(0, 0);

        Assert.Null(host.Window.ToolTips.Current);
    }

    [Fact]
    public void AnElementAsTheTip_IsPresentedInsideTheBox()
    {
        var content = new StackPanel();
        content.AddChild(new TextBlock { Text = "Bold" });
        content.AddChild(new TextBlock { Text = "idea" });
        var plain = new TextBlock { Text = "x", ToolTip = content };
        ToolTipService.SetInitialShowDelay(plain, 0);
        var host = new ControlTestHost(plain, 20, 5);
        host.RenderFrame();

        host.MouseMove(0, 0);
        var frame = host.RenderFrame();

        Assert.Equal(" Bold ", ControlTestHost.Row(frame, 1)[..6]);
        Assert.Equal(" idea ", ControlTestHost.Row(frame, 2)[..6]);
    }

    [Fact]
    public void NearTheBottomEdge_TheTipOpensAboveThePointer()
    {
        var bottom = new TextBlock { Text = "bottom", ToolTip = "above" };
        ToolTipService.SetInitialShowDelay(bottom, 0);
        var panel = new StackPanel();
        panel.AddChild(new TextBlock { Text = "0" });
        panel.AddChild(new TextBlock { Text = "1" });
        panel.AddChild(bottom);
        var host = new ControlTestHost(panel, 20, 3);
        host.RenderFrame();

        host.MouseMove(1, 2);

        Assert.Equal(1, host.Window.ToolTips.Current!.RenderSize.Y);
        Assert.Equal(" above ", ControlTestHost.Row(host.RenderFrame(), 1).Substring(1, 7));
    }

    [Fact]
    public void LongText_WrapsAtMaxTextWidth()
    {
        var tip = new ToolTip { Content = "one two three four five", MaxTextWidth = 9 };
        var plain = new TextBlock { Text = "x", ToolTip = tip };
        ToolTipService.SetInitialShowDelay(plain, 0);
        var host = new ControlTestHost(plain, 30, 6);
        host.RenderFrame();

        host.MouseMove(0, 0);
        var frame = host.RenderFrame();

        Assert.Equal(new Rect(0, 1, 11, 3), tip.RenderSize);
        Assert.Equal(" one two   ", ControlTestHost.Row(frame, 1)[..11]);
        Assert.Equal(" three     ", ControlTestHost.Row(frame, 2)[..11]);
        Assert.Equal(" four five ", ControlTestHost.Row(frame, 3)[..11]);
    }

    [Theory]
    [InlineData("Dark")]
    [InlineData("Light")]
    [InlineData("TurboPascal")]
    [InlineData("QuickBasic")]
    public void EveryTheme_GivesTheTipAnOpaqueBoxWithReadableText(string themeName)
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.FromName(themeName)!);
        var (page, host) = CreatePage();

        var p = Hover(host, page.Save);
        var frame = host.RenderFrame();

        var tip = host.Window.ToolTips.Current!;
        Assert.NotNull(tip.Background);
        var letter = frame.GetPixel(p.X + 1, p.Y + 1);
        Assert.Equal('S', letter.Character);
        Assert.Equal(tip.Background!.Value, letter.Background);
        Assert.NotEqual(letter.Background, letter.Foreground);
    }
}
