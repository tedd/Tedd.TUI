using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests.Composition;

/// <summary>
/// A page declared in XAML with scroll surfaces inside a scroll surface: an outer
/// ScrollViewer over a stack that holds a Border-framed ListBox (which scrolls itself), a
/// collapsed Expander hiding a TextEditor, a WrapPanel of buttons and trailing text. The
/// tests check where wheel, keyboard and clicks land, that the right surface scrolls, and
/// that the rest of the grid stays untouched while it does.
/// </summary>
public class NestedScrollingCompositionTests
{
    private const string Xaml = @"
<ScrollViewer xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
              x:Name='Outer' Width='40' Height='12' VerticalScrollBarVisibility='Visible'>
  <StackPanel>
    <TextBlock Text='Top of page' />
    <Border x:Name='ListFrame' Height='8' VerticalScrollBarVisibility='Auto'>
      <ListBox x:Name='List' />
    </Border>
    <Expander x:Name='More' Header='More settings'>
      <Border x:Name='EditorFrame' Height='6'>
        <TextEditor x:Name='Editor' />
      </Border>
    </Expander>
    <WrapPanel x:Name='Buttons' />
    <TextBlock Text='Bottom of page' />
  </StackPanel>
</ScrollViewer>";

    private sealed class Controller
    {
        public ScrollViewer Outer = null!;
        public Border ListFrame = null!;
        public ListBox List = null!;
        public Expander More = null!;
        public Border EditorFrame = null!;
        public TextEditor Editor = null!;
        public WrapPanel Buttons = null!;

        public readonly List<Button> ButtonControls = new();
        public readonly List<string> Clicked = new();
    }

    private const int Width = 50;
    private const int Height = 14;
    private const int BarX = 39;

    private static (Controller Controller, ControlTestHost Host) Create()
    {
        var c = new Controller();
        var root = XamlLoader.Load(Xaml, c);

        for (int i = 0; i < 20; i++)
            c.List.Items.Add($"item{i:00}");

        for (int i = 0; i < 20; i++)
        {
            string name = "B" + i;
            var button = new Button { Content = name };
            button.Click += (_, _) => c.Clicked.Add(name);
            c.Buttons.AddChild(button);
            c.ButtonControls.Add(button);
        }

        var host = new ControlTestHost(root, Width, Height);
        host.RenderFrame();
        return (c, host);
    }

    private static string ListRows(ControlTestHost host, Controller c)
    {
        var frame = host.Render();
        var at = c.List.PointToScreen(new Point(0, 0));
        var rows = new System.Text.StringBuilder();
        for (int y = 0; y < c.List.RenderSize.Height; y++)
            rows.Append(ControlTestHost.Row(frame, at.Y + y)).Append('\n');
        return rows.ToString();
    }

    [Fact]
    public void FirstFrame_ShowsTheTopOfThePage_WithBothScrollBars()
    {
        var (c, host) = Create();

        var frame = host.RenderFrame();

        Assert.StartsWith("Top of page", ControlTestHost.Row(frame, 0));
        var rows = ListRows(host, c);
        Assert.Contains("item00", rows);
        Assert.DoesNotContain("item04", rows);
        // Outer bar on the viewer's last column, inner bar on the list's last column.
        for (int y = 0; y < 12; y++)
            Assert.Contains(frame.GetPixel(BarX, y).Character, "▲▼░█");
        var list = c.List.PointToScreen(new Point(0, 0));
        Assert.Contains(frame.GetPixel(list.X + c.List.RenderSize.Width - 1, list.Y).Character, "▲▼░█");
        Assert.False(c.ListFrame.IsVerticalScrollBarShown);
    }

    [Fact]
    public void WheelOverTheInnerList_ScrollsTheList_NotThePage()
    {
        var (c, host) = Create();
        var list = c.List.PointToScreen(new Point(0, 0));

        host.MouseWheel(list.X + 2, list.Y + 1, -MouseWheelEventArgs.WheelNotch);

        Assert.Equal(0, c.Outer.VerticalOffset);
        var rows = ListRows(host, c);
        Assert.DoesNotContain("item00", rows);
        Assert.Contains("item03", rows);
    }

    [Fact]
    public void WheelOutsideTheInnerList_ScrollsThePage()
    {
        var (c, host) = Create();
        var before = host.RenderFrame();

        host.MouseWheel(3, 0, -MouseWheelEventArgs.WheelNotch);

        Assert.Equal(ScrollViewer.WheelScrollLines, c.Outer.VerticalOffset);
        var after = host.RenderFrame();
        Assert.DoesNotContain("Top of page", VirtualBufferAssertions.GetText(after));
        // Cells right of the viewer never belonged to it and must not change.
        for (int y = 0; y < Height; y++)
            for (int x = BarX + 1; x < Width; x++)
                Assert.Equal(before.GetPixel(x, y), after.GetPixel(x, y));
    }

