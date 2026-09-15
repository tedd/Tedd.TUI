using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Hosting;
using SkiaSharp.Views.Maui.Controls;
using SkiaSharp.Views.Maui.Handlers;

namespace Tedd.TUI.Platform.Maui.Tests;

public class AppBuilderExtensionsTests
{
    [Fact]
    public void UseTeddTui_ReturnsTheSameBuilderForChaining()
    {
        var builder = MauiApp.CreateBuilder(useDefaults: false);

        Assert.Same(builder, builder.UseTeddTui());
    }

    [Fact]
    public void UseTeddTui_RegistersTheSkiaSharpCanvasHandler()
    {
        var builder = MauiApp.CreateBuilder(useDefaults: false).UseTeddTui();
        using var app = builder.Build();

        var handlers = app.Services.GetRequiredService<IMauiHandlersFactory>();

        Assert.Equal(typeof(SKCanvasViewHandler), handlers.GetHandlerType(typeof(SKCanvasView)));
        // TuiHostView derives from SKCanvasView, so the same handler resolves for it.
        Assert.Equal(typeof(SKCanvasViewHandler), handlers.GetHandlerType(typeof(TuiHostView)));
    }

    [Fact]
    public void WithoutUseTeddTui_NoHandlerIsRegisteredForTheHostView()
    {
        var builder = MauiApp.CreateBuilder(useDefaults: false);
        using var app = builder.Build();

        // With no ConfigureMauiHandlers call at all (which UseTeddTui/UseSkiaSharp makes),
        // MAUI hosting never registers IMauiHandlersFactory in the first place; that absence
        // is itself proof no handler is registered for the host view.
        var handlers = app.Services.GetService<IMauiHandlersFactory>();

        Assert.True(handlers is null || handlers.GetHandlerType(typeof(TuiHostView)) is null);
    }
}
