using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure;
using Tedd.TUI.Surface.Skia;
using static Tedd.TUI.Platform.Avalonia.Tests.TestInfrastructure.Scenes;

namespace Tedd.TUI.Platform.Avalonia.Tests;

/// <summary>Grid sizing, invalidation and the capabilities the host hands to the TUI.</summary>
public class TuiHostControlLayoutTests
{
    [AvaloniaFact]
    public void ColumnsAndRows_FollowTheControlBounds()
    {
        using var fixture = new HeadlessTuiHost(new TuiWindow(), 30, 8);
        fixture.Capture();
        Assert.Equal((30, 8), (fixture.Host.Columns, fixture.Host.Rows));

        fixture.Resize(20, 5);
        var frame = fixture.Capture();

        Assert.Equal((20, 5), (fixture.Host.Columns, fixture.Host.Rows));
        Assert.Equal(fixture.PixelWidth, frame.Width);
        Assert.Equal(fixture.PixelHeight, frame.Height);
    }

    [AvaloniaFact]
    public void HostedTextChange_IsRepaintedOnTheNextDispatcherPass()
    {
        var text = new TextBlock { Text = "XXXXX", Foreground = Green };
        using var fixture = new HeadlessTuiHost(new TuiWindow { Content = text }, 12, 3);
        var before = fixture.Capture();
        for (int x = 0; x < 5; x++)
            PixelAssert.Ink(before, x, 0, Black, Green);

        text.Text = "";
        Dispatcher.UIThread.RunJobs();
        var cleared = fixture.Capture();
        for (int x = 0; x < 5; x++)
            PixelAssert.Blank(cleared, x, 0, Black);

        text.Text = "ZZ";
        Dispatcher.UIThread.RunJobs();
        var after = fixture.Capture();
        PixelAssert.Ink(after, 0, 0, Black, Green);
        PixelAssert.Ink(after, 1, 0, Black, Green);
        PixelAssert.Blank(after, 2, 0, Black);
    }

    [AvaloniaFact]
    public void FontSizeChange_RebuildsTheCellGrid()
    {
        using var fixture = new HeadlessTuiHost(new TuiWindow(), 24, 6);
        fixture.Capture();
        Assert.Equal(24, fixture.Host.Columns);

        fixture.Host.FontSize = 24;
        fixture.Capture();

        using var bigger = new SkiaCellSurface(null, 24f);
        var expected = bigger.CellsForSize(fixture.PixelWidth, fixture.PixelHeight);
        Assert.Equal(expected.Columns, fixture.Host.Columns);
        Assert.Equal(expected.Rows, fixture.Host.Rows);
        Assert.True(fixture.Host.Columns < 24, "a larger font fits fewer columns in the same window");
    }

    [AvaloniaTheory]
    [InlineData(12.0)]
    [InlineData(16.0)]
    [InlineData(22.0)]
    public void FontSize_DrivesTheCellMetrics_AndTheGridStillLinesUp(double fontSize)
    {
        var (window, border, _) = BorderScene();
        var host = new TuiHostControl { Window = window, FontSize = fontSize };
        using var fixture = new HeadlessTuiHost(host, 12, 5);

        var frame = fixture.Capture();

        using var expected = new SkiaCellSurface(null, (float)fontSize);
        Assert.Equal(expected.CellWidth, fixture.Metrics.CellWidth);
        Assert.Equal(expected.CellHeight, fixture.Metrics.CellHeight);
        Assert.Equal((12, 5), (fixture.Host.Columns, fixture.Host.Rows));

        var o = border.PointToScreen(new Point(0, 0));
        PixelAssert.Ink(frame, o.X, o.Y, Blue, Red);
        PixelAssert.Ink(frame, o.X + 1, o.Y + 1, Blue, Green);
        PixelAssert.Blank(frame, o.X + 5, o.Y + 2, Blue);
    }

    [AvaloniaFact]
    public void HostedWindow_ReceivesTheSurfaceCapabilities()
    {
        using var fixture = new HeadlessTuiHost(new TuiWindow(), 10, 3);
        fixture.Capture();

        var capabilities = fixture.Host.HostedWindow.Capabilities;

        Assert.True(capabilities.SupportsGraphics);
        Assert.Equal((int)MathF.Round(fixture.Metrics.CellWidth), capabilities.CharPixelWidth);
        Assert.Equal((int)MathF.Round(fixture.Metrics.CellHeight), capabilities.CharPixelHeight);
    }

    [AvaloniaFact]
    public void FirstFrame_GivesInitialFocusToTheFirstFocusableControl()
    {
        var first = new TextBox { Width = 8 };
        var second = new TextBox { Width = 8 };
        var stack = new StackPanel();
        stack.AddChild(new TextBlock { Text = "Name:" });
        stack.AddChild(first);
        stack.AddChild(second);
        var host = new TuiHostControl { Window = new TuiWindow { Content = stack } };
        Assert.False(first.IsFocused);

        using var fixture = new HeadlessTuiHost(host, 12, 4);

        Assert.True(first.IsFocused);
        Assert.False(second.IsFocused);
    }

    [AvaloniaFact]
    public void Measure_WithoutConstraint_DefaultsToAn80x25Grid()
    {
        var host = new TuiHostControl { Window = new TuiWindow() };

        host.Measure(global::Avalonia.Size.Infinity);

        using var metrics = new SkiaCellSurface(null, 16f);
        Assert.Equal(80 * metrics.CellWidth, host.DesiredSize.Width, 0.01);
        Assert.Equal(25 * metrics.CellHeight, host.DesiredSize.Height, 0.01);
    }
}
