using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.JSInterop;
using Moq;
using Tedd.TUI;
using Tedd.TUI.Markdown;
using Tedd.TUI.Platform.Blazor;

namespace Tedd.TUI.Platform.Blazor.Tests;

/// <summary>
/// The DOM surface does not clip scrolled content while rendering: it hands the whole extent to
/// the browser as a <see cref="ScrollPane"/> and lets an <c>overflow: hidden</c> box crop it.
/// That makes the pane's viewport the clip, so it has to stop short of the surface's scrollbar --
/// otherwise pre-rendered content would sit in a DOM node stacked over chrome the flat grid drew,
/// which no clip stack can catch. Nested surfaces register panes inside panes, so the same has to
/// hold at every depth.
///
/// Both hosting models are covered. A server-side render never reaches <c>OnAfterRender</c> and
/// has no usable JS runtime, so it goes through <c>RenderStaticFrame</c> on a JS-free renderer;
/// interactive WebAssembly measures its cell size over JS interop first. The markup has to carry
/// the same content either way, with only the pixel arithmetic differing.
/// </summary>
public class DomScrollPaneNestingTests
{
    private const int FallbackCharWidth = 10;
    private const int FallbackCharHeight = 18;
    private const int MeasuredCharWidth = 7;
    private const int MeasuredCharHeight = 15;

