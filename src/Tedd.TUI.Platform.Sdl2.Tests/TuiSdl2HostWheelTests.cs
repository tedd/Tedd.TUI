using System;
using SDL2;
using Tedd.TUI;
using Tedd.TUI.Platform.Sdl2;

namespace Tedd.TUI.Platform.Sdl2.Tests;

/// <summary>
/// Wheel translation. SDL's wheel event carries no pointer position of its own, so the
/// host has to remember where the pointer last was and scroll whatever sits there.
/// </summary>
public class TuiSdl2HostWheelTests
{
    private static SDL.SDL_Event Motion(int x, int y)
    {
        var ev = new SDL.SDL_Event { type = SDL.SDL_EventType.SDL_MOUSEMOTION };
        ev.motion.x = x;
        ev.motion.y = y;
        return ev;
    }

    private static SDL.SDL_Event Wheel(int notches, SDL.SDL_MouseWheelDirection direction = SDL.SDL_MouseWheelDirection.SDL_MOUSEWHEEL_NORMAL)
    {
        var ev = new SDL.SDL_Event { type = SDL.SDL_EventType.SDL_MOUSEWHEEL };
        ev.wheel.y = notches;
        ev.wheel.direction = (uint)direction;
        return ev;
    }

    private static (TuiSdl2Host Host, ScrollBar Bar) ScrollBarHost(int rows = 12)
    {
        var bar = new ScrollBar
        {
            Orientation = Orientation.Vertical,
            Minimum = 0,
            Maximum = 100,
            ViewportSize = 1,
            Width = 1,
            Height = rows
        };

        var host = new TuiSdl2Host();
        host.SetContent(new TuiWindow { Content = bar });
        using var _ = host.Skia.RenderToImage(6, rows); // arrange the tree so hit testing works
        return (host, bar);
    }

    [Fact]
    public void WheelEvent_ScrollsTheControlUnderThePointer()
    {
        var (host, bar) = ScrollBarHost();
        using var __ = host;
        bar.Value = 50;

        Assert.True(host.HandleEvent(Motion((int)(host.Skia.CellWidth * 0.5f), (int)(host.Skia.CellHeight * 5.5f))));
        Assert.True(host.HandleEvent(Wheel(-1)));

        Assert.True(bar.Value > 50, $"A notch toward the user should scroll down, but Value went to {bar.Value}.");
    }

    [Fact]
    public void WheelDirections_MoveOppositeWays()
    {
        var (host, bar) = ScrollBarHost();
        using var __ = host;
        bar.Value = 50;

        host.HandleEvent(Motion((int)(host.Skia.CellWidth * 0.5f), (int)(host.Skia.CellHeight * 5.5f)));

        host.HandleEvent(Wheel(-1));
        int down = bar.Value;
        host.HandleEvent(Wheel(1));

        Assert.True(down > 50);
        Assert.Equal(50, bar.Value);
    }

    [Fact]
    public void FlippedWheel_ScrollsTheSameWayAsANormalOne()
    {
        var (normalHost, normalBar) = ScrollBarHost();
        using var _ = normalHost;
        var (flippedHost, flippedBar) = ScrollBarHost();
        using var __ = flippedHost;

        normalBar.Value = flippedBar.Value = 50;
        int x = (int)(normalHost.Skia.CellWidth * 0.5f);
        int y = (int)(normalHost.Skia.CellHeight * 5.5f);

        normalHost.HandleEvent(Motion(x, y));
        normalHost.HandleEvent(Wheel(-1));

        flippedHost.HandleEvent(Motion(x, y));
        flippedHost.HandleEvent(Wheel(1, SDL.SDL_MouseWheelDirection.SDL_MOUSEWHEEL_FLIPPED));

        Assert.Equal(normalBar.Value, flippedBar.Value);
        Assert.True(normalBar.Value > 50);
    }

    [Fact]
    public void WheelEventWithNoRotation_IsNotConsumed()
    {
        var (host, _) = ScrollBarHost();
        using var __ = host;

        Assert.False(host.HandleEvent(Wheel(0)));
    }

    [Fact]
    public void MultipleNotches_ScrollFurtherThanOne()
    {
        var (single, singleBar) = ScrollBarHost();
        using var _ = single;
        var (triple, tripleBar) = ScrollBarHost();
        using var __ = triple;

        singleBar.Value = tripleBar.Value = 50;
        int x = (int)(single.Skia.CellWidth * 0.5f);
        int y = (int)(single.Skia.CellHeight * 5.5f);

        single.HandleEvent(Motion(x, y));
        single.HandleEvent(Wheel(-1));

        triple.HandleEvent(Motion(x, y));
        triple.HandleEvent(Wheel(-3));

        Assert.True(tripleBar.Value > singleBar.Value,
            $"Three notches should scroll further than one, but {tripleBar.Value} is not past {singleBar.Value}.");
    }

    [Fact]
    public void WheelOverContentThatDoesNotScroll_LeavesItAlone()
    {
        using var host = new TuiSdl2Host();
        var button = new Button { Content = "OK" };
        host.SetContent(new TuiWindow { Content = button });
        using var _ = host.Skia.RenderToImage(20, 6);

        host.HandleEvent(Motion((int)(host.Skia.CellWidth * 1.5f), (int)(host.Skia.CellHeight * 1.5f)));
        host.HandleEvent(Wheel(-1));

        Assert.False(button.IsPressed);
    }
}
