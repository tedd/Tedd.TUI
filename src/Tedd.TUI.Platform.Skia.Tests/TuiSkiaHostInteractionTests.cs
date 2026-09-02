using System;
using System.Linq;
using Tedd.TUI;
using Tedd.TUI.Platform.Skia;

namespace Tedd.TUI.Platform.Skia.Tests;

/// <summary>
/// Interaction driven the way a real embedder drives it — pixel coordinates in, rendered
/// pixels out — with the frame after every step checked against the terminal, so a gesture
/// that updates the control's state but not what is drawn (or the other way round) fails.
/// </summary>
public class TuiSkiaHostInteractionTests
{
    private const int Columns = 20;
    private const int Rows = 8;

    /// <summary>Column the scrollable scene's vertical scrollbar occupies.</summary>
    private const int ScrollBarColumn = Columns - 1;

    /// <summary>
    /// Renders a frame, requires it to agree with the terminal, and hands back both views
    /// of it. The caller disposes the pixels.
    /// </summary>
    private static (TerminalFrame Terminal, PixelFrame Pixels) CaptureVerified(TuiSkiaHost host, int columns = Columns, int rows = Rows)
    {
        using var image = host.RenderToImage(columns, rows);
        using var surface = new SkiaCellSurface(host.FontFamily, host.FontSize);
        var terminal = TerminalFrame.Capture(host.Window, columns, rows, surface.CreateCapabilities());
        var pixels = PixelFrame.FromImage(image, surface.CellWidth, surface.CellHeight);

        PixelParity.AssertMatchesTerminal(terminal, surface, pixels, host.Background);
        return (terminal, pixels);
    }

    private static (TuiSkiaHost Host, ScrollViewer Viewer) ScrollableHost()
    {
        var (window, viewer) = ParityScenes.ScrollableText(20);
        var host = new TuiSkiaHost();
        host.SetContent(window);
        using var _ = host.RenderToImage(Columns, Rows); // arrange the tree so hit testing works
        return (host, viewer);
    }

    private static float X(TuiSkiaHost host, double cell) => (float)(host.CellWidth * cell);

    private static float Y(TuiSkiaHost host, double cell) => (float)(host.CellHeight * cell);

    [Fact]
    public void ClickingTheDownArrow_ScrollsOneLineAndMovesTheThumbOnScreen()
    {
        var (host, viewer) = ScrollableHost();
        using var _ = host;

        var (beforeTerminal, beforePixels) = CaptureVerified(host);
        using var __ = beforePixels;
        var thumbBefore = ScrollBarPixels.ThumbRows(beforeTerminal, beforePixels, ScrollBarColumn);
        Assert.NotEmpty(thumbBefore);
        Assert.Equal(0, viewer.VerticalOffset);

        // The bottom cell of the bar is its down arrow.
        host.MouseDown(X(host, ScrollBarColumn + 0.5), Y(host, Rows - 0.5));
        host.MouseUp(X(host, ScrollBarColumn + 0.5), Y(host, Rows - 0.5));

        Assert.Equal(1, viewer.VerticalOffset);

        var (afterTerminal, afterPixels) = CaptureVerified(host);
        using var ___ = afterPixels;
        Assert.Contains("line 01", afterTerminal.ToText());
        Assert.DoesNotContain("line 00", afterTerminal.ToText());
        Assert.NotEmpty(ScrollBarPixels.ThumbRows(afterTerminal, afterPixels, ScrollBarColumn));
    }

    [Fact]
    public void ClickingTheTrackBelowTheThumb_PagesDown()
    {
        var (host, viewer) = ScrollableHost();
        using var _ = host;

        var (terminal, pixels) = CaptureVerified(host);
        using var __ = pixels;
        var thumb = ScrollBarPixels.ThumbRows(terminal, pixels, ScrollBarColumn);
        int belowThumb = thumb.Max() + 1;
        Assert.True(belowThumb < Rows - 1, "The scene should leave track between the thumb and the bottom arrow.");

        host.MouseDown(X(host, ScrollBarColumn + 0.5), Y(host, belowThumb + 0.5));
        host.MouseUp(X(host, ScrollBarColumn + 0.5), Y(host, belowThumb + 0.5));

        Assert.True(viewer.VerticalOffset > 1,
            $"Clicking the track should page rather than step, but the offset only reached {viewer.VerticalOffset}.");

        var (afterTerminal, afterPixels) = CaptureVerified(host);
        afterPixels.Dispose();
        Assert.Contains($"line {viewer.VerticalOffset:00}", afterTerminal.ToText());
    }

