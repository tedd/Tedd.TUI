using System.Reflection;
using Tedd.TUI.CodeColoring;
using Tedd.TUI.Markdown;
using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

/// <summary>
/// Stacking and scrolling containers measure their children with an unbounded offer
/// (<see cref="LayoutExtent.Infinite"/>) along the axis they let content grow in. A control
/// must answer that with its natural size. Echoing the offer back poisons the whole layout:
/// the parent arranges every sibling to int.MaxValue cells, later <c>x + width</c> arithmetic
/// overflows, <see cref="Panel"/>'s clip cull judges the children off-screen and the container
/// comes up blank. A markdown document with a table inside a Border with Auto scrollbars in
/// both axes rendered exactly that way, and a wrapping TextBlock in a horizontal StackPanel
/// went further and threw <see cref="OutOfMemoryException"/> while renting a scratch buffer
/// the size of the offer.
///
/// Every public control is put through the three unbounded offers here, populated with
/// representative content so the measure code actually runs.
/// </summary>
public class UnboundedMeasureTests
{
    private const int Infinite = LayoutExtent.Infinite;

    // Anything in the upper half of the int range is an echoed offer, not a size.
    private const int FiniteLimit = int.MaxValue / 2;

    public static IEnumerable<object[]> ControlTypes()
    {
        foreach (var type in typeof(UIElement).Assembly.GetTypes())
        {
            if (!type.IsPublic || type.IsAbstract || !typeof(UIElement).IsAssignableFrom(type))
                continue;
            if (type.GetConstructor(BindingFlags.Public | BindingFlags.Instance, Type.EmptyTypes) == null)
                continue;
            yield return new object[] { type };
        }
    }

    public static IEnumerable<object[]> Offers()
    {
        yield return new object[] { Infinite, Infinite };
        yield return new object[] { Infinite, 20 };
        yield return new object[] { 40, Infinite };
        // Margins are subtracted from an offer before MeasureOverride sees it.
        yield return new object[] { Infinite - 2, Infinite - 4 };
    }

    /// <summary>Creates an instance and gives it enough content for its measure code to have something to size.</summary>
    internal static UIElement CreatePopulated(Type type)
    {
        var element = (UIElement)Activator.CreateInstance(type)!;
        Populate(element);
        return element;
    }

    private static void Populate(UIElement element)
    {
        switch (element)
        {
            case TextBlock tb:
                tb.Text = "Sample text that is long enough to wrap in a narrow slot";
                break;
            case TextBox tbx:
                tbx.Text = "input";
                break;
            case TextEditor editor:
                editor.Text = "line one\nline two is longer\nline three";
                break;
            case PasswordBox pw:
                pw.Password = "secret";
                break;
            case MarkdownView md:
                md.Text = "# Heading\n\nA paragraph with **bold** text.\n\n| ID | Name |\n|---|---|\n| 1 | Alice |\n\n```csharp\nint x = 1;\n```";
                break;
            case CodeDocument code:
                code.SetCode("public class Foo { int Bar => 42; }", "csharp");
                break;
            case FlowDocument doc:
                doc.AddChild(new TextBlock { Text = "flow" });
                break;
            case MenuBar menu:
                menu.AddChild(new MenuItem { Header = new TextBlock { Text = "File" } });
                break;
            case Table table:
                table.Columns.Add(new TableColumn { Header = "Id", Width = GridLength.Auto });
                table.Columns.Add(new TableColumn { Header = "Name", Width = GridLength.Star });
                table.AddRow("1", "Alice");
                table.AddRow("2", "Bob");
                break;
            case TableRow row:
                row.AddCell("cell");
                break;
            case DataGrid grid:
                grid.AutoGenerateColumns = true;
                grid.ItemsSource = new List<GridItem> { new(1, "Alice"), new(2, "Bob") };
                break;
            case TabControl tabs:
                tabs.Items.Add(new TabItem { Header = "One", Content = new TextBlock { Text = "first page" } });
                tabs.Items.Add(new TabItem { Header = "Two", Content = new TextBlock { Text = "second page" } });
                tabs.SelectedIndex = 0;
                break;
            case TreeView tree:
                var root = new TreeViewItem { Header = "Root", IsExpanded = true };
                root.Items.Add(new TreeViewItem { Header = "Child" });
                tree.Items.Add(root);
                break;
            case TreeViewItem tvi:
                tvi.Header = "Node";
                tvi.Items.Add(new TreeViewItem { Header = "Leaf" });
                break;
            case Paragraph p:
                p.AddChild(new TextBlock { Text = "inline " });
                p.AddChild(new Hyperlink { Text = "link" });
                break;
            case Hyperlink link:
                link.Text = "link";
                break;
            case Panel panel:
                panel.AddChild(new TextBlock { Text = "first child" });
                panel.AddChild(new TextBlock { Text = "second child, a bit longer" });
                break;
            case ScrollViewer viewer: // Border, DialogBox, MarkdownCodeBlock derive from it
                viewer.Content = new TextBlock { Text = "scrollable content" };
                break;
            case Window window:
                window.Content = new TextBlock { Text = "window content" };
                break;
            case TuiWindow tui:
                tui.Content = new TextBlock { Text = "root content" };
                break;
            case ItemsControl items: // ListBox, ComboBox, HeaderedItemsControl
                items.Items.Add("first item");
                items.Items.Add("second item");
                break;
            case ContentControl content: // Button, CheckBox, GroupBox, Expander, TabItem, ...
                content.Content = "content";
                break;
            case ContentPresenter presenter:
                presenter.Content = "presented";
                break;
        }
    }

