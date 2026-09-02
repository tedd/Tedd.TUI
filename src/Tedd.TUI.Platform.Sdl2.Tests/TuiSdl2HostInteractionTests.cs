using System;
using System.Linq;
using SDL2;
using Tedd.TUI;
using Tedd.TUI.Platform.Sdl2;

namespace Tedd.TUI.Platform.Sdl2.Tests;

/// <summary>
/// Interaction driven end to end: real <c>SDL_Event</c> structs go in, a frame is drawn
/// through the SDL texture, and the pixels are read back and checked against the terminal.
/// A gesture that moves the control but not the picture — or moves the picture in a way a
/// terminal would not — fails here.
/// </summary>
/// <remarks>Skipped silently where SDL cannot open a window.</remarks>
[Collection("sdl-dummy")]
public class TuiSdl2HostInteractionTests
{
    private const int Columns = 20;
    private const int Rows = 8;
    private const int ScrollBarColumn = Columns - 1;

    private readonly SdlDummyFixture _sdl;

    public TuiSdl2HostInteractionTests(SdlDummyFixture sdl) => _sdl = sdl;

    private static SDL.SDL_Event MouseButton(SDL.SDL_EventType type, int x, int y)
    {
        var ev = new SDL.SDL_Event { type = type };
        ev.button.button = (byte)SDL.SDL_BUTTON_LEFT;
        ev.button.x = x;
        ev.button.y = y;
        return ev;
    }

    private static SDL.SDL_Event Motion(int x, int y)
    {
        var ev = new SDL.SDL_Event { type = SDL.SDL_EventType.SDL_MOUSEMOTION };
        ev.motion.x = x;
        ev.motion.y = y;
        return ev;
    }

    private static SDL.SDL_Event Wheel(int notches)
    {
        var ev = new SDL.SDL_Event { type = SDL.SDL_EventType.SDL_MOUSEWHEEL };
        ev.wheel.y = notches;
        ev.wheel.direction = (uint)SDL.SDL_MouseWheelDirection.SDL_MOUSEWHEEL_NORMAL;
        return ev;
    }

    private sealed class Scene : IDisposable
    {
        public required TuiSdl2Host Host { get; init; }
        public required ScrollViewer Viewer { get; init; }
        public required SdlFrame Target { get; init; }
        public required SkiaCellSurface Surface { get; init; }

        public int PixelX(double cell) => (int)(Surface.CellWidth * cell);

        public int PixelY(double cell) => (int)(Surface.CellHeight * cell);

        /// <summary>
        /// Draws a frame through SDL, reads it back and requires it to agree with the
        /// terminal. The caller disposes the pixels.
        /// </summary>
        public (TerminalFrame Terminal, PixelFrame Pixels) RenderVerified()
        {
            Host.RenderFrame(present: false);
            var pixels = Target.ReadPixels(Surface.CellWidth, Surface.CellHeight);
            var terminal = TerminalFrame.Capture(Host.Window, Host.Columns, Host.Rows, Surface.CreateCapabilities());
            PixelParity.AssertMatchesTerminal(terminal, Surface, pixels, Host.Background);
            return (terminal, pixels);
        }

        public void Dispose()
        {
            Surface.Dispose();
            Target.Dispose();
            Host.Dispose();
        }
    }

    /// <summary>Returns null when SDL is unavailable, so the caller can skip the test.</summary>
    private Scene? TryCreateScrollableScene()
    {
        var (window, viewer) = ParityScenes.ScrollableText(20);
        var host = new TuiSdl2Host();
        host.SetContent(window);

        var target = SdlFrame.TryAttach(_sdl, host, Columns, Rows);
        if (target == null)
        {
            host.Dispose();
            return null;
        }

        host.RenderFrame(present: false); // arrange the tree so hit testing works

        return new Scene
        {
            Host = host,
            Viewer = viewer,
            Target = target,
            Surface = new SkiaCellSurface(host.FontFamily, host.FontSize)
        };
    }

    [Fact]
    public void ClickingTheDownArrow_ScrollsOneLine()
    {
        using var scene = TryCreateScrollableScene();
        if (scene == null) return;

        var (_, before) = scene.RenderVerified();
        before.Dispose();
        Assert.Equal(0, scene.Viewer.VerticalOffset);

        int x = scene.PixelX(ScrollBarColumn + 0.5);
        int y = scene.PixelY(Rows - 0.5);
        Assert.True(scene.Host.HandleEvent(MouseButton(SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN, x, y)));
        Assert.True(scene.Host.HandleEvent(MouseButton(SDL.SDL_EventType.SDL_MOUSEBUTTONUP, x, y)));

        Assert.Equal(1, scene.Viewer.VerticalOffset);

        var (afterTerminal, after) = scene.RenderVerified();
        after.Dispose();
        Assert.Contains("line 01", afterTerminal.ToText());
        Assert.DoesNotContain("line 00", afterTerminal.ToText());
    }

