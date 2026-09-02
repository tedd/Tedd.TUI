using Microsoft.AspNetCore.Components.Web;
using Tedd.TUI;
using Tedd.TUI.Controls.Primitives;
using Tedd.TUI.Markdown;
using Tedd.TUI.Platform.Blazor;

namespace Tedd.TUI.Platform.Blazor.Tests;

/// <summary>
/// Controls driven the way a browser drives them. The host receives container-relative pixels
/// and divides by the cell metrics it measured, so a control only responds where it is drawn if
/// that division is right — and the metrics differ between a canvas measuring a glyph advance
/// and a DOM grid measuring a hidden probe, which is also the difference a page can see between
/// WebAssembly and a server circuit. Gestures that depend on the mapping therefore run against
/// both. Selection modifiers, hover and drag arrive through the paths <c>tuiInterop.js</c> uses:
/// hover as a bare document move, drag as document moves that outlive the surface bounds.
/// </summary>
public class BlazorControlInputTests
{
    private const int CanvasCharWidth = 10;
    private const int CanvasCharHeight = 18;
    private const int DomCharWidth = 8;
    private const int DomCharHeight = 16;

    public static TheoryData<int, int> CellMetrics => new()
    {
        { CanvasCharWidth, CanvasCharHeight },
        { DomCharWidth, DomCharHeight }
    };

    private sealed class Surface
    {
        public required BlazorInputManager Manager { get; init; }
        public required TuiWindow Window { get; init; }
        public required int Cols { get; init; }
        public required int Rows { get; init; }
        public required int CharWidth { get; init; }
        public required int CharHeight { get; init; }

        public (double X, double Y) Pixels(int cellX, int cellY) =>
            ((cellX + 0.5) * CharWidth, (cellY + 0.5) * CharHeight);

        public void Mouse(string type, double px, double py, long button = 0,
            bool ctrl = false, bool shift = false)
        {
            Manager.QueueMouse(new Microsoft.AspNetCore.Components.Web.MouseEventArgs
            {
                OffsetX = px,
                OffsetY = py,
                Button = button,
                CtrlKey = ctrl,
                ShiftKey = shift
            }, type);
            Manager.ProcessInput();
        }

        public void Click(int cellX, int cellY, bool ctrl = false, bool shift = false)
        {
            var (px, py) = Pixels(cellX, cellY);
            Mouse("mousedown", px, py, ctrl: ctrl, shift: shift);
            Mouse("mouseup", px, py, ctrl: ctrl, shift: shift);
        }

        public void ClickOn(UIElement element, int localX, int localY, bool ctrl = false, bool shift = false)
        {
            var screen = element.PointToScreen(new Point(localX, localY));
            Click(screen.X, screen.Y, ctrl, shift);
        }

        public void Hover(int cellX, int cellY)
        {
            var (px, py) = Pixels(cellX, cellY);
            Mouse("mousemove", px, py);
        }

        public void Wheel(int cellX, int cellY, double deltaY)
        {
            var (px, py) = Pixels(cellX, cellY);
            Manager.QueueWheel(new WheelEventArgs { OffsetX = px, OffsetY = py, DeltaY = deltaY });
            Manager.ProcessInput();
        }

        public void Key(string key, bool ctrl = false, bool shift = false)
        {
            Manager.QueueKey(new KeyboardEventArgs { Key = key, CtrlKey = ctrl, ShiftKey = shift }, isDown: true);
            Manager.ProcessInput();
        }

        /// <summary>Re-lays out and renders, as the render loop does after input.</summary>
        public VirtualBuffer Render()
        {
            Window.Measure(new Size(Cols, Rows));
            Window.Arrange(new Rect(0, 0, Cols, Rows));
            var buffer = new VirtualBuffer(Cols, Rows);
            Window.Render(buffer);
            return buffer;
        }