    private static StackPanel Lines(string prefix, int count, int width = 8)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < count; i++)
            panel.Children.Add(new TextBlock { Text = prefix + i, Width = width, Height = 1 });
        return panel;
    }

    /// <summary>A JS runtime that answers <c>tuiInterop.measureDom</c>, as a live circuit would.</summary>
    private static IJSRuntime MeasuringJsRuntime()
    {
        var js = new Mock<IJSRuntime>();
        js.Setup(r => r.InvokeAsync<object>(It.IsAny<string>(), It.IsAny<object?[]?>()))
            .ReturnsAsync(new object());
        return js.Object;
    }

    private static string Markup(DomRenderer renderer, int cols, int rows, int charWidth, int charHeight)
    {
        Assert.NotNull(renderer.Layers);
        return new DomGridMarkup().RenderDocument(renderer.Layers!, cols, rows, charWidth, charHeight);
    }

    private static IList<ScrollPane> PanesOf(DomRenderer renderer)
    {
        Assert.NotNull(renderer.Layers);
        var panes = renderer.Layers![0].Buffer.ScrollPanes;
        Assert.NotNull(panes);
        return panes!;
    }

    /// <summary>
    /// An outer 30x14 viewer over content that includes a 20x6 inner viewer, so both surfaces
    /// have room to scroll and each registers a pane.
    /// </summary>
    private static (TuiWindow Window, ScrollViewer Outer, ScrollViewer Inner) NestedWindow()
    {
        var inner = new ScrollViewer
        {
            Content = Lines("in", 30),
            Width = 20,
            Height = 6,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(inner);
        foreach (var child in Lines("out", 20).Children)
            stack.Children.Add(child);

        var outer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        return (new TuiWindow { Content = outer }, outer, inner);
    }

    [Fact]
    public void ServerSideRender_EmitsBothNestedScrollRegions()
    {
        var (window, _, _) = NestedWindow();
        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        app.RenderStaticFrame(30, 14);
        string html = Markup(renderer, 30, 14, FallbackCharWidth, FallbackCharHeight);

        // Rows from the far end of both surfaces have to be in the document a crawler sees.
        Assert.Contains("out19", html);
        Assert.Contains("in29", html);
        Assert.Equal(2, CountOccurrences(html, "tui-scroll-pane"));
    }

    [Fact]
    public async Task InteractiveWebAssembly_EmitsTheSameContentAsAServerSideRender()
    {
        var (serverWindow, _, _) = NestedWindow();
        var serverRenderer = new DomRenderer();
        using var serverApp = new BlazorTuiApp(serverWindow, serverRenderer) { PrerenderScrollContent = true };
        serverApp.RenderStaticFrame(30, 14);
        string serverHtml = Markup(serverRenderer, 30, 14, FallbackCharWidth, FallbackCharHeight);

        var (window, _, _) = NestedWindow();
        var renderer = new DomRenderer(MeasuringJsRuntime());
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        // The interactive path measures cells over JS interop before its first frame.
        var metrics = await renderer.InitAsync(30, 14);
        app.RenderStaticFrame(30, 14);
        string html = Markup(renderer, 30, 14, metrics.CharWidth, metrics.CharHeight);

        Assert.Contains("out19", html);
        Assert.Contains("in29", html);
        Assert.Equal(
            CountOccurrences(serverHtml, "tui-scroll-pane"),
            CountOccurrences(html, "tui-scroll-pane"));
    }

    [Fact]
    public void NestedRegion_RegistersInsideTheOuterPaneRatherThanBesideIt()
    {
        var (window, _, _) = NestedWindow();
        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        app.RenderStaticFrame(30, 14);

        var outerPane = Assert.Single(PanesOf(renderer));
        Assert.NotNull(outerPane.Content.ScrollPanes);
        var innerPane = Assert.Single(outerPane.Content.ScrollPanes!);

        // The inner pane holds its own full extent, so the browser can scroll it without
        // another frame from .NET.
        Assert.Equal(30, innerPane.Content.Height);
    }

    [Fact]
    public void OuterPaneViewport_StopsShortOfTheOuterScrollBarColumn()
    {
        var (window, outer, _) = NestedWindow();
        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        app.RenderStaticFrame(30, 14);
        var pane = Assert.Single(PanesOf(renderer));

        // The bar occupies the last column. A pane reaching into it would put pre-rendered
        // content in a DOM node over the chrome, where no clip could take it back.
        int barColumn = outer.RenderSize.Width - 1;
        Assert.Equal(barColumn, pane.Viewport.X + pane.Viewport.Width);
    }

    [Fact]
    public void NestedPaneViewport_StopsShortOfTheNestedScrollBarColumn()
    {
        var (window, _, inner) = NestedWindow();
        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        app.RenderStaticFrame(30, 14);
        var innerPane = Assert.Single(PanesOf(renderer)[0].Content.ScrollPanes!);

        Assert.Equal(inner.RenderSize.Width - 1, innerPane.Viewport.X + innerPane.Viewport.Width);
    }

    [Fact]
    public void ScrollBarsStayOnTheGridTheirSurfaceDrew_NotInsideItsPane()
    {
        var (window, _, _) = NestedWindow();
        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        app.RenderStaticFrame(30, 14);

        // Outer bar on the layer buffer, at the last column of the surface.
        var layer = renderer.Layers![0].Buffer;
        Assert.Equal('▲', layer.GetPixel(29, 0).Character);
        Assert.Equal('▼', layer.GetPixel(29, 13).Character);

        // Inner bar on the outer pane's buffer, at the last column of the inner surface.
        var outerPane = PanesOf(renderer)[0];
        Assert.Equal('▲', outerPane.Content.GetPixel(19, 0).Character);
        Assert.Equal('▼', outerPane.Content.GetPixel(19, 5).Character);
    }

    [Fact]
    public void ScrollingANestedRegion_MovesOnlyItsOwnTransform()
    {
        var (window, outer, inner) = NestedWindow();
        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        // A scrollbar's range only exists once its surface has been measured, so the first
        // frame is what makes the offsets settable at all.
        app.RenderStaticFrame(30, 14);
        inner.ScrollToVerticalOffset(9);
        outer.ScrollToVerticalOffset(4);
        app.RenderStaticFrame(30, 14);

        var outerPane = Assert.Single(PanesOf(renderer));
        var innerPane = Assert.Single(outerPane.Content.ScrollPanes!);

        Assert.Equal(4, outerPane.OffsetY);
        Assert.Equal(9, innerPane.OffsetY);

        Assert.Contains(
            "translate(0px, -" + (4 * FallbackCharHeight) + "px)",
            DomGridMarkup.PaneContentStyle(outerPane, FallbackCharWidth, FallbackCharHeight));
        Assert.Contains(
            "translate(0px, -" + (9 * FallbackCharHeight) + "px)",
            DomGridMarkup.PaneContentStyle(innerPane, FallbackCharWidth, FallbackCharHeight));

        // Both surfaces still carry their whole extent; scrolling re-slices nothing. The
        // outer extent is the six-row inner surface plus the twenty rows beneath it.
        Assert.Equal(26, outerPane.Content.Height);
        Assert.Equal(30, innerPane.Content.Height);
    }

    [Fact]
    public void MarkdownCodeBlockInsideAScrollingView_PrerendersEveryCodeLine()
    {
        var code = string.Join("\n", Enumerable.Range(0, 30).Select(i => "row" + i));
        var prose = string.Join("\n\n", Enumerable.Range(0, 12).Select(i => "Paragraph " + i + "."));
        var view = new MarkdownView
        {
            Theme = new MarkdownTheme { MaxVisibleCodeLines = 5 },
            Text = "# Heading\n\n```text\n" + code + "\n```\n\n" + prose + "\n"
        };
        var window = new TuiWindow
        {
            Content = new ScrollViewer
            {
                Content = view,
                VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            }
        };
        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        app.RenderStaticFrame(30, 12);
        string html = Markup(renderer, 30, 12, FallbackCharWidth, FallbackCharHeight);

        // Line 29 is capped out of a five-row code viewport, and that code block is itself
        // below a twelve-row page viewport: it only reaches the document through two nested
        // levels of pre-rendering.
        Assert.Contains("row29", html);
        Assert.Contains("Paragraph 11.", html);
        Assert.Equal(2, CountOccurrences(html, "tui-scroll-pane"));
    }

    [Fact]
    public void MarkdownCodeBlockPaneViewport_SitsInsideItsBorderAndPadding()
    {
        var code = string.Join("\n", Enumerable.Range(0, 30).Select(i => "row" + i));
        var parser = new MarkdownParser(new MarkdownTheme { MaxVisibleCodeLines = 5 });
        var document = parser.Parse("```text\n" + code + "\n```");
        var block = Assert.IsType<MarkdownCodeBlock>(document.Children[0]);

        var window = new TuiWindow { Content = document };
        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        app.RenderStaticFrame(30, 12);
        var pane = Assert.Single(PanesOf(renderer));

        // One cell in for the border line plus the block's single-cell horizontal padding,
        // and one row in for the top border line.
        Assert.Equal(2, pane.Viewport.X);
        Assert.Equal(1, pane.Viewport.Y);

        // The bar rides the right border line, so the viewport must not reach it.
        Assert.True(pane.Viewport.X + pane.Viewport.Width <= block.RenderSize.Width - 1);
        Assert.Equal(30, pane.Content.Height);
    }

    [Fact]
    public void DialogOverlay_PrerendersItsScrolledContentOnItsOwnLayer()
    {
        var dialog = new DialogBox
        {
            Title = "T",
            Width = 30,
            Height = 12,
            Content = Lines("dlg", 40),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var window = new TuiWindow { Content = new TextBlock { Text = "background" } };
        window.PushOverlay(dialog);
        dialog.Show();

        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        app.RenderStaticFrame(60, 24);

        Assert.Equal(2, renderer.Layers!.Count);
        var overlayLayer = renderer.Layers![1];
        var pane = Assert.Single(overlayLayer.Buffer.ScrollPanes!);

        Assert.Equal(40, pane.Content.Height);

        string html = Markup(renderer, 60, 24, FallbackCharWidth, FallbackCharHeight);
        Assert.Contains("dlg39", html);
    }

    [Fact]
    public void PrerenderTurnedOff_KeepsNestedRegionsOnTheClipPath()
    {
        var (window, _, _) = NestedWindow();
        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = false };

        app.RenderStaticFrame(30, 14);
        string html = Markup(renderer, 30, 14, FallbackCharWidth, FallbackCharHeight);

        Assert.DoesNotContain("tui-scroll-pane", html);
        Assert.DoesNotContain("out19", html);
        Assert.DoesNotContain("in29", html);
        Assert.Contains("in0", html);
    }

    [Fact]
    public void ViewerOptedOutOfPrerendering_KeepsItsOwnRegionOnTheClipPath()
    {
        var (window, _, inner) = NestedWindow();
        ScrollViewer.SetPrerenderContent(inner, false);

        var renderer = new DomRenderer();
        using var app = new BlazorTuiApp(window, renderer) { PrerenderScrollContent = true };

        app.RenderStaticFrame(30, 14);

        var outerPane = Assert.Single(PanesOf(renderer));
        Assert.Empty(outerPane.Content.ScrollPanes!);

        string html = Markup(renderer, 30, 14, FallbackCharWidth, FallbackCharHeight);
        Assert.Contains("out19", html);
        Assert.DoesNotContain("in29", html);
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        for (int i = text.IndexOf(value); i >= 0; i = text.IndexOf(value, i + value.Length))
            count++;
        return count;
    }
}
