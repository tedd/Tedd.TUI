using System;
using System.Runtime.InteropServices;
using SDL2;
using SkiaSharp;
using Tedd.TUI.Platform.Sdl2;

namespace Tedd.TUI.Platform.Sdl2.Tests;

/// <summary>
/// An off-screen SDL render target sized to a cell grid, with a <see cref="TuiSdl2Host"/>
/// attached to it.
/// </summary>
/// <remarks>
/// <para>Frames take the real SDL path — Skia paints into a locked streaming texture which
/// SDL then copies to the render target — and are read straight back out of the renderer,
/// so the pixels under test are the ones SDL would have put on screen rather than anything
/// the test drew for itself.</para>
/// <para>The renderer is created over an SDL surface rather than over the window: under the
/// dummy video driver a window-backed renderer accepts the texture copy but reads back
/// blank, which would make every pixel comparison vacuous. A window is still opened and
/// attached because the host measures it to scale pointer coordinates.</para>
/// </remarks>
internal sealed class SdlFrame : IDisposable
{
    private readonly nint _window;
    private readonly nint _renderer;
    private readonly nint _surface;

    private SdlFrame(nint window, nint renderer, nint surface, int width, int height)
    {
        _window = window;
        _renderer = renderer;
        _surface = surface;
        Width = width;
        Height = height;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>
    /// Attaches <paramref name="host"/> to a target big enough for the cell grid, plus any
    /// extra pixels the caller wants left over at the right and bottom edges. Returns null
    /// when SDL is unavailable in this environment.
    /// </summary>
    public static SdlFrame? TryAttach(SdlDummyFixture sdl, TuiSdl2Host host, int columns, int rows, int extraWidth = 0, int extraHeight = 0)
    {
        ArgumentNullException.ThrowIfNull(sdl);
        ArgumentNullException.ThrowIfNull(host);

        if (!sdl.Available)
            return null;

        var (gridWidth, gridHeight) = host.Skia.SizeForCells(columns, rows);
        int width = (int)MathF.Ceiling(gridWidth) + extraWidth;
        int height = (int)MathF.Ceiling(gridHeight) + extraHeight;

        var window = SDL.SDL_CreateWindow("parity", 0, 0, width, height, SDL.SDL_WindowFlags.SDL_WINDOW_HIDDEN);
        if (window == 0)
            return null;

        // ARGB8888 is little-endian BGRA in memory, which is the layout Skia paints in.
        var surface = SDL.SDL_CreateRGBSurfaceWithFormat(0, width, height, 32, SDL.SDL_PIXELFORMAT_ARGB8888);
        if (surface == 0)
        {
            SDL.SDL_DestroyWindow(window);
            return null;
        }

        var renderer = SDL.SDL_CreateSoftwareRenderer(surface);
        if (renderer == 0)
        {
            SDL.SDL_FreeSurface(surface);
            SDL.SDL_DestroyWindow(window);
            return null;
        }

        host.Attach(window, renderer);
        return new SdlFrame(window, renderer, surface, width, height);
    }

    /// <summary>Reads the renderer's current pixels back into a comparable frame.</summary>
    public PixelFrame ReadPixels(float cellWidth, float cellHeight)
    {
        var info = new SKImageInfo(Width, Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var pixels = new byte[info.BytesSize];
        var rect = new SDL.SDL_Rect { x = 0, y = 0, w = Width, h = Height };

        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            int result = SDL.SDL_RenderReadPixels(_renderer, ref rect, SDL.SDL_PIXELFORMAT_ARGB8888, pinned.AddrOfPinnedObject(), info.RowBytes);
            if (result != 0)
                throw new InvalidOperationException($"SDL_RenderReadPixels failed: {SDL.SDL_GetError()}");
        }
        finally
        {
            pinned.Free();
        }

        using var image = SKImage.FromPixelCopy(info, pixels, info.RowBytes);
        return PixelFrame.FromImage(image, cellWidth, cellHeight);
    }

    public void Dispose()
    {
        if (_renderer != 0) SDL.SDL_DestroyRenderer(_renderer);
        if (_surface != 0) SDL.SDL_FreeSurface(_surface);
        if (_window != 0) SDL.SDL_DestroyWindow(_window);
    }
}