    [Fact]
    public void DraggingTheThumbToTheBottom_ScrollsToTheEndAndTheThumbFollows()
    {
        var (host, viewer) = ScrollableHost();
        using var _ = host;

        var (terminal, pixels) = CaptureVerified(host);
        using var __ = pixels;
        var thumbBefore = ScrollBarPixels.ThumbRows(terminal, pixels, ScrollBarColumn);
        int grabRow = thumbBefore.Min();

        host.MouseDown(X(host, ScrollBarColumn + 0.5), Y(host, grabRow + 0.5));
        host.MouseMove(X(host, ScrollBarColumn + 0.5), Y(host, Rows - 1.5));
        host.MouseUp(X(host, ScrollBarColumn + 0.5), Y(host, Rows - 1.5));

        var (afterTerminal, afterPixels) = CaptureVerified(host);
        using var ___ = afterPixels;
        var thumbAfter = ScrollBarPixels.ThumbRows(afterTerminal, afterPixels, ScrollBarColumn);

        Assert.True(viewer.VerticalOffset > 0);
        Assert.True(thumbAfter.Min() > thumbBefore.Min(),
            $"The thumb should have moved down the track, but it went from row {thumbBefore.Min()} to {thumbAfter.Min()}.");
        Assert.Contains($"line {viewer.VerticalOffset:00}", afterTerminal.ToText());
    }

    [Fact]
    public void ADragThatLeavesTheScrollBarKeepsScrollingIt()
    {
        var (host, viewer) = ScrollableHost();
        using var _ = host;

        var (terminal, pixels) = CaptureVerified(host);
        using var __ = pixels;
        int grabRow = ScrollBarPixels.ThumbRows(terminal, pixels, ScrollBarColumn).Min();

        host.MouseDown(X(host, ScrollBarColumn + 0.5), Y(host, grabRow + 0.5));
        // Wander far to the left of the bar: the press captured the pointer, so the drag
        // must keep tracking rather than falling through to whatever is under it.
        host.MouseMove(X(host, 2.5), Y(host, Rows - 1.5));

        Assert.True(viewer.VerticalOffset > 0,
            "A captured drag should keep scrolling after the pointer leaves the scrollbar's column.");

        host.MouseUp(X(host, 2.5), Y(host, Rows - 1.5));
        int settled = viewer.VerticalOffset;

        // Releasing drops the capture, so further movement must not scroll any more.
        host.MouseMove(X(host, 2.5), Y(host, 1.5));
        Assert.Equal(settled, viewer.VerticalOffset);
    }

    [Fact]
    public void WheelingOverTheContent_ScrollsAndRedrawsInStepWithTheTerminal()
    {
        var (host, viewer) = ScrollableHost();
        using var _ = host;

        host.MouseWheel(X(host, 5.5), Y(host, 4.5), -120);
        int afterDown = viewer.VerticalOffset;

        var (terminal, pixels) = CaptureVerified(host);
        pixels.Dispose();

        Assert.True(afterDown > 0, "A wheel notch toward the user should scroll the content down.");
        Assert.Contains($"line {afterDown:00}", terminal.ToText());

        host.MouseWheel(X(host, 5.5), Y(host, 4.5), 120);
        Assert.Equal(0, viewer.VerticalOffset);
    }

    [Fact]
    public void PressingAShadowedButton_SinksItIntoItsShadowOnScreen()
    {
        using var host = new TuiSkiaHost();
        int clicks = 0;
        var button = new Button { Content = "OK", ShadowStyle = ButtonShadowStyle.Solid };
        button.Click += (_, _) => clicks++;
        host.SetContent(new TuiWindow { Content = button });
        using var _ = host.RenderToImage(Columns, Rows);

        var (idleTerminal, idle) = CaptureVerified(host);
        using var __ = idle;

        host.MouseDown(X(host, 1.5), Y(host, 1.5));
        Assert.True(button.IsPressed);
        Assert.Equal(0, clicks);

        var (pressedTerminal, pressed) = CaptureVerified(host);
        using var ___ = pressed;
        Assert.NotEqual(idleTerminal.ToText(), pressedTerminal.ToText());
        Assert.True(DiffersSomewhere(idle, pressed), "The press animation should reach the rendered pixels.");

        host.MouseUp(X(host, 1.5), Y(host, 1.5));
        Assert.Equal(1, clicks);
        Assert.False(button.IsPressed);

        var (releasedTerminal, released) = CaptureVerified(host);
        using var ____ = released;
        Assert.Equal(idleTerminal.ToText(), releasedTerminal.ToText());
        Assert.False(DiffersSomewhere(idle, released), "Releasing should restore exactly the frame from before the press.");
    }

    [Fact]
    public void ClickingOutsideAButton_DoesNotActivateIt()
    {
        using var host = new TuiSkiaHost();
        int clicks = 0;
        var button = new Button { Content = "OK" };
        button.Click += (_, _) => clicks++;
        host.SetContent(new TuiWindow { Content = button });
        using var _ = host.RenderToImage(Columns, Rows);

        host.MouseDown(X(host, Columns - 1.5), Y(host, Rows - 1.5));
        host.MouseUp(X(host, Columns - 1.5), Y(host, Rows - 1.5));

        Assert.Equal(0, clicks);
        Assert.False(button.IsPressed);
    }

    private static bool DiffersSomewhere(PixelFrame a, PixelFrame b)
    {
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
                if (a[x, y] != b[x, y])
                    return true;
        return false;
    }
}
