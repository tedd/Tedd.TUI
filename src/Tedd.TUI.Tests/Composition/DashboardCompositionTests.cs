using System.Text;
using Tedd.TUI.Markdown;
using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests.Composition;

/// <summary>
/// A whole application shell declared in XAML the way a WPF window would be: a DockPanel
/// with a menu bar on top, a status line at the bottom and a TabControl filling the rest,
/// whose pages nest a GroupBox around form controls and a ScrollViewer around markdown.
/// Every test drives it through the same window pipeline the platform hosts use (hit
/// testing, focus, routed events, layout, render) and checks what actually ends up in the
/// cell grid, not just control state.
/// </summary>
public class DashboardCompositionTests
{
    private const string Xaml = @"
<DockPanel xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' LastChildFill='True'>
  <MenuBar DockPanel.Dock='Top'>
    <MenuItem x:Name='FileMenu'>
      <MenuItem.Header><TextBlock Text=' File ' /></MenuItem.Header>
      <MenuItem.Items>
        <MenuItem x:Name='NewItem' Command='OnNew'>
          <MenuItem.Header><TextBlock Text=' New ' /></MenuItem.Header>
        </MenuItem>
        <MenuItem x:Name='ExitItem' Command='OnExit'>
          <MenuItem.Header><TextBlock Text=' Exit ' /></MenuItem.Header>
        </MenuItem>
      </MenuItem.Items>
    </MenuItem>
  </MenuBar>
  <TextBlock DockPanel.Dock='Bottom' x:Name='Status' Text='Ready' />
  <TabControl x:Name='Tabs'>
    <TabItem Header='Form'>
      <GroupBox Header='Details'>
        <StackPanel>
          <TextBlock Text='Name:' />
          <TextBox x:Name='NameBox' Width='20' />
          <CheckBox x:Name='Agree' Content='Agree' />
          <Button x:Name='Save' Content='Save' Click='OnSave' />
        </StackPanel>
      </GroupBox>
    </TabItem>
    <TabItem Header='Notes'>
      <ScrollViewer x:Name='NotesScroll' VerticalScrollBarVisibility='Visible'>
        <MarkdownView x:Name='Notes' />
      </ScrollViewer>
    </TabItem>
  </TabControl>
</DockPanel>";

    private sealed class Controller
    {
        public TextBlock Status = null!;
        public TabControl Tabs = null!;
        public TextBox NameBox = null!;
        public CheckBox Agree = null!;
        public Button Save = null!;
        public ScrollViewer NotesScroll = null!;
        public MarkdownView Notes = null!;
        public MenuItem FileMenu = null!;
        public MenuItem NewItem = null!;
        public MenuItem ExitItem = null!;

        public int Saves;
        public int News;
        public int Exits;

        private void OnSave()
        {
            Saves++;
            Status.Text = "Saved " + NameBox.Text;
        }

        private void OnNew() => News++;

        private void OnExit() => Exits++;
    }

    private const int Width = 80;
    private const int Height = 24;

    private static (Controller Controller, ControlTestHost Host) Create()
    {
        var controller = new Controller();
        var root = XamlLoader.Load(Xaml, controller);

        var notes = new StringBuilder("# Heading one\n\n");
        for (int i = 0; i < 40; i++)
            notes.Append("Note line ").Append(i).Append(" with **bold** text.\n\n");
        controller.Notes.Text = notes.ToString();

        var host = new ControlTestHost(root, Width, Height);
        host.RenderFrame();
        return (controller, host);
    }

    [Fact]
    public void Shell_PutsEveryRegionWhereTheDockPanelLaysItOut()
    {
        var (_, host) = Create();

        var frame = host.RenderFrame();

        Assert.Contains(" File ", ControlTestHost.Row(frame, 0));
        Assert.StartsWith("Ready", ControlTestHost.Row(frame, Height - 1));
        // The tab strip is the first row the TabControl owns, directly under the menu.
        Assert.Contains(" Form ", ControlTestHost.Row(frame, 1));
        Assert.Contains(" Notes ", ControlTestHost.Row(frame, 1));

        var text = VirtualBufferAssertions.GetText(frame);
        Assert.Contains("Details", text);
        Assert.Contains("Name:", text);
        Assert.Contains("Agree", text);
        Assert.Contains("Save", text);
        // The second page is not rendered while the first is selected.
        Assert.DoesNotContain("Heading one", text);
    }

    [Fact]
    public void ClickingTheTextBox_ThenTyping_PutsTheTextInTheGrid()
    {
        var (c, host) = Create();

        host.Click(c.NameBox, 1, 0);
        Assert.True(c.NameBox.IsFocused);

        host.Type("Ada");

        Assert.Equal("Ada", c.NameBox.Text);
        var frame = host.RenderFrame();
        var at = c.NameBox.PointToScreen(new Point(0, 0));
        Assert.Contains("Ada", ControlTestHost.Row(frame, at.Y));
    }

