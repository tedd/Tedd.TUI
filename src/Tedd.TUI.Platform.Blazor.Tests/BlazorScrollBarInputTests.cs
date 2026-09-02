using Microsoft.AspNetCore.Components.Web;
using Tedd.TUI;
using Tedd.TUI.Controls.Primitives;
using Tedd.TUI.Platform.Blazor;

namespace Tedd.TUI.Platform.Blazor.Tests;

/// <summary>
/// Scrollbar gestures as the browser delivers them: pixels, not cells. The host divides by the
/// cell metrics it measured, so the same physical gesture has to land on the same scrollbar cell
/// whichever surface reported them — a canvas measuring a glyph advance and a DOM grid measuring
/// a hidden probe do not agree, and neither does the same page under WebAssembly and under a
/// server circuit. Everything here therefore runs against both a canvas-sized and a DOM-sized
/// cell, and drives input the way <c>tuiInterop.js</c> does: document-level moves so a drag
/// survives leaving the surface, and wheel batches folded per animation frame.
/// </summary>
public class BlazorScrollBarInputTests
{
    /// <summary>Cell metrics a canvas surface measures from a monospace glyph advance.</summary>
    private const int CanvasCharWidth = 10;
    private const int CanvasCharHeight = 18;

    /// <summary>Cell metrics a DOM grid measures from a hidden probe element.</summary>
    private const int DomCharWidth = 8;
    private const int DomCharHeight = 16;

    private sealed class Surface
    {
        public required BlazorInputManager Manager { get; init; }
        public required TuiWindow Window { get; init; }
        public required int CharWidth { get; init; }
        public required int CharHeight { get; init; }

        /// <summary>Centre of a cell, in the container-relative pixels the browser reports.</summary>
        public (double X, double Y) Pixels(int cellX, int cellY) =>
            ((cellX + 0.5) * CharWidth, (cellY + 0.5) * CharHeight);

        public void Mouse(string type, double px, double py, long button = 0)
        {
            Manager.QueueMouse(new Microsoft.AspNetCore.Components.Web.MouseEventArgs
            {
                OffsetX = px,
                OffsetY = py,
                Button = button
            }, type);
            Manager.ProcessInput();
        }

        public void Click(int cellX, int cellY)
        {
            var (px, py) = Pixels(cellX, cellY);
            Mouse("mousedown", px, py);
            Mouse("mouseup", px, py);
        }

        /// <summary>One wheel batch, as <c>startWheelTracking</c> flushes per animation frame.</summary>
        public void Wheel(int cellX, int cellY, double deltaY, long deltaMode = 0)
        {
            var (px, py) = Pixels(cellX, cellY);
            Manager.QueueWheel(new WheelEventArgs
            {
                OffsetX = px,
                OffsetY = py,
                DeltaY = deltaY,
                DeltaMode = deltaMode
            });
            Manager.ProcessInput();
        }
    }