    [Fact]
    public void ArrowKeysInTheList_MoveTheSelection_AndScrollItIntoView()
    {
        var (c, host) = Create();
        var before = host.RenderFrame();

        host.Click(c.List, 1, 0);
        Assert.True(c.List.IsFocused);
        Assert.Equal(0, c.List.SelectedIndex);

        for (int i = 0; i < 6; i++)
            host.PressKey(ConsoleKey.DownArrow);

        Assert.Equal(6, c.List.SelectedIndex);
        Assert.Contains("item06", ListRows(host, c));

        // The page did not move: the rows above and below the list frame are unchanged.
        var after = host.Render();
        Assert.Equal(0, c.Outer.VerticalOffset);
        Assert.Equal(ControlTestHost.Row(before, 0), ControlTestHost.Row(after, 0));
        Assert.Equal(ControlTestHost.Row(before, 9), ControlTestHost.Row(after, 9));
    }

    [Fact]
    public void ExpandingTheExpander_GrowsThePage_AndTheOuterBarFollows()
    {
        var (c, host) = Create();
        host.RenderFrame();
        c.Outer.ScrollToVerticalOffset(999);
        int maxBefore = c.Outer.VerticalOffset;
        c.Outer.ScrollToVerticalOffset(0);
        Assert.False(c.More.IsExpanded);

        host.Click(c.More, 1, 0);

        Assert.True(c.More.IsExpanded);
        var frame = host.RenderFrame();
        Assert.Contains("┌", VirtualBufferAssertions.GetText(frame));

        c.Outer.ScrollToVerticalOffset(999);
        Assert.Equal(maxBefore + 6, c.Outer.VerticalOffset);
    }

    [Fact]
    public void ExpanderKeyboard_SpaceCollapses_EnterExpands()
    {
        var (c, host) = Create();
        host.Click(c.More, 1, 0);
        Assert.True(c.More.IsExpanded);
        Assert.True(c.More.IsFocused);

        host.PressKey(ConsoleKey.Spacebar, ' ');
        Assert.False(c.More.IsExpanded);

        host.PressKey(ConsoleKey.Enter);
        Assert.True(c.More.IsExpanded);
    }

    [Fact]
    public void EditorInsideTheExpander_TakesTypingOnceExpandedAndClicked()
    {
        var (c, host) = Create();
        host.Click(c.More, 1, 0);
        host.RenderFrame();

        // The editor frame opens below the viewer's fold; bring it into view first.
        c.Outer.ScrollToVerticalOffset(8);
        host.RenderFrame();
        var at = c.Editor.PointToScreen(new Point(0, 0));
        Assert.InRange(at.Y, 0, 11);

        host.Click(c.Editor, 0, 0);
        Assert.True(c.Editor.IsFocused);
        host.Type("hi");

        Assert.StartsWith("hi", c.Editor.Text);
        var frame = host.RenderFrame();
        Assert.Contains("hi", ControlTestHost.Row(frame, at.Y));
    }

    [Fact]
    public void ButtonsBelowTheFold_OnlyReactOnceScrolledIntoView()
    {
        var (c, host) = Create();
        host.RenderFrame();
        var target = c.ButtonControls[19];
        var where = target.PointToScreen(new Point(2, 1));

        // Before scrolling the button lies past the bottom of the viewer: whatever is at
        // its future screen position, it is not the button.
        var hit = host.Window.InputHitTest(where.X, where.Y);
        Assert.False(ReferenceEquals(hit?.Element, target));
        Assert.Empty(c.Clicked);

        c.Outer.ScrollToVerticalOffset(999);
        host.RenderFrame();

        host.Click(target, 2, 1);

        Assert.Equal(new[] { "B19" }, c.Clicked);
        // The list frame has scrolled off the top: nothing at its old rows is a list.
        var oldList = host.Window.InputHitTest(5, 3);
        Assert.Null(oldList?.Element.FindAncestor<ListBox>() ?? oldList?.Element as ListBox);
    }

    [Fact]
    public void ScrollingThePage_KeepsEveryButtonClickMappedToItsOwnHandler()
    {
        var (c, host) = Create();
        host.RenderFrame();

        // Six notches: the page stops at its last offset, then every visible button gets clicked.
        for (int i = 0; i < 6; i++)
            host.MouseWheel(3, 0, -MouseWheelEventArgs.WheelNotch);
        host.RenderFrame();

        var expected = new List<string>();
        foreach (var button in c.ButtonControls)
        {
            var at = button.PointToScreen(new Point(0, 0));
            if (at.Y < 0 || at.Y + button.RenderSize.Height > 12) continue;
            host.Click(button, 1, 1);
            expected.Add((string)button.Content!);
        }

        Assert.NotEmpty(expected);
        Assert.Equal(expected, c.Clicked);
    }
}