    private sealed record GridItem(int Id, string Name);

    [Theory]
    [MemberData(nameof(ControlTypes))]
    public void Control_MeasuredWithUnboundedOffers_ReportsFiniteNaturalSize(Type type)
    {
        var element = CreatePopulated(type);

        foreach (var offer in Offers())
        {
            var available = new Size((int)offer[0], (int)offer[1]);
            element.Measure(available);

            Assert.True(element.DesiredSize.Width < FiniteLimit,
                $"{type.Name} measured with {Describe(available)} reported width {element.DesiredSize.Width}");
            Assert.True(element.DesiredSize.Height < FiniteLimit,
                $"{type.Name} measured with {Describe(available)} reported height {element.DesiredSize.Height}");
        }
    }

    [Theory]
    [MemberData(nameof(ControlTypes))]
    public void Control_MeasuredUnbounded_ArrangesAndRendersAtItsNaturalSize(Type type)
    {
        var element = CreatePopulated(type);

        element.Measure(new Size(Infinite, Infinite));
        var natural = element.DesiredSize;
        element.Arrange(new Rect(0, 0, natural.Width, natural.Height));

        // Rendering into a buffer smaller than most natural sizes exercises the clipping
        // and bounds arithmetic without needing a giant grid.
        var buffer = new VirtualBuffer(60, 20);
        var exception = Record.Exception(() => element.Render(buffer, 0, 0));

        Assert.Null(exception);
    }

    private static string Describe(Size size) =>
        $"({(size.Width >= FiniteLimit ? "inf" : size.Width.ToString())}, {(size.Height >= FiniteLimit ? "inf" : size.Height.ToString())})";

    // ---- The concrete shapes that surfaced the bug -------------------------------------

    private const string MarkdownWithTable =
        "# Title\n\nSome text.\n\n| ID | Name |\n|---|---|\n| 1 | Alice |\n| 2 | Bob |\n\nMore text.\n";

    [Fact]
    public void MarkdownTable_UnboundedWidth_IsAsWideAsItsColumns()
    {
        var view = new MarkdownView { Text = MarkdownWithTable };

        view.Measure(new Size(Infinite, Infinite));

        // "ID"/"Name" headers, two cells wide plus one separator; the exact width is the
        // Table's business, the point is that it is content-sized, not the offer.
        Assert.InRange(view.DesiredSize.Width, 5, 40);
    }

