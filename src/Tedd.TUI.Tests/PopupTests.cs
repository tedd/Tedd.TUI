using System.Text;
using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Tests;

/// <summary>
/// Popup opened by a ToggleButton the WPF way (IsOpen bound to IsChecked, PlacementTarget bound
/// by ElementName), driven only through window input: opening, light dismiss, Escape, Tab order,
/// placement, scrolling, and the values its content inherits from the page.
/// </summary>
public class PopupTests
{
    private const string X = "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    private const string PageXaml = @"
<StackPanel " + X + @">
  <StackPanel Orientation='Horizontal'>
    <ToggleButton x:Name='Toggle' Content='Help' />
    <Popup x:Name='Pop' PlacementTarget='{Binding ElementName=Toggle}' StaysOpen='False'
           IsOpen='{Binding IsChecked, ElementName=Toggle}' Opened='OnOpened' Closed='OnClosed'>
      <Border x:Name='Box' Background='DarkBlue'>
        <TextBox x:Name='Inner' Text='inside' Width='10' />
      </Border>
    </Popup>
    <Button x:Name='Other' Content='Other' Click='OnOther' />
  </StackPanel>
  <TextBlock x:Name='Below' Text='below' />
</StackPanel>";

    private sealed class PageController
    {
        public ToggleButton Toggle = null!;
        public Popup Pop = null!;
        public Border Box = null!;
        public TextBox Inner = null!;
        public Button Other = null!;
        public TextBlock Below = null!;
        public int OpenedCount;
        public int ClosedCount;
        public int OtherClicks;

        private void OnOpened() => OpenedCount++;

        private void OnClosed() => ClosedCount++;

        private void OnOther() => OtherClicks++;
    }

    private static (PageController Page, ControlTestHost Host) CreatePage()
    {
        var page = new PageController();
        var host = new ControlTestHost(XamlLoader.Load(PageXaml, page), 40, 12);
        host.RenderFrame();
        return (page, host);
    }

    private static (PageController Page, ControlTestHost Host) CreateOpenPage()
    {
        var (page, host) = CreatePage();
        host.Click(page.Toggle, 1, 0);
        host.RenderFrame();
        return (page, host);
    }

    [Fact]
    public void ClickingTheToggle_OpensThePopupRightBelowIt()
    {
        var (page, host) = CreatePage();

        host.Click(page.Toggle, 1, 0);
        var frame = host.RenderFrame();

        Assert.True(page.Pop.IsOpen);
        Assert.Equal(1, page.OpenedCount);
        var toggleAt = page.Toggle.PointToScreen(new Point(0, 0));
        var boxAt = page.Box.PointToScreen(new Point(0, 0));
        Assert.Equal(toggleAt.X, boxAt.X);
        Assert.Equal(toggleAt.Y + page.Toggle.RenderSize.Height, boxAt.Y);
        var innerAt = page.Inner.PointToScreen(new Point(0, 0));
        Assert.Equal("inside", ControlTestHost.Row(frame, innerAt.Y).Substring(innerAt.X, 6));
    }

    [Fact]
    public void AClickOutside_ClosesTheLightDismissPopup_AndUnchecksTheToggle()
    {
        var (page, host) = CreateOpenPage();

        host.Click(page.Other, 1, 0);

        Assert.False(page.Pop.IsOpen);
        Assert.Equal(false, page.Toggle.IsChecked);
        Assert.Equal(1, page.ClosedCount);
        // The click that dismisses the popup still reaches what it was aimed at.
        Assert.Equal(1, page.OtherClicks);
        Assert.DoesNotContain("inside", VirtualBufferAssertions.GetText(host.RenderFrame()));
    }

    [Fact]
    public void ClickingTheToggleAgain_ClosesThePopup_InsteadOfReopeningIt()
    {
        var (page, host) = CreateOpenPage();

        host.Click(page.Toggle, 1, 0);

        Assert.False(page.Pop.IsOpen);
        Assert.Equal(false, page.Toggle.IsChecked);
        Assert.Equal(1, page.OpenedCount);
    }

    [Fact]
    public void ClickingInsideThePopup_KeepsItOpen_AndFocusesTheControlThere()
    {
        var (page, host) = CreateOpenPage();

        host.Click(page.Inner, 1, 0);

        Assert.True(page.Pop.IsOpen);
        Assert.True(page.Inner.IsFocused);
    }

    [Fact]
    public void Escape_ClosesThePopup_AndGivesFocusBackToTheToggle()
    {
        var (page, host) = CreateOpenPage();
        host.Click(page.Inner, 1, 0);

        host.PressKey(ConsoleKey.Escape);

        Assert.False(page.Pop.IsOpen);
        Assert.True(page.Toggle.IsFocused);
        Assert.False(page.Inner.IsFocused);
    }

    [Fact]
    public void Tab_WalksIntoThePopupAfterTheToggle_AndLeavingItClosesIt()
    {
        var (page, host) = CreateOpenPage();
        Assert.True(page.Toggle.IsFocused);

        host.PressKey(ConsoleKey.Tab);
        Assert.True(page.Inner.IsFocused);
        Assert.True(page.Pop.IsOpen);

        host.PressKey(ConsoleKey.Tab);
        Assert.True(page.Other.IsFocused);
        Assert.False(page.Pop.IsOpen);
        Assert.Equal(false, page.Toggle.IsChecked);
    }

