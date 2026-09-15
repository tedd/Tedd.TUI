using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Tests;

/// <summary>
/// InfoBar in a XAML page: what it draws, how it closes (click, keyboard, binding), and that the
/// content below it moves up when it does.
/// </summary>
public class InfoBarTests
{
    private const string X = "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    private const string PageXaml = @"
<StackPanel " + X + @">
  <InfoBar x:Name='Info' Severity='Warning' Title='Disk almost full'
           Message='Only 2 GB left on drive C. Free some space to keep saving.' Closed='OnClosed' />
  <Button x:Name='Next' Content='Next' Click='OnNext' />
</StackPanel>";

    private sealed class PageController
    {
        public InfoBar Info = null!;
        public Button Next = null!;
        public int ClosedCount;
        public int NextClicks;

        private void OnClosed() => ClosedCount++;

        private void OnNext() => NextClicks++;
    }

    private static (PageController Page, ControlTestHost Host) CreatePage()
    {
        var page = new PageController();
        var host = new ControlTestHost(XamlLoader.Load(PageXaml, page), 40, 10);
        host.RenderFrame();
        return (page, host);
    }

    [Fact]
    public void TheBar_ShowsStripeIconTitleWrappedMessageAndCloseButton()
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.Dark);
        var (page, host) = CreatePage();

        var frame = host.RenderFrame();

        Assert.Equal("▌ ! Disk almost full", ControlTestHost.Row(frame, 0)[..20]);
        Assert.Equal("[x]", ControlTestHost.Row(frame, 0).Substring(36, 3));
        Assert.Equal("▌   Only 2 GB left on drive C. Free", ControlTestHost.Row(frame, 1).TrimEnd());
        Assert.Equal("▌   some space to keep saving.", ControlTestHost.Row(frame, 2).TrimEnd());
        for (int y = 0; y < 3; y++)
            Assert.Equal(page.Info.WarningColor, frame.GetPixel(0, y).Foreground);
        Assert.Equal(page.Info.WarningColor, frame.GetPixel(2, 0).Foreground);
        Assert.Equal(3, page.Next.RenderSize.Y);
    }

    [Fact]
    public void ClickingTheCloseButton_ClosesTheBar_AndTheContentBelowMovesUp()
    {
        var (page, host) = CreatePage();

        host.Click(37, 0);

        Assert.False(page.Info.IsOpen);
        Assert.Equal(1, page.ClosedCount);
        var frame = host.RenderFrame();
        Assert.Equal(0, page.Next.RenderSize.Y);
        Assert.DoesNotContain("Disk almost full", VirtualBufferAssertions.GetText(frame));
        Assert.Equal(0, page.NextClicks);
    }

    [Fact]
    public void ClickingTheMessage_LeavesTheBarOpen()
    {
        var (page, host) = CreatePage();

        host.Click(10, 1);

        Assert.True(page.Info.IsOpen);
        Assert.Equal(0, page.ClosedCount);
    }

    [Theory]
    [InlineData(ConsoleKey.Enter)]
    [InlineData(ConsoleKey.Spacebar)]
    [InlineData(ConsoleKey.Escape)]
    public void TheFocusedBar_ClosesFromTheKeyboard_AndFocusMovesOn(ConsoleKey key)
    {
        var (page, host) = CreatePage();
        host.Window.EnsureInitialFocus();
        Assert.True(page.Info.IsFocused);

        host.PressKey(key);

        Assert.False(page.Info.IsOpen);
        Assert.False(page.Info.IsFocused);
        Assert.True(page.Next.IsFocused);
        // The release of the key that closed the bar must not click the button that took focus.
        Assert.Equal(0, page.NextClicks);
    }

    private sealed class BindController
    {
        public CheckBox Show = null!;
        public InfoBar Info = null!;
        public TextBlock After = null!;
    }

    [Fact]
    public void IsOpen_BindsTwoWay_ToACheckBox()
    {
        const string xaml = @"
<StackPanel " + X + @">
  <CheckBox x:Name='Show' Content='Show tip' IsChecked='True' />
  <InfoBar x:Name='Info' Title='Tip' Message='Press F1 for help.' IsOpen='{Binding IsChecked, ElementName=Show}' />
  <TextBlock x:Name='After' Text='after' />
</StackPanel>";
        var page = new BindController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, page), 40, 8);
        host.RenderFrame();
        Assert.True(page.Info.IsOpen);
        int barY = page.Info.RenderSize.Y;
        Assert.Equal(barY + 2, page.After.RenderSize.Y);

        host.Click(37, barY);

        Assert.False(page.Info.IsOpen);
        Assert.Equal(false, page.Show.IsChecked);
        host.RenderFrame();
        Assert.Equal(barY, page.After.RenderSize.Y);

        host.Click(page.Show, 1, 0);

        Assert.True(page.Info.IsOpen);
        host.RenderFrame();
        Assert.Equal(barY + 2, page.After.RenderSize.Y);
    }

    [Theory]
    [InlineData(InfoBarSeverity.Informational, 'i')]
    [InlineData(InfoBarSeverity.Success, '√')]
    [InlineData(InfoBarSeverity.Warning, '!')]
    [InlineData(InfoBarSeverity.Error, '×')]
    public void TheSeverity_PicksTheIconAndAccentColour(InfoBarSeverity severity, char icon)
    {
        using var _ = ThemeManager.BeginScope(TuiThemes.Dark);
        var bar = new InfoBar { Severity = severity, Title = "T" };
        var host = new ControlTestHost(bar, 20, 2);

        var frame = host.RenderFrame();

        Assert.Equal(icon, frame.GetPixel(2, 0).Character);
        Assert.True(CellGlyph.IsSingleColumn(icon));
        Assert.Equal(bar.SeverityColor, frame.GetPixel(2, 0).Foreground);
        Assert.Equal(bar.SeverityColor, frame.GetPixel(0, 0).Foreground);
    }

    [Fact]
    public void ABarThatCannotClose_HasNoCloseButton_AndTabSkipsIt()
    {
        const string xaml = @"
<StackPanel " + X + @">
  <InfoBar x:Name='Info' Title='Read only' IsClosable='False' />
  <Button x:Name='Next' Content='Next' />
</StackPanel>";
        var page = new PageController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, page), 40, 6);

        var frame = host.RenderFrame();
        host.Window.EnsureInitialFocus();

        Assert.DoesNotContain("[x]", ControlTestHost.Row(frame, 0));
        Assert.True(page.Next.IsFocused);
    }

    [Fact]
    public void InAHorizontalStack_TheBarTakesItsNaturalWidth()
    {
        var bar = new InfoBar { Title = "Saved", IsClosable = false };
        var after = new TextBlock { Text = "X" };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.AddChild(bar);
        panel.AddChild(after);
        var host = new ControlTestHost(panel, 40, 2);

        host.RenderFrame();

        // Stripe, gap, icon and gap, then the title and one column of margin.
        Assert.Equal(4 + 5 + 1, bar.RenderSize.Width);
        Assert.Equal(bar.RenderSize.Width, after.RenderSize.X);
    }

    [Fact]
    public void ExplicitLineBreaksInTheMessage_AreKept()
    {
        var bar = new InfoBar { Message = "one\ntwo", IsClosable = false };
        var host = new ControlTestHost(bar, 20, 3);

        var frame = host.RenderFrame();

        Assert.Equal("▌ i one", ControlTestHost.Row(frame, 0).TrimEnd());
        Assert.Equal("▌   two", ControlTestHost.Row(frame, 1).TrimEnd());
    }
}