        public string Text()
        {
            var buffer = Render();
            var sb = new System.Text.StringBuilder();
            for (int y = 0; y < buffer.Height; y++)
            {
                for (int x = 0; x < buffer.Width; x++) sb.Append(buffer.GetPixel(x, y).Character);
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }

    private static Surface Host(UIElement content, int cols, int rows,
        int charWidth = CanvasCharWidth, int charHeight = CanvasCharHeight)
    {
        var window = new TuiWindow { Content = content };
        window.Measure(new Size(cols, rows));
        window.Arrange(new Rect(0, 0, cols, rows));

        return new Surface
        {
            Manager = new BlazorInputManager(window) { CharWidth = charWidth, CharHeight = charHeight },
            Window = window,
            Cols = cols,
            Rows = rows,
            CharWidth = charWidth,
            CharHeight = charHeight
        };
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void ListBox_ClickSelectsTheRowUnderThePointer(int charWidth, int charHeight)
    {
        var list = new ListBox { Width = 12, Height = 6 };
        for (int i = 0; i < 6; i++) list.Items.Add("item" + i);
        var surface = Host(list, 20, 8, charWidth, charHeight);

        surface.ClickOn(list, 1, 3);

        Assert.Equal(3, list.SelectedIndex);
    }

    [Fact]
    public void ListBox_ModifierClicksDriveMultiSelection()
    {
        var list = new ListBox { Width = 12, Height = 8, SelectionMode = SelectionMode.Extended };
        for (int i = 0; i < 8; i++) list.Items.Add("item" + i);
        var surface = Host(list, 20, 10);

        surface.ClickOn(list, 1, 1);
        surface.ClickOn(list, 1, 4, shift: true);
        Assert.Equal(new[] { 1, 2, 3, 4 }, list.SelectedIndices);

        surface.ClickOn(list, 1, 2, ctrl: true);
        Assert.Equal(new[] { 1, 3, 4 }, list.SelectedIndices);
    }

    [Fact]
    public void ListBox_WheelScrollsWithoutChangingTheSelection()
    {
        var list = new ListBox { Width = 12, Height = 5 };
        for (int i = 0; i < 40; i++) list.Items.Add("item" + i);
        var surface = Host(list, 20, 8);

        surface.ClickOn(list, 1, 1);
        Assert.Equal(1, list.SelectedIndex);

        surface.Wheel(2, 2, deltaY: 100);

        Assert.Equal(1, list.SelectedIndex);
        Assert.DoesNotContain("item0 ", surface.Text());
    }

    [Fact]
    public void ListBox_ClickOnItsScrollBarScrollsWithoutSelecting()
    {
        var list = new ListBox { Width = 12, Height = 6 };
        for (int i = 0; i < 40; i++) list.Items.Add("item" + i);
        var surface = Host(list, 20, 8);

        var bar = list.PointToScreen(new Point(list.RenderSize.Width - 1, list.RenderSize.Height - 1));
        Assert.IsType<ScrollBar>(surface.Window.InputHitTest(bar.X, bar.Y)!.Element);

        surface.Click(bar.X, bar.Y);

        Assert.Equal(-1, list.SelectedIndex);
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void CheckBox_ClickTogglesIt(int charWidth, int charHeight)
    {
        var box = new CheckBox { Content = "Enable" };
        var surface = Host(box, 20, 3, charWidth, charHeight);

        surface.ClickOn(box, 1, 0);
        Assert.True(box.IsChecked);

        surface.ClickOn(box, 1, 0);
        Assert.False(box.IsChecked);
    }

    [Fact]
    public void RadioButtons_ClickingOneClearsItsGroupSibling()
    {
        var first = new RadioButton { Content = "A", GroupName = "g" };
        var second = new RadioButton { Content = "B", GroupName = "g" };
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.Children.Add(first);
        panel.Children.Add(second);
        var surface = Host(panel, 20, 4);

        surface.ClickOn(first, 1, 0);
        Assert.True(first.IsChecked);

        surface.ClickOn(second, 1, 0);
        Assert.True(second.IsChecked);
        Assert.False(first.IsChecked);
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void Button_ClickFiresOnceOnRelease(int charWidth, int charHeight)
    {
        var button = new Button { Content = "OK" };
        var surface = Host(button, 12, 3, charWidth, charHeight);
        int clicks = 0;
        button.Click += (_, _) => clicks++;

        var (px, py) = surface.Pixels(
            button.PointToScreen(new Point(1, 1)).X,
            button.PointToScreen(new Point(1, 1)).Y);

        surface.Mouse("mousedown", px, py);
        Assert.True(button.IsPressed);
        Assert.Equal(0, clicks);

        surface.Mouse("mouseup", px, py);
        Assert.False(button.IsPressed);
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void ComboBox_ClickOpensTheDropdownWhereTheControlIsDrawn()
    {
        var combo = new ComboBox { Width = 12, HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < 4; i++) combo.Items.Add("opt" + i);
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.Children.Add(new TextBlock { Text = "label", Width = 8, Height = 1 });
        panel.Children.Add(combo);
        var surface = Host(panel, 24, 12);

        surface.ClickOn(combo, 1, 0);

        var popup = Assert.IsAssignableFrom<Border>(surface.Window.Overlay);
        var comboScreen = combo.PointToScreen(new Point(0, 0));

        // Directly under the control, aligned with its left edge.
        Assert.Equal(comboScreen.X, popup.RenderSize.X);
        Assert.Equal(comboScreen.Y + combo.RenderSize.Height, popup.RenderSize.Y);
    }

    [Fact]
    public void ComboBox_ClickingAnOptionSelectsItAndClosesTheDropdown()
    {
        var combo = new ComboBox { Width = 12, HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < 4; i++) combo.Items.Add("opt" + i);
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        panel.Children.Add(combo);
        var surface = Host(panel, 24, 12);

        surface.ClickOn(combo, 1, 0);
        var popup = Assert.IsAssignableFrom<Border>(surface.Window.Overlay);

        // Row 2 of the popup's interior: the border line is row 0 and options start at row 1.
        surface.Click(popup.RenderSize.X + 1, popup.RenderSize.Y + 2);

        Assert.Equal("opt1", combo.SelectedItem);
        Assert.Null(surface.Window.Overlay);
    }

    [Fact]
    public void ComboBox_InsideAScrolledSurface_OpensAtItsVisiblePosition()
    {
        var combo = new ComboBox { Width = 12, HorizontalAlignment = HorizontalAlignment.Left };
        for (int i = 0; i < 4; i++) combo.Items.Add("opt" + i);

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < 6; i++)
            stack.Children.Add(new TextBlock { Text = "row" + i, Width = 8, Height = 1 });
        stack.Children.Add(combo);
        for (int i = 0; i < 20; i++)
            stack.Children.Add(new TextBlock { Text = "tail" + i, Width = 8, Height = 1 });

        var viewer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var surface = Host(viewer, 30, 12);

        viewer.ScrollToVerticalOffset(4);
        var comboScreen = combo.PointToScreen(new Point(0, 0));
        surface.Click(comboScreen.X + 1, comboScreen.Y);

        var popup = Assert.IsAssignableFrom<Border>(surface.Window.Overlay);

        // The popup follows the control to where the scroll offset put it, not to the row it
        // would occupy unscrolled.
        Assert.Equal(comboScreen.Y + combo.RenderSize.Height, popup.RenderSize.Y);
    }

    [Fact]
    public void Slider_DragMovesTheValueWithSubCellPixelPrecision()
    {
        var slider = new Slider
        {
            Orientation = Orientation.Horizontal,
            Minimum = 0,
            Maximum = 100,
            Value = 0,
            Width = 21,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        var surface = Host(slider, 30, 3);

        var start = slider.PointToScreen(new Point(0, 0));
        surface.Mouse("mousedown", (start.X + 0.5) * CanvasCharWidth, (start.Y + 0.5) * CanvasCharHeight);
        surface.Mouse("mousemove", (start.X + 10.5) * CanvasCharWidth, (start.Y + 0.5) * CanvasCharHeight);

        // Halfway along a 21-cell track.
        Assert.Equal(50, slider.Value);

        surface.Mouse("mouseup", (start.X + 10.5) * CanvasCharWidth, (start.Y + 0.5) * CanvasCharHeight);
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void TextBox_ClickPlacesTheCaretUnderThePointer(int charWidth, int charHeight)
    {
        var box = new TextBox { Text = "hello world", Width = 16 };
        var surface = Host(box, 20, 3, charWidth, charHeight);

        surface.ClickOn(box, 6, 0);
        surface.Key("X");

        Assert.Equal("hello Xworld", box.Text);
    }

    [Fact]
    public void TabControl_ClickingAHeaderSwitchesTheVisibleTab()
    {
        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = "One", Content = new TextBlock { Text = "first" } });
        tabs.Items.Add(new TabItem { Header = "Two", Content = new TextBlock { Text = "second" } });
        var surface = Host(tabs, 30, 8);

        Assert.Contains("first", surface.Text());

        // Past the first header's label and separator.
        surface.ClickOn(tabs, 8, 0);

        Assert.Equal(1, tabs.SelectedIndex);
        Assert.Contains("second", surface.Text());
    }

    [Fact]
    public void TreeView_ClickingAnItemSelectsIt()
    {
        var tree = new TreeView { Width = 20, Height = 8 };
        var root = new TreeViewItem { Header = "root", IsExpanded = true };
        root.Items.Add(new TreeViewItem { Header = "child" });
        tree.Items.Add(root);
        var surface = Host(tree, 24, 10);

        surface.ClickOn(tree, 2, 1);

        Assert.Contains("child", surface.Text());
        Assert.NotNull(tree.SelectedItem);
    }

    [Fact]
    public void MarkdownCodeBlock_HoverRevealsTheCopyAffordanceAndLeavingHidesIt()
    {
        // Hover state is driven entirely by bare mouse moves, which the host only started
        // forwarding once document-level hover tracking existed.
        var code = string.Join("\n", Enumerable.Range(0, 4).Select(i => "row" + i));
        var parser = new MarkdownParser(new MarkdownTheme());
        var document = parser.Parse("```text\n" + code + "\n```");
        var block = Assert.IsType<MarkdownCodeBlock>(document.Children[0]);
        var surface = Host(document, 40, 12);

        Assert.DoesNotContain("Copy", surface.Text());

        var inside = block.PointToScreen(new Point(2, 1));
        surface.Hover(inside.X, inside.Y);
        Assert.True(block.IsMouseOver);
        Assert.Contains("Copy", surface.Text());

        // The sentinel position the host reports when the pointer leaves the surface.
        surface.Mouse("mousemove", -1e6, -1e6);
        Assert.False(block.IsMouseOver);
        Assert.DoesNotContain("Copy", surface.Text());
    }

    [Fact]
    public void ButtonInsideAScrolledSurface_RespondsAtTheRowItIsDrawnOn()
    {
        var buttons = new List<Button>();
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < 30; i++)
        {
            var button = new Button { Content = "b" + i, BoxStyle = BoxStyle.None };
            buttons.Add(button);
            stack.Children.Add(button);
        }
        var viewer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var surface = Host(viewer, 30, 10);

        var clicked = new List<int>();
        for (int i = 0; i < buttons.Count; i++)
        {
            int index = i;
            buttons[i].Click += (_, _) => clicked.Add(index);
        }

        viewer.ScrollToVerticalOffset(7);

        // The top viewport row shows button 7 after scrolling, so that is what a press there
        // has to reach -- not the button that occupied the row before.
        surface.Click(1, 0);

        Assert.Equal(new[] { 7 }, clicked);
    }

    [Fact]
    public void HoverInsideAScrolledSurface_HighlightsTheRowItIsDrawnOn()
    {
        var buttons = new List<Button>();
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < 30; i++)
        {
            var button = new Button { Content = "b" + i, BoxStyle = BoxStyle.None };
            buttons.Add(button);
            stack.Children.Add(button);
        }
        var viewer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible
        };
        var surface = Host(viewer, 30, 10);

        viewer.ScrollToVerticalOffset(7);
        surface.Hover(1, 0);

        Assert.True(buttons[7].IsMouseOver);
        Assert.False(buttons[0].IsMouseOver);
    }

    [Fact]
    public void GridSplitter_DragResizesTheColumnsEitherSide()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10, GridUnitType.Pixel) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Pixel) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var left = new Border { Child = new TextBlock { Text = "L" } };
        var splitter = new GridSplitter();
        var right = new Border { Child = new TextBlock { Text = "R" } };
        Grid.SetColumn(left, 0);
        Grid.SetColumn(splitter, 1);
        Grid.SetColumn(right, 2);
        grid.Children.Add(left);
        grid.Children.Add(splitter);
        grid.Children.Add(right);

