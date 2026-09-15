using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Tests;

/// <summary>
/// ActivityIndicator frames, layout stability, repaint requests, and the timer that parks while
/// nothing draws the spinner. Deterministic tests step the animation through the internal
/// <c>Tick</c> with a long interval so the real timer never fires; one test runs the real timer.
/// </summary>
public class ActivityIndicatorTests
{
    private const string X = "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";

    private const string PageXaml = @"
<StackPanel Orientation='Horizontal' " + X + @">
  <ActivityIndicator x:Name='Spinner' Text='Loading' Interval='600000' />
  <TextBlock x:Name='After' Text='|' />
</StackPanel>";

    private sealed class PageController
    {
        public ActivityIndicator Spinner = null!;
        public TextBlock After = null!;
    }

    private static (PageController Page, ControlTestHost Host) CreatePage()
    {
        var page = new PageController();
        var host = new ControlTestHost(XamlLoader.Load(PageXaml, page), 20, 2);
        return (page, host);
    }

    [Fact]
    public void Stopped_TheSpinnerCellIsBlank_AndTheTextFollows()
    {
        var (_, host) = CreatePage();

        var frame = host.RenderFrame();

        Assert.Equal("  Loading|", ControlTestHost.Row(frame, 0)[..10]);
    }

    [Fact]
    public void Running_ShowsTheFirstFrame_WithoutMovingTheLayout()
    {
        var (page, host) = CreatePage();
        host.RenderFrame();
        int afterX = page.After.RenderSize.X;

        page.Spinner.IsRunning = true;
        var frame = host.RenderFrame();

        Assert.Equal("⠋ Loading|", ControlTestHost.Row(frame, 0)[..10]);
        Assert.Equal(afterX, page.After.RenderSize.X);
    }

    [Fact]
    public void EachTick_AdvancesOneFrame_AndAsksTheHostForARepaint()
    {
        var (page, host) = CreatePage();
        page.Spinner.IsRunning = true;
        host.RenderFrame();
        int repaints = 0;
        host.Window.VisualChanged += (_, _) => repaints++;

        page.Spinner.Tick();

        Assert.True(repaints > 0);
        Assert.Equal('⠙', host.RenderFrame().GetPixel(0, 0).Character);

        page.Spinner.Tick();

        Assert.Equal('⠹', host.RenderFrame().GetPixel(0, 0).Character);
    }

    [Fact]
    public void Frames_WrapAround()
    {
        var spinner = new ActivityIndicator { Frames = "ab", Interval = 600000, IsRunning = true };
        var host = new ControlTestHost(spinner, 5, 1);
        var seen = new List<char>();

        for (int i = 0; i < 4; i++)
        {
            seen.Add(host.RenderFrame().GetPixel(0, 0).Character);
            spinner.Tick();
        }

        Assert.Equal("abab", new string(seen.ToArray()));
    }

    [Fact]
    public void ASpinnerNobodyDraws_ParksItsTimer_UntilItIsDrawnAgain()
    {
        var spinner = new ActivityIndicator { Interval = 600000 };
        var host = new ControlTestHost(spinner, 5, 1);
        spinner.IsRunning = true;
        host.RenderFrame();

        spinner.Tick();
        Assert.Equal(1, spinner.Frame);
        Assert.False(spinner.IsTimerParked);

        // Nothing drew the spinner since the last tick: detached, hidden or scrolled away.
        spinner.Tick();
        Assert.Equal(1, spinner.Frame);
        Assert.True(spinner.IsTimerParked);

        host.RenderFrame();
        Assert.False(spinner.IsTimerParked);

        spinner.Tick();
        Assert.Equal(2, spinner.Frame);
    }

    [Fact]
    public void Stopping_BlanksTheSpinner()
    {
        var (page, host) = CreatePage();
        page.Spinner.IsRunning = true;
        host.RenderFrame();

        page.Spinner.IsRunning = false;
        var frame = host.RenderFrame();

        Assert.Equal(' ', frame.GetPixel(0, 0).Character);
        Assert.Equal("  Loading|", ControlTestHost.Row(frame, 0)[..10]);
    }

    [Fact]
    public void TheRealTimer_AdvancesTheSpinner_AndStopsWithIt()
    {
        var spinner = new ActivityIndicator { Interval = 5 };
        var host = new ControlTestHost(spinner, 5, 1);
        spinner.IsRunning = true;

        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (spinner.Frame < 3 && DateTime.UtcNow < deadline)
        {
            host.RenderFrame();
            Thread.Sleep(10);
        }

        spinner.IsRunning = false;
        Assert.True(spinner.Frame >= 3, $"only {spinner.Frame} frames in 10 s");

        Thread.Sleep(50);
        int stoppedAt = spinner.Frame;
        Thread.Sleep(100);
        Assert.Equal(stoppedAt, spinner.Frame);
    }
}
