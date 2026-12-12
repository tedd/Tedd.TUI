using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using Moq;
using Tedd.TUI.Platform.Blazor.Components;

namespace Tedd.TUI.Platform.Blazor.Tests;

public class TuiViewResizeTests
{
    [Fact]
    public async Task ParentRenderingAgainPreservesTheBrowserMeasuredDomSize()
    {
        using var services = new ServiceCollection()
            .AddSingleton(Mock.Of<IJSRuntime>())
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            ResizeTestView view = null!;
            var parentParameters = ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(TuiView.Mode)] = TuiRenderMode.Dom,
                [nameof(TuiView.Width)] = 20,
                [nameof(TuiView.Height)] = 10,
                [nameof(ResizeTestView.Capture)] = (Action<ResizeTestView>)(component => view = component),
            });
            var html = await renderer.RenderComponentAsync<ResizeTestView>(parentParameters);
            Assert.Contains("width: 200px; height: 180px", html.ToHtmlString());

            view.OnBrowserResize(32, 15);
            Assert.Contains("width: 320px; height: 270px", html.ToHtmlString());

            await view.SetParametersAsync(parentParameters);
            Assert.Contains("width: 320px; height: 270px", html.ToHtmlString());

            view.OnBrowserResize(20, 10);
            Assert.Contains("width: 200px; height: 180px", html.ToHtmlString());
        });
    }

    public sealed class ResizeTestView : TuiView
    {
        [Parameter] public Action<ResizeTestView>? Capture { get; set; }

        protected override void OnInitialized()
        {
            base.OnInitialized();
            Capture?.Invoke(this);
        }
    }
}