    [Fact]
    public void TypingIntoThePopup_LandsInItsTextBox()
    {
        var (page, host) = CreateOpenPage();
        host.PressKey(ConsoleKey.Tab);

        host.Type("!");

        Assert.Equal("inside!", page.Inner.Text);
    }

    [Fact]
    public void APopupThatStaysOpen_SurvivesClicksOutside()
    {
        var (page, host) = CreatePage();
        page.Pop.StaysOpen = true;
        host.Click(page.Toggle, 1, 0);
        host.RenderFrame();

        host.Click(page.Other, 1, 0);

        Assert.True(page.Pop.IsOpen);
        Assert.Equal(1, page.OtherClicks);
    }

    private sealed class ScrollController
    {
        public ScrollViewer Scroller = null!;
        public ToggleButton Toggle = null!;
        public TextBlock Tip = null!;
    }

    [Fact]
    public void AnOpenPopup_FollowsItsTargetWhenThePageScrolls()
    {
        var xaml = new StringBuilder("<ScrollViewer x:Name='Scroller' " + X + "><StackPanel>");
        for (int i = 0; i < 3; i++)
            xaml.Append($"<TextBlock Text='row {i}' />");
        xaml.Append("<ToggleButton x:Name='Toggle' Content='Help' />");
        xaml.Append("<Popup PlacementTarget='{Binding ElementName=Toggle}' IsOpen='{Binding IsChecked, ElementName=Toggle}'>");
        xaml.Append("<TextBlock x:Name='Tip' Text='tip text' Background='DarkBlue' /></Popup>");
        for (int i = 4; i < 40; i++)
            xaml.Append($"<TextBlock Text='row {i}' />");
        xaml.Append("</StackPanel></ScrollViewer>");
        var page = new ScrollController();
        var host = new ControlTestHost(XamlLoader.Load(xaml.ToString(), page), 30, 10);
        host.RenderFrame();
        host.Click(page.Toggle, 1, 0);
        host.RenderFrame();
        int before = page.Tip.PointToScreen(new Point(0, 0)).Y;

        host.MouseWheel(25, 0, -MouseWheelEventArgs.WheelNotch);
        var frame = host.RenderFrame();

        Assert.True(page.Scroller.VerticalOffset > 0);
        var toggleAt = page.Toggle.PointToScreen(new Point(0, 0));
        var tipAt = page.Tip.PointToScreen(new Point(0, 0));
        Assert.Equal(before - page.Scroller.VerticalOffset, tipAt.Y);
        Assert.Equal(toggleAt.Y + page.Toggle.RenderSize.Height, tipAt.Y);
        Assert.Equal("tip text", ControlTestHost.Row(frame, tipAt.Y).Substring(tipAt.X, 8));
    }

    private sealed class PlacementController
    {
        public Button Target = null!;
    }

    private static (Button Target, TextBlock Content, ControlTestHost Host) PlaceAround(PlacementMode placement, int horizontalOffset = 0, int verticalOffset = 0)
    {
        var xaml = new StringBuilder("<StackPanel " + X + ">");
        for (int i = 0; i < 5; i++)
            xaml.Append($"<TextBlock Text='{i}' />");
        xaml.Append("<StackPanel Orientation='Horizontal'><TextBlock Text='          ' /><Button x:Name='Target' Content='T' /></StackPanel>");
        xaml.Append("</StackPanel>");
        var page = new PlacementController();
        var root = (StackPanel)XamlLoader.Load(xaml.ToString(), page);
        var content = new TextBlock { Text = "12345" };
        var popup = new Popup
        {
            PlacementTarget = page.Target,
            Placement = placement,
            HorizontalOffset = horizontalOffset,
            VerticalOffset = verticalOffset,
            Child = content
        };
        root.AddChild(popup);
        var host = new ControlTestHost(root, 40, 12);
        host.RenderFrame();
        popup.IsOpen = true;
        host.RenderFrame();
        return (page.Target, content, host);
    }

    [Theory]
    [InlineData(PlacementMode.Bottom)]
    [InlineData(PlacementMode.Top)]
    [InlineData(PlacementMode.Right)]
    [InlineData(PlacementMode.Left)]
    [InlineData(PlacementMode.Center)]
    [InlineData(PlacementMode.Relative)]
    public void Placement_PutsThePopupOnThatSideOfItsTarget(PlacementMode placement)
    {
        var (target, content, _) = PlaceAround(placement);
        var t = target.PointToScreen(new Point(0, 0));
        int tw = target.RenderSize.Width;
        int th = target.RenderSize.Height;

        var expected = placement switch
        {
            PlacementMode.Bottom => new Point(t.X, t.Y + th),
            PlacementMode.Top => new Point(t.X, t.Y - 1),
            PlacementMode.Right => new Point(t.X + tw, t.Y),
            PlacementMode.Left => new Point(t.X - 5, t.Y),
            PlacementMode.Center => new Point(Math.Max(0, t.X + (tw - 5) / 2), t.Y + (th - 1) / 2),
            _ => new Point(t.X, t.Y),
        };

        Assert.Equal(expected, content.PointToScreen(new Point(0, 0)));
    }