        var surface = Host(grid, 30, 8);

        var handle = splitter.PointToScreen(new Point(0, 2));
        surface.Mouse("mousedown", (handle.X + 0.5) * CanvasCharWidth, (handle.Y + 0.5) * CanvasCharHeight);
        Assert.Same(splitter, surface.Window.CapturedElement);

        surface.Mouse("mousemove", (handle.X + 5.5) * CanvasCharWidth, (handle.Y + 0.5) * CanvasCharHeight);
        surface.Mouse("mouseup", (handle.X + 5.5) * CanvasCharWidth, (handle.Y + 0.5) * CanvasCharHeight);

        Assert.Null(surface.Window.CapturedElement);
        Assert.Equal(15, grid.ColumnDefinitions[0].Width.Value);
    }

    [Fact]
    public void DifferentCellMetrics_ResolveTheSamePhysicalGestureToTheSameControl()
    {
        // The same pixel is a different cell on each surface, so the two hosts must be
        // pointed at the cell rather than at the pixel -- and then agree.
        var canvasList = new ListBox { Width = 12, Height = 6 };
        var domList = new ListBox { Width = 12, Height = 6 };
        for (int i = 0; i < 6; i++)
        {
            canvasList.Items.Add("item" + i);
            domList.Items.Add("item" + i);
        }

        var canvas = Host(canvasList, 20, 8, CanvasCharWidth, CanvasCharHeight);
        var dom = Host(domList, 20, 8, DomCharWidth, DomCharHeight);

        canvas.ClickOn(canvasList, 1, 4);
        dom.ClickOn(domList, 1, 4);

        Assert.Equal(canvasList.SelectedIndex, domList.SelectedIndex);
        Assert.Equal(4, domList.SelectedIndex);
    }
}
