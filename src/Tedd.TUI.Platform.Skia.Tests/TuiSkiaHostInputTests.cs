using System;
using Tedd.TUI;
using Tedd.TUI.Platform.Skia;

namespace Tedd.TUI.Platform.Skia.Tests;

/// <summary>
/// Pointer input for the standalone host: pixel positions have to arrive at the TUI with
/// the precision they were reported in, and the wheel has to arrive at all.
/// </summary>
public class TuiSkiaHostInputTests
{
    private static (TuiSkiaHost Host, ScrollBar Bar) ScrollBarHost(int columns = 6, int rows = 12)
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

        var host = new TuiSkiaHost();
        host.SetContent(new TuiWindow { Content = bar });
        using var _ = host.RenderToImage(columns, rows); // arrange the tree so hit testing works
        return (host, bar);
    }

    [Fact]
    public void DragOfLessThanOneCell_StillScrolls()
    {
        var (host, bar) = ScrollBarHost();
        using var __ = host;

        // The thumb sits at the top of the track (row 1) while Value is 0.
        float thumbX = host.CellWidth * 0.5f;
        float thumbY = host.CellHeight * 1.5f;
        host.MouseDown(thumbX, thumbY);
        Assert.Equal(0, bar.Value);

        // Half a cell down the track: whole-cell input would round this away entirely.
        host.MouseMove(thumbX, thumbY + host.CellHeight * 0.5f);

        Assert.True(bar.Value > 0, $"Half a cell of drag should have scrolled, but Value stayed at {bar.Value}.");
        host.MouseUp(thumbX, thumbY + host.CellHeight * 0.5f);
    }

    [Fact]
    public void DragDistance_TracksThePixelsTheGestureCovered()
    {
        var (host, bar) = ScrollBarHost();
        using var __ = host;

        float thumbX = host.CellWidth * 0.5f;
        float thumbY = host.CellHeight * 1.5f;

        host.MouseDown(thumbX, thumbY);
        host.MouseMove(thumbX, thumbY + host.CellHeight * 2f);
        int afterTwoCells = bar.Value;

        host.MouseMove(thumbX, thumbY + host.CellHeight * 4f);
        int afterFourCells = bar.Value;
        host.MouseUp(thumbX, thumbY + host.CellHeight * 4f);

        Assert.True(afterTwoCells > 0);
        Assert.True(afterFourCells > afterTwoCells,
            $"Dragging twice as far should scroll further, but {afterFourCells} is not past {afterTwoCells}.");
    }

    [Fact]
    public void MouseWheel_ScrollsTheControlUnderThePointer()
    {
        var (host, bar) = ScrollBarHost();
        using var __ = host;
        bar.Value = 50;

        host.MouseWheel(host.CellWidth * 0.5f, host.CellHeight * 5.5f, -120);
        int afterDown = bar.Value;

        host.MouseWheel(host.CellWidth * 0.5f, host.CellHeight * 5.5f, 120);

        Assert.True(afterDown > 50, $"A wheel notch away from the user should scroll down, but Value went to {afterDown}.");
        Assert.Equal(50, bar.Value);
    }

    [Fact]
    public void MouseWheel_OutsideAnyScrollableContent_ChangesNothing()
    {
        using var host = new TuiSkiaHost();
        var button = new Button { Content = "OK" };
        host.SetContent(new TuiWindow { Content = button });
        using var _ = host.RenderToImage(20, 6);

        host.MouseWheel(host.CellWidth * 10f, host.CellHeight * 4f, -120);

        Assert.False(button.IsPressed);
    }

    [Fact]
    public void PointerPositions_AreClampedToTheRenderedGrid()
    {
        var (host, bar) = ScrollBarHost();
        using var __ = host;

        // Far past the bottom edge: the press still lands on the bar's last row rather
        // than missing the control entirely.
        host.MouseDown(host.CellWidth * 0.5f, host.CellHeight * 1000f);

        Assert.Equal(bar.SmallChange, bar.Value);
        host.MouseUp(host.CellWidth * 0.5f, host.CellHeight * 1000f);
    }

    [Fact]
    public void ToCell_StillClampsToTheRenderedGrid()
    {
        using var host = new TuiSkiaHost();
        host.SetContent(new TuiWindow());
        using var _ = host.RenderToImage(10, 4);

        Assert.Equal((0, 0), host.ToCell(-100f, -100f));
        Assert.Equal((9, 3), host.ToCell(100000f, 100000f));
        Assert.Equal((1, 1), host.ToCell(host.CellWidth * 1.5f, host.CellHeight * 1.5f));
    }

    [Fact]
    public void EnterKey_ClicksTheFocusedButton()
    {
        var button = new Button { Content = "OK" };
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        using var host = new TuiSkiaHost();
        host.SetContent(new TuiWindow { Content = button });
        using var _ = host.RenderToImage(20, 5); // the first frame gives the button initial focus
        Assert.True(button.IsFocused);

        // ButtonBase arms on KeyDown and clicks on KeyUp; one ProcessKey delivers both.
        host.ProcessKey(ConsoleKey.Enter);

        Assert.Equal(1, clicks);
        Assert.False(button.IsPressed);
    }

    [Fact]
    public void SentSpace_ClicksTheFocusedCheckBox()
    {
        var checkBox = new CheckBox { Content = "Agree" };
        using var host = new TuiSkiaHost();
        host.SetContent(new TuiWindow { Content = checkBox });
        using var _ = host.RenderToImage(20, 5);
        Assert.True(checkBox.IsFocused);

        host.SendText(" ");

        Assert.True(checkBox.IsChecked);
        Assert.False(checkBox.IsPressed);
    }
}