    [Fact]
    public void DraggingTheThumb_MovesItDownTheTrackOnScreen()
    {
        using var scene = TryCreateScrollableScene();
        if (scene == null) return;

        var (beforeTerminal, before) = scene.RenderVerified();
        using var _ = before;
        var thumbBefore = ScrollBarPixels.ThumbRows(beforeTerminal, before, ScrollBarColumn);
        Assert.NotEmpty(thumbBefore);

        int x = scene.PixelX(ScrollBarColumn + 0.5);
        scene.Host.HandleEvent(MouseButton(SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN, x, scene.PixelY(thumbBefore.Min() + 0.5)));
        scene.Host.HandleEvent(Motion(x, scene.PixelY(Rows - 1.5)));
        scene.Host.HandleEvent(MouseButton(SDL.SDL_EventType.SDL_MOUSEBUTTONUP, x, scene.PixelY(Rows - 1.5)));

        var (afterTerminal, after) = scene.RenderVerified();
        using var __ = after;
        var thumbAfter = ScrollBarPixels.ThumbRows(afterTerminal, after, ScrollBarColumn);

        Assert.True(scene.Viewer.VerticalOffset > 0);
        Assert.True(thumbAfter.Min() > thumbBefore.Min(),
            $"The thumb should have moved down the track, but it went from row {thumbBefore.Min()} to {thumbAfter.Min()}.");
        Assert.Contains($"line {scene.Viewer.VerticalOffset:00}", afterTerminal.ToText());
    }

    [Fact]
    public void ADragThatLeavesTheScrollBar_KeepsScrollingUntilTheButtonIsReleased()
    {
        using var scene = TryCreateScrollableScene();
        if (scene == null) return;

        var (terminal, pixels) = scene.RenderVerified();
        using var _ = pixels;
        int grabRow = ScrollBarPixels.ThumbRows(terminal, pixels, ScrollBarColumn).Min();

        scene.Host.HandleEvent(MouseButton(SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN,
            scene.PixelX(ScrollBarColumn + 0.5), scene.PixelY(grabRow + 0.5)));
        scene.Host.HandleEvent(Motion(scene.PixelX(2.5), scene.PixelY(Rows - 1.5)));

        Assert.True(scene.Viewer.VerticalOffset > 0,
            "The press captured the pointer, so leaving the scrollbar's column must not stop the drag.");

        scene.Host.HandleEvent(MouseButton(SDL.SDL_EventType.SDL_MOUSEBUTTONUP,
            scene.PixelX(2.5), scene.PixelY(Rows - 1.5)));
        int settled = scene.Viewer.VerticalOffset;

        scene.Host.HandleEvent(Motion(scene.PixelX(2.5), scene.PixelY(1.5)));
        Assert.Equal(settled, scene.Viewer.VerticalOffset);
    }

    [Fact]
    public void ClickingTheTrackBelowTheThumb_PagesDown()
    {
        using var scene = TryCreateScrollableScene();
        if (scene == null) return;

        var (terminal, pixels) = scene.RenderVerified();
        using var _ = pixels;
        int belowThumb = ScrollBarPixels.ThumbRows(terminal, pixels, ScrollBarColumn).Max() + 1;
        Assert.True(belowThumb < Rows - 1, "The scene should leave track between the thumb and the bottom arrow.");

        int x = scene.PixelX(ScrollBarColumn + 0.5);
        int y = scene.PixelY(belowThumb + 0.5);
        scene.Host.HandleEvent(MouseButton(SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN, x, y));
        scene.Host.HandleEvent(MouseButton(SDL.SDL_EventType.SDL_MOUSEBUTTONUP, x, y));

        Assert.True(scene.Viewer.VerticalOffset > 1,
            $"Clicking the track should page rather than step, but the offset only reached {scene.Viewer.VerticalOffset}.");

        var (afterTerminal, after) = scene.RenderVerified();
        after.Dispose();
        Assert.Contains($"line {scene.Viewer.VerticalOffset:00}", afterTerminal.ToText());
    }

    [Fact]
    public void WheelingOverTheContent_ScrollsAndRedrawsInStepWithTheTerminal()
    {
        using var scene = TryCreateScrollableScene();
        if (scene == null) return;

        var (_, before) = scene.RenderVerified();
        before.Dispose();

        scene.Host.HandleEvent(Motion(scene.PixelX(5.5), scene.PixelY(4.5)));
        scene.Host.HandleEvent(Wheel(-1));
        int afterDown = scene.Viewer.VerticalOffset;

        var (afterTerminal, after) = scene.RenderVerified();
        after.Dispose();

        Assert.True(afterDown > 0, "A wheel notch toward the user should scroll the content down.");
        Assert.Contains($"line {afterDown:00}", afterTerminal.ToText());

        scene.Host.HandleEvent(Wheel(1));
        Assert.Equal(0, scene.Viewer.VerticalOffset);
    }

    [Fact]
    public void RightButtonEvents_DoNotDriveTheScrollBar()
    {
        using var scene = TryCreateScrollableScene();
        if (scene == null) return;

        var (_, before) = scene.RenderVerified();
        before.Dispose();

        var down = MouseButton(SDL.SDL_EventType.SDL_MOUSEBUTTONDOWN,
            scene.PixelX(ScrollBarColumn + 0.5), scene.PixelY(Rows - 0.5));
        down.button.button = (byte)SDL.SDL_BUTTON_RIGHT;

        Assert.False(scene.Host.HandleEvent(in down));
        Assert.Equal(0, scene.Viewer.VerticalOffset);
    }

    [Fact]
    public void ScrollingToTheEnd_ShowsTheLastLineAndParksTheThumbAtTheBottom()
    {
        using var scene = TryCreateScrollableScene();
        if (scene == null) return;

        for (int i = 0; i < 30; i++)
        {
            scene.Host.HandleEvent(Motion(scene.PixelX(5.5), scene.PixelY(4.5)));
            scene.Host.HandleEvent(Wheel(-1));
        }

        var (terminal, pixels) = scene.RenderVerified();
        using var _ = pixels;
        var thumb = ScrollBarPixels.ThumbRows(terminal, pixels, ScrollBarColumn);

        Assert.Contains("line 19", terminal.ToText());
        Assert.Equal(Rows - 2, thumb.Max());
    }
}