    [Fact]
    public void Offsets_MoveThePopupFromItsPlacedPosition()
    {
        var (target, content, _) = PlaceAround(PlacementMode.Relative, horizontalOffset: 2, verticalOffset: 1);
        var t = target.PointToScreen(new Point(0, 0));

        Assert.Equal(new Point(t.X + 2, t.Y + 1), content.PointToScreen(new Point(0, 0)));
    }

    [Fact]
    public void AbsolutePlacement_UsesTheOffsetsFromTheWindowCorner()
    {
        var (_, content, _) = PlaceAround(PlacementMode.Absolute, horizontalOffset: 3, verticalOffset: 4);

        Assert.Equal(new Point(3, 4), content.PointToScreen(new Point(0, 0)));
    }

    [Fact]
    public void APopupThatDoesNotFitBelow_OpensAboveItsTarget()
    {
        var target = new TextBlock { Text = "target" };
        var content = new TextBlock { Text = "tip" };
        var panel = new StackPanel();
        panel.AddChild(new TextBlock { Text = "0" });
        panel.AddChild(new TextBlock { Text = "1" });
        panel.AddChild(target);
        panel.AddChild(new Popup { PlacementTarget = target, Child = content, IsOpen = true });
        var host = new ControlTestHost(panel, 20, 3);

        var frame = host.RenderFrame();

        Assert.Equal(new Point(0, 1), content.PointToScreen(new Point(0, 0)));
        Assert.StartsWith("tip", ControlTestHost.Row(frame, 1));
    }

    [Fact]
    public void IsOpenSetInXaml_OpensOnTheFirstLayoutPass()
    {
        const string xaml = @"
<StackPanel " + X + @">
  <TextBlock Text='page' />
  <Popup IsOpen='True' Placement='Absolute' HorizontalOffset='5' VerticalOffset='2'>
    <TextBlock Text='Hello' />
  </Popup>
</StackPanel>";
        var host = new ControlTestHost(XamlLoader.Load(xaml, new object()), 20, 5);

        var frame = host.RenderFrame();

        Assert.Equal("Hello", ControlTestHost.Row(frame, 2).Substring(5, 5));
        Assert.StartsWith("page", ControlTestHost.Row(frame, 0));
    }

    private sealed record Person(string Name);

    private sealed class DataController
    {
        public StackPanel Root = null!;
    }

    [Fact]
    public void ThePopupContent_InheritsTheDataContextOfThePlaceItIsDeclared()
    {
        const string xaml = @"
<StackPanel x:Name='Root' " + X + @">
  <Popup IsOpen='True' Placement='Absolute'>
    <TextBlock Text='{Binding Name}' />
  </Popup>
</StackPanel>";
        var page = new DataController();
        var root = XamlLoader.Load(xaml, page);
        root.DataContext = new Person("Ada");
        var host = new ControlTestHost(root, 20, 3);

        Assert.StartsWith("Ada", ControlTestHost.Row(host.RenderFrame(), 0));

        root.DataContext = new Person("Grace");

        Assert.StartsWith("Grace", ControlTestHost.Row(host.RenderFrame(), 0));
    }

    private sealed class SourceController
    {
        public TextBox Source = null!;
    }

    [Fact]
    public void ElementNameBindingsInsideThePopup_ResolveToThePage()
    {
        const string xaml = @"
<StackPanel " + X + @">
  <TextBox x:Name='Source' Text='typed' Width='10' />
  <Popup IsOpen='True' Placement='Absolute' VerticalOffset='3'>
    <TextBlock Text='{Binding Text, ElementName=Source}' />
  </Popup>
</StackPanel>";
        var page = new SourceController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, page), 20, 5);

        Assert.StartsWith("typed", ControlTestHost.Row(host.RenderFrame(), 3));

        page.Source.Focus();
        host.PressKey(ConsoleKey.End);
        host.Type("!");

        Assert.StartsWith("typed!", ControlTestHost.Row(host.RenderFrame(), 3));
    }

    private sealed class GridController
    {
        public Button Under = null!;
        public int UnderClicks;

        private void OnUnder() => UnderClicks++;
    }

    [Fact]
    public void APopupSharingAGridCell_DoesNotSwallowClicksOnItsSibling()
    {
        const string xaml = @"
<Grid " + X + @">
  <Button x:Name='Under' Content='Under' Click='OnUnder' />
  <Popup Placement='Absolute' VerticalOffset='8'>
    <TextBlock Text='x' />
  </Popup>
</Grid>";
        var page = new GridController();
        var host = new ControlTestHost(XamlLoader.Load(xaml, page), 20, 10);
        host.RenderFrame();

        host.Click(page.Under, 1, 0);

        Assert.Equal(1, page.UnderClicks);
    }
}