    private static StackPanel Lines(string prefix, int count, int width = 8)
    {
        var panel = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < count; i++)
            panel.Children.Add(new TextBlock { Text = prefix + i, Width = width, Height = 1 });
        return panel;
    }

    private static Surface Host(UIElement content, int cols, int rows, int charWidth, int charHeight)
    {
        var window = new TuiWindow { Content = content };
        window.Measure(new Size(cols, rows));
        window.Arrange(new Rect(0, 0, cols, rows));

        return new Surface
        {
            Manager = new BlazorInputManager(window) { CharWidth = charWidth, CharHeight = charHeight },
            Window = window,
            CharWidth = charWidth,
            CharHeight = charHeight
        };
    }

    /// <summary>
    /// A 30x12 viewer over 40 rows: a 12-cell bar with a 3-cell thumb and 7 cells of slide
    /// across a range of 28.
    /// </summary>
    private static (ScrollViewer Viewer, Surface Surface) TallViewer(int charWidth, int charHeight)
    {
        var viewer = new ScrollViewer
        {
            Content = Lines("line", 40),
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        return (viewer, Host(viewer, 30, 12, charWidth, charHeight));
    }

    public static TheoryData<int, int> CellMetrics => new()
    {
        { CanvasCharWidth, CanvasCharHeight },
        { DomCharWidth, DomCharHeight }
    };

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void ClickOnTheDownArrow_ScrollsOneLine(int charWidth, int charHeight)
    {
        var (viewer, surface) = TallViewer(charWidth, charHeight);

        surface.Click(29, 11);

        Assert.Equal(1, viewer.VerticalOffset);
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void ClickBelowTheThumb_PagesByLargeChange(int charWidth, int charHeight)
    {
        var (viewer, surface) = TallViewer(charWidth, charHeight);

        surface.Click(29, 6);

        Assert.Equal(10, viewer.VerticalOffset);
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void ClickOnTheThumb_TakesCaptureWithoutMoving(int charWidth, int charHeight)
    {
        var (viewer, surface) = TallViewer(charWidth, charHeight);
        var (px, py) = surface.Pixels(29, 2);

        surface.Mouse("mousedown", px, py);

        Assert.IsType<ScrollBar>(surface.Window.CapturedElement);
        Assert.Equal(0, viewer.VerticalOffset);

        surface.Mouse("mouseup", px, py);
        Assert.Null(surface.Window.CapturedElement);
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void DragTheThumbAWholeCell_ScrollsTheSameAmountOnEitherSurface(int charWidth, int charHeight)
    {
        var (viewer, surface) = TallViewer(charWidth, charHeight);
        var (px, py) = surface.Pixels(29, 2);

        surface.Mouse("mousedown", px, py);
        surface.Mouse("mousemove", px, py + charHeight);

        // One cell of thumb travel over 7 cells of slide across a range of 28 is 4 rows,
        // and it must be 4 regardless of how many pixels a cell happens to be.
        Assert.Equal(4, viewer.VerticalOffset);

        surface.Mouse("mouseup", px, py + charHeight);
    }

    [Fact]
    public void DragTheThumbBySubCellPixels_ScrollsFinerThanAWholeCell()
    {
        // The browser reports pixels, so a drag can resolve steps a terminal cannot. Without
        // the fractional coordinates the offset would stay at 0 until a whole cell was crossed.
        var (viewer, surface) = TallViewer(CanvasCharWidth, CanvasCharHeight);
        var (px, py) = surface.Pixels(29, 2);

        surface.Mouse("mousedown", px, py);

        surface.Mouse("mousemove", px, py + 3);
        Assert.Equal(1, viewer.VerticalOffset);

        surface.Mouse("mousemove", px, py + 8);
        Assert.Equal(2, viewer.VerticalOffset);

        // Absolute mapping from the anchor, so the pointer coming back brings the offset back.
        surface.Mouse("mousemove", px, py);
        Assert.Equal(0, viewer.VerticalOffset);

        surface.Mouse("mouseup", px, py);
    }

    [Fact]
    public void DragContinuesWhileThePointerIsOffTheSurface()
    {
        // tuiInterop.startGlobalDrag listens on the document, so moves arrive with
        // coordinates outside the grid -- negative ones included -- and must keep driving
        // the captured bar rather than being discarded as a miss.
        var (viewer, surface) = TallViewer(CanvasCharWidth, CanvasCharHeight);
        var (px, py) = surface.Pixels(29, 2);

        surface.Mouse("mousedown", px, py);
        surface.Mouse("mousemove", px + 900, py + 4 * CanvasCharHeight);
        Assert.Equal(16, viewer.VerticalOffset);

        surface.Mouse("mousemove", -400, py - 900);
        Assert.Equal(0, viewer.VerticalOffset);

        // Releasing off the surface still ends the gesture.
        surface.Mouse("mouseup", -400, py - 900);
        Assert.Null(surface.Window.CapturedElement);

        surface.Mouse("mousemove", px, py + 4 * CanvasCharHeight);
        Assert.Equal(0, viewer.VerticalOffset);
    }

    [Fact]
    public void NonPrimaryButtonPress_DoesNotStartAThumbDrag()
    {
        var (viewer, surface) = TallViewer(CanvasCharWidth, CanvasCharHeight);
        var (px, py) = surface.Pixels(29, 2);

        surface.Mouse("mousedown", px, py, button: 2);

        Assert.Null(surface.Window.CapturedElement);
        Assert.Equal(0, viewer.VerticalOffset);
    }

    [Fact]
    public void PointerLeavingTheSurface_ClearsHoverWithoutScrolling()
    {
        var (viewer, surface) = TallViewer(CanvasCharWidth, CanvasCharHeight);
        var (px, py) = surface.Pixels(29, 5);

        surface.Mouse("mousemove", px, py);
        var bar = Assert.IsType<ScrollBar>(surface.Window.HoveredElement);
        Assert.True(bar.IsMouseOver);

        // The sentinel position tuiInterop reports on mouseleave.
        surface.Mouse("mousemove", -1e6, -1e6);

        Assert.False(bar.IsMouseOver);
        Assert.Equal(0, viewer.VerticalOffset);
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void WheelOverTheBar_ScrollsByWheelScrollLines(int charWidth, int charHeight)
    {
        var (viewer, surface) = TallViewer(charWidth, charHeight);

        // One Chrome notch is ~100 CSS pixels.
        surface.Wheel(29, 5, deltaY: 100);

        Assert.Equal(ScrollViewer.WheelScrollLines, viewer.VerticalOffset);
    }

    [Fact]
    public void CoalescedWheelBatch_AppliesTheAggregateOnce()
    {
        // A server circuit can deliver a burst of wheel events while one frame is pending.
        // They fold into a single routed event, so the surface must scroll by the sum -- not
        // once per event, and not only by the last one.
        var (viewer, surface) = TallViewer(DomCharWidth, DomCharHeight);
        var (px, py) = surface.Pixels(29, 5);

        for (int i = 0; i < 4; i++)
        {
            surface.Manager.QueueWheel(new WheelEventArgs
            {
                OffsetX = px,
                OffsetY = py,
                DeltaY = 100
            });
        }

        surface.Manager.ProcessInput();

        Assert.Equal(4 * ScrollViewer.WheelScrollLines, viewer.VerticalOffset);
    }

    [Fact]
    public void CoalescedWheelBatchThatCancels_LeavesTheOffsetWhereItWas()
    {
        var (viewer, surface) = TallViewer(DomCharWidth, DomCharHeight);
        viewer.ScrollToVerticalOffset(10);
        var (px, py) = surface.Pixels(29, 5);

        surface.Manager.QueueWheel(new WheelEventArgs { OffsetX = px, OffsetY = py, DeltaY = 300 });
        surface.Manager.QueueWheel(new WheelEventArgs { OffsetX = px, OffsetY = py, DeltaY = -300 });
        surface.Manager.ProcessInput();

        Assert.Equal(10, viewer.VerticalOffset);
    }

    [Theory]
    [InlineData(1, 3.0)]
    [InlineData(2, 1.0)]
    public void WheelInLineAndPageUnits_ScrollsTheSameAsOneNotchOfPixels(long deltaMode, double delta)
    {
        // Firefox reports lines and some devices report pages; one notch in each unit has to
        // land on the same scroll step a scrollbar applies for a notch of pixels.
        var (pixelViewer, pixelSurface) = TallViewer(DomCharWidth, DomCharHeight);
        pixelSurface.Wheel(29, 5, deltaY: 100);

        var (viewer, surface) = TallViewer(DomCharWidth, DomCharHeight);
        surface.Wheel(29, 5, deltaY: delta, deltaMode: deltaMode);

        Assert.Equal(pixelViewer.VerticalOffset, viewer.VerticalOffset);
    }

    [Fact]
    public void WheelAndDragInterleaved_KeepTheirOrder()
    {
        // A pending wheel batch is sealed when another input kind arrives, so a drag cannot
        // have later wheel movement folded into the entry queued ahead of it.
        var (viewer, surface) = TallViewer(CanvasCharWidth, CanvasCharHeight);
        var (px, py) = surface.Pixels(29, 2);

        surface.Manager.QueueWheel(new WheelEventArgs { OffsetX = px, OffsetY = py, DeltaY = 100 });
        surface.Manager.QueueMouse(new Microsoft.AspNetCore.Components.Web.MouseEventArgs
        {
            OffsetX = px,
            OffsetY = py,
            Button = 0
        }, "mousedown");
        surface.Manager.QueueWheel(new WheelEventArgs { OffsetX = px, OffsetY = py, DeltaY = 100 });
        surface.Manager.ProcessInput();

        // Wheel, then the press that takes capture, then a second wheel the captured bar
        // handles: three notches' worth of scrolling in total, and capture still held.
        Assert.Equal(2 * ScrollViewer.WheelScrollLines, viewer.VerticalOffset);
        Assert.IsType<ScrollBar>(surface.Window.CapturedElement);
    }

    private static (ScrollViewer Outer, ScrollViewer Inner, Surface Surface) Nested(
        int charWidth, int charHeight)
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
        stack.Children.Add(new TextBlock { Text = "header", Width = 8, Height = 1 });
        stack.Children.Add(inner);
        foreach (var child in Lines("out", 20).Children)
            stack.Children.Add(child);

        var outer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        return (outer, inner, Host(outer, 30, 12, charWidth, charHeight));
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void NestedSurfaces_WheelOverTheInnerBarScrollsOnlyTheInner(int charWidth, int charHeight)
    {
        var (outer, inner, surface) = Nested(charWidth, charHeight);
        var cell = inner.PointToScreen(new Point(inner.RenderSize.Width - 1, 2));

        surface.Wheel(cell.X, cell.Y, deltaY: 100);

        Assert.Equal(ScrollViewer.WheelScrollLines, inner.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);
    }

    [Theory]
    [MemberData(nameof(CellMetrics))]
    public void NestedSurfaces_ClickOnTheInnerArrowScrollsOnlyTheInner(int charWidth, int charHeight)
    {
        var (outer, inner, surface) = Nested(charWidth, charHeight);
        var arrow = inner.PointToScreen(
            new Point(inner.RenderSize.Width - 1, inner.RenderSize.Height - 1));

        surface.Click(arrow.X, arrow.Y);

        Assert.Equal(1, inner.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);
    }

    [Fact]
    public void NestedSurfaces_ClickOnTheOuterArrowScrollsOnlyTheOuter()
    {
        var (outer, inner, surface) = Nested(CanvasCharWidth, CanvasCharHeight);

        surface.Click(outer.RenderSize.Width - 1, outer.RenderSize.Height - 1);

        Assert.Equal(1, outer.VerticalOffset);
        Assert.Equal(0, inner.VerticalOffset);
    }

    [Fact]
    public void NestedSurfaces_DraggingTheInnerThumbAcrossTheOuterBarKeepsCapture()
    {
        var (outer, inner, surface) = Nested(CanvasCharWidth, CanvasCharHeight);
        var thumb = inner.PointToScreen(new Point(inner.RenderSize.Width - 1, 1));
        var (px, py) = surface.Pixels(thumb.X, thumb.Y);

        surface.Mouse("mousedown", px, py);
        var captured = surface.Window.CapturedElement;
        Assert.Same(inner, captured!.Parent);

        // Across the outer bar's column and out of the surface entirely.
        surface.Mouse("mousemove", px + 2 * CanvasCharWidth, py + CanvasCharHeight);
        surface.Mouse("mousemove", px + 900, py + CanvasCharHeight);

        Assert.Equal(8, inner.VerticalOffset);
        Assert.Equal(0, outer.VerticalOffset);

        surface.Mouse("mouseup", px + 900, py + CanvasCharHeight);
        Assert.Null(surface.Window.CapturedElement);
    }

    [Fact]
    public void NestedSurfaces_OuterScrolledMovesTheInnerBarUnderThePointer()
    {
        var (outer, inner, surface) = Nested(CanvasCharWidth, CanvasCharHeight);

        surface.Wheel(outer.RenderSize.Width - 1, 5, deltaY: 100);
        Assert.Equal(ScrollViewer.WheelScrollLines, outer.VerticalOffset);

        // The inner bar moved up with its surface; the cell it now occupies has to answer.
        var arrow = inner.PointToScreen(
            new Point(inner.RenderSize.Width - 1, inner.RenderSize.Height - 1));
        surface.Click(arrow.X, arrow.Y);

        Assert.Equal(1, inner.VerticalOffset);
        Assert.Equal(ScrollViewer.WheelScrollLines, outer.VerticalOffset);
    }
}