    [Fact]
    public void Border_WithAutoBarsInBothAxes_StillShowsMarkdownWithATable()
    {
        var border = new Border
        {
            Width = 40,
            Height = 10,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Child = new MarkdownView { Text = MarkdownWithTable }
        };
        var host = new ControlTestHost(border, 50, 12);

        var top = VirtualBufferAssertions.GetText(host.Render());

        Assert.Contains("Title", top);
        Assert.Contains("Some text.", top);
        // Nothing here is wider than 40 cells, so no horizontal bar may appear; the
        // document is taller than the frame, so the vertical one must.
        Assert.False(border.IsHorizontalScrollBarShown);
        Assert.True(border.IsVerticalScrollBarShown);

        // The table sits below the fold at this height. Wheel down to it: its rows must
        // arrive inside the frame, and the scrollbar column must stay a scrollbar.
        host.MouseWheel(10, 5, -MouseWheelEventArgs.WheelNotch);
        host.MouseWheel(10, 5, -MouseWheelEventArgs.WheelNotch);
        Assert.Equal(6, border.VerticalOffset);
        Assert.Contains("Alice", VirtualBufferAssertions.GetText(host.Render()));

        host.MouseWheel(10, 5, -MouseWheelEventArgs.WheelNotch);
        host.MouseWheel(10, 5, -MouseWheelEventArgs.WheelNotch);
        var buffer = host.Render();
        var bottom = VirtualBufferAssertions.GetText(buffer);
        Assert.Equal(8, border.VerticalOffset);
        Assert.Contains("Bob", bottom);
        Assert.Contains("More text.", bottom);
        for (int y = 1; y < 9; y++)
            Assert.Contains(buffer.GetPixel(39, y).Character, "▲▼░█│");
    }

    [Fact]
    public void WrappingTextBlock_InHorizontalStackPanel_WrapsOnExplicitLineBreaksOnly()
    {
        var text = new TextBlock { Text = "first line\nsecond line", TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.AddChild(text);
        var host = new ControlTestHost(panel, 30, 4);

        var rendered = VirtualBufferAssertions.GetText(host.Render());

        Assert.Equal(new Size(11, 2), text.DesiredSize);
        Assert.Contains("first line", rendered);
        Assert.Contains("second line", rendered);
    }

    [Fact]
    public void Grid_StarColumnsUnderUnboundedWidth_SizeToContent()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        var left = new TextBlock { Text = "left" };
        var right = new TextBlock { Text = "right side" };
        Grid.SetColumn(right, 1);
        grid.AddChild(left);
        grid.AddChild(right);

        grid.Measure(new Size(Infinite, 5));

        Assert.Equal(14, grid.DesiredSize.Width);
    }

    [Fact]
    public void TabControl_UnderUnboundedOffer_SizesToHeadersAndSelectedPage()
    {
        var tabs = new TabControl();
        tabs.Items.Add(new TabItem { Header = "Alpha", Content = new TextBlock { Text = "page body" } });
        tabs.Items.Add(new TabItem { Header = "Beta", Content = new TextBlock { Text = "x" } });
        tabs.SelectedIndex = 0;

        tabs.Measure(new Size(Infinite, Infinite));

        // " Alpha " + gap + " Beta " = 7 + 1 + 6 = 14 wide; two header rows plus one content row.
        Assert.Equal(new Size(14, 3), tabs.DesiredSize);
    }

    [Fact]
    public void ScrollBar_UnderUnboundedOffer_KeepsAUsableMinimumLength()
    {
        var vertical = new ScrollBar { Orientation = Orientation.Vertical };
        var horizontal = new ScrollBar { Orientation = Orientation.Horizontal };

        vertical.Measure(new Size(Infinite, Infinite));
        horizontal.Measure(new Size(Infinite, Infinite));

        Assert.Equal(new Size(1, ScrollBar.MinimumTrackLength), vertical.DesiredSize);
        Assert.Equal(new Size(ScrollBar.MinimumTrackLength, 1), horizontal.DesiredSize);
    }

    [Fact]
    public void LayoutExtent_TreatsOffersReducedByMarginsAsInfinite()
    {
        Assert.True(LayoutExtent.IsInfinite(LayoutExtent.Infinite));
        Assert.True(LayoutExtent.IsInfinite(LayoutExtent.Infinite - 10));
        Assert.False(LayoutExtent.IsInfinite(10_000));
        Assert.False(LayoutExtent.IsInfinite(0));
    }
}