    [Fact]
    public void ClickingTheCheckBox_TogglesItAndRedrawsTheMark()
    {
        var (c, host) = Create();
        var at = c.Agree.PointToScreen(new Point(0, 0));
        string before = ControlTestHost.Row(host.RenderFrame(), at.Y);
        Assert.Contains("Agree", before);

        host.Click(c.Agree, 1, 0);

        Assert.True(c.Agree.IsFocused);
        Assert.True(c.Agree.IsChecked);
        string after = ControlTestHost.Row(host.RenderFrame(), at.Y);
        Assert.Contains("Agree", after);
        Assert.NotEqual(before, after);

        // Space toggles it back from the keyboard, and the mark clears again.
        host.PressKey(ConsoleKey.Spacebar, ' ');

        Assert.False(c.Agree.IsChecked);
        Assert.Equal(before, ControlTestHost.Row(host.RenderFrame(), at.Y));
    }

    [Fact]
    public void ClickingSave_RunsTheControllerHandler_WhichUpdatesTheStatusLine()
    {
        var (c, host) = Create();
        host.Click(c.NameBox, 1, 0);
        host.Type("Bo");

        host.Click(c.Save, 2, 1);

        Assert.Equal(1, c.Saves);
        var frame = host.RenderFrame();
        Assert.StartsWith("Saved Bo", ControlTestHost.Row(frame, Height - 1));
    }

    [Fact]
    public void TabKey_MovesFocusThroughTheFormControlsInOrder()
    {
        var (c, host) = Create();
        host.Click(c.NameBox, 1, 0);

        host.PressKey(ConsoleKey.Tab);
        Assert.True(c.Agree.IsFocused);

        host.PressKey(ConsoleKey.Tab);
        Assert.True(c.Save.IsFocused);

        host.PressKey(ConsoleKey.Tab, modifiers: ConsoleModifiers.Shift);
        Assert.True(c.Agree.IsFocused);
        Assert.False(c.Save.IsFocused);
    }

    [Fact]
    public void ClickingTheNotesTab_ShowsTheMarkdownPage_AndTheWheelScrollsIt()
    {
        var (c, host) = Create();
        var tabs = c.Tabs.PointToScreen(new Point(0, 0));

        // " Form " occupies the first six header cells, then a gap, then " Notes ".
        host.Click(tabs.X + 8, tabs.Y);

        Assert.Equal(1, c.Tabs.SelectedIndex);
        var frame = host.RenderFrame();
        var text = VirtualBufferAssertions.GetText(frame);
        Assert.Contains("Heading one", text);
        Assert.DoesNotContain("Details", text);

        var viewer = c.NotesScroll.PointToScreen(new Point(0, 0));
        int barX = viewer.X + c.NotesScroll.RenderSize.Width - 1;
        host.MouseWheel(viewer.X + 5, viewer.Y + 3, -MouseWheelEventArgs.WheelNotch);

        Assert.Equal(ScrollViewer.WheelScrollLines, c.NotesScroll.VerticalOffset);
        frame = host.RenderFrame();
        Assert.DoesNotContain("Heading one", VirtualBufferAssertions.GetText(frame));
        Assert.Contains("Note line 2", VirtualBufferAssertions.GetText(frame));
        for (int y = 0; y < c.NotesScroll.RenderSize.Height; y++)
            Assert.Contains(frame.GetPixel(barX, viewer.Y + y).Character, "▲▼░█");
    }

    [Fact]
    public void SwitchingTabs_KeepsTheChromeAroundThePageUntouched()
    {
        var (c, host) = Create();
        var before = host.RenderFrame();
        var tabs = c.Tabs.PointToScreen(new Point(0, 0));

        host.Click(tabs.X + 8, tabs.Y);
        var after = host.RenderFrame();

        // Menu row and status row belong to the shell, not the page.
        Assert.Equal(ControlTestHost.Row(before, 0), ControlTestHost.Row(after, 0));
        Assert.Equal(ControlTestHost.Row(before, Height - 1), ControlTestHost.Row(after, Height - 1));
    }

    [Fact]
    public void OpeningTheFileMenu_DrawsThePopupOverThePage_AndItsCommandRuns()
    {
        var (c, host) = Create();
        var initial = host.RenderFrame();
        var menu = c.FileMenu.PointToScreen(new Point(0, 0));

        host.Click(menu.X + 2, menu.Y);

        Assert.NotNull(host.Window.Overlay);
        var open = host.RenderFrame();
        Assert.Contains(" New ", VirtualBufferAssertions.GetText(open));
        Assert.Contains(" Exit ", VirtualBufferAssertions.GetText(open));
        // The popup hangs below the menu bar, on top of the page.
        Assert.NotEqual(ControlTestHost.Row(initial, 1), ControlTestHost.Row(open, 1));

        host.Click(c.NewItem, 1, 0);

        Assert.Equal(1, c.News);
        Assert.Equal(0, c.Exits);
        Assert.Null(host.Window.Overlay);

        // With the popup gone the page underneath is back, cell for cell.
        var closed = host.RenderFrame();
        for (int y = 1; y < Height; y++)
            Assert.Equal(ControlTestHost.Row(initial, y), ControlTestHost.Row(closed, y));
    }

    [Fact]
    public void MenuKeyboard_DownAndEnter_RunsTheHighlightedCommand()
    {
        var (c, host) = Create();
        var menu = c.FileMenu.PointToScreen(new Point(0, 0));
        host.Click(menu.X + 2, menu.Y);
        Assert.NotNull(host.Window.Overlay);

        host.PressKey(ConsoleKey.DownArrow);
        host.PressKey(ConsoleKey.Enter);

        Assert.Equal(1, c.News + c.Exits);
    }
}
