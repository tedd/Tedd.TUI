using SkiaSharp;
using Tedd.TUI.Platform.WinUI.Tests.TestInfrastructure;
using Windows.System;

using WinPoint = Windows.Foundation.Point;

namespace Tedd.TUI.Platform.WinUI.Tests;

/// <summary>
/// Behaviour of the WinUI host, driven through <see cref="WinUIHostModel"/>: the exact pointer,
/// wheel, keyboard and paint conversions <c>TuiHostControl</c> applies before handing over to
/// the shared <c>TuiSurfaceController</c> / <c>SkiaCellSurface</c>, checked against what the
/// hosted TUI controls actually do.
/// </summary>
public class TuiHostControlBehaviourTests
{
    private static readonly TuiColor Red = TuiColor.FromRgb(255, 0, 0);

    private sealed class ClickController
    {
        public int Clicks;
        public void OnGo() => Clicks++;
    }

    /// <summary>Counts the mouse moves that reach it (routed events bubble up from the hit child).</summary>
    private sealed class MoveProbe : Button
    {
        public int Moves;
        public override void OnMouseMove(MouseEventArgs e)
        {
            Moves++;
            base.OnMouseMove(e);
        }
    }

    private static WinUIHostModel HostWith(UIElement content, out TuiWindow window, int pixelWidth = 640, int pixelHeight = 200)
    {
        var host = new WinUIHostModel();
        window = new TuiWindow { Content = content };
        host.Controller.SetContent(window);
        host.Paint(pixelWidth, pixelHeight);
        return host;
    }

    // ------------------------------------------------------------------ paint

    [Fact]
    public void Paint_RendersWithTheSkiaSurfaceCapabilities()
    {
        using var host = new WinUIHostModel();
        host.Controller.SetContent(new TuiWindow());

        var buffer = host.Paint(640, 400);

        Assert.NotNull(buffer);
        Assert.Equal(host.Surface.CellsForSize(640, 400), (host.Columns, host.Rows));
        Assert.Equal((host.Columns, host.Rows), (buffer!.Width, buffer.Height));

        var capabilities = host.Controller.Window.Capabilities;
        Assert.True(capabilities.SupportsGraphics);
        Assert.Equal(Math.Max(1, (int)MathF.Round(host.Surface.CellWidth)), capabilities.CharPixelWidth);
        Assert.Equal(Math.Max(1, (int)MathF.Round(host.Surface.CellHeight)), capabilities.CharPixelHeight);
        Assert.NotNull(buffer.Graphics); // graphics-capable hosts get a placement list
    }

    [Fact]
    public void Paint_FillsEveryCellWithTheWindowBackground()
    {
        using var host = new WinUIHostModel();
        host.Controller.SetContent(new TuiWindow { Background = Red });

        var buffer = host.Paint(320, 160)!;

        for (int y = 0; y < buffer.Height; y++)
            for (int x = 0; x < buffer.Width; x++)
                Assert.Equal(Red.Packed, buffer.GetPixel(x, y).Background.Packed);
    }

    [Fact]
    public void Paint_PutsTextBlockCharactersIntoTheTopLeftCells()
    {
        using var host = HostWith(new TextBlock { Text = "Hi" }, out _);
        var buffer = host.Controller.RenderFrame(host.Columns, host.Rows, host.Surface.CreateCapabilities());

        Assert.Equal('H', buffer.GetPixel(0, 0).Character);
        Assert.Equal('i', buffer.GetPixel(1, 0).Character);
    }

    [Fact]
    public void PaintToBitmap_PaintsBackgroundPixels_AndClearsTheBandOutsideTheGridBlack()
    {
        using var host = new WinUIHostModel();
        host.Controller.SetContent(new TuiWindow { Background = Red });

        var (gridWidth, gridHeight) = host.Surface.SizeForCells(10, 4);
        int width = (int)MathF.Ceiling(gridWidth) + 7;   // leaves a right/bottom band no cell covers
        int height = (int)MathF.Ceiling(gridHeight) + 5;
        using var bitmap = host.PaintToBitmap(width, height);

        Assert.Equal((10, 4), (host.Columns, host.Rows));
        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel((int)(host.Surface.CellWidth * 1.5f), (int)(host.Surface.CellHeight * 1.5f)));
        Assert.Equal(SKColors.Black, bitmap.GetPixel(width - 1, height - 1));
    }

    [Fact]
    public void InvalidXaml_SetsLoadError_AndTheHostPaintsItsErrorTextInsteadOfThrowing()
    {
        using var host = new WinUIHostModel();
        host.Controller.SetContent(xaml: "<Not-Valid-Xaml<");

        // The controller only parses the markup when the window is first needed, i.e. inside
        // RenderFrame, so the first paint after SetContent renders an empty window and merely
        // records LoadError; the host switches to its error text from the next paint on.
        Assert.NotNull(host.Paint(800, 120));
        Assert.NotNull(host.Controller.LoadError);
        Assert.Null(host.Paint(800, 120));

        using var bitmap = host.PaintToBitmap(800, 120);
        // DrawError writes orange (FF4500) glyphs on the first text line.
        bool orangeInk = false;
        for (int y = 0; y < (int)(host.Surface.CellHeight * 2) && !orangeInk; y++)
            for (int x = 0; x < bitmap.Width && !orangeInk; x++)
            {
                var p = bitmap.GetPixel(x, y);
                orangeInk = p.Red > 180 && p.Green < 140 && p.Blue < 80;
            }
        Assert.True(orangeInk, "expected the load error to be painted in orange");
    }

    [Fact]
    public void RenderRequested_QueuesOneInvalidatePerFrame()
    {
        var text = new TextBlock { Text = "before" };
        using var host = HostWith(text, out _);
        int baseline = host.InvalidateRequests;

        text.Text = "first change";
        text.Text = "second change";
        Assert.Equal(baseline + 1, host.InvalidateRequests); // coalesced until the canvas repaints

        host.Paint(640, 200);
        text.Text = "after repaint";
        Assert.Equal(baseline + 2, host.InvalidateRequests);
    }

    [Fact]
    public void FontChange_RecreatesTheSurfaceAtTheScaledPixelSize()
    {
        using var host = new WinUIHostModel(monoFontSize: 16, rasterizationScale: 1.5);
        host.Controller.SetContent(new TuiWindow());
        host.Paint(600, 300);
        int rowsBefore = host.Rows;

        Assert.Equal(24f, host.Surface.FontSize); // 16 logical px * 1.5 rasterization scale

        host.ChangeFont(null, 20);
        host.Paint(600, 300);

        Assert.Equal(30f, host.Surface.FontSize);
        Assert.True(host.Rows < rowsBefore, "a bigger font must fit fewer rows into the same canvas");
    }

    // ------------------------------------------------------------------ pointer

    [Fact]
    public void PointerPressAndRelease_OnTheButtonCell_RaisesClick()
    {
        bool clicked = false;
        var button = new Button { Content = "OK" };
        button.Click += (_, _) => clicked = true;
        using var host = HostWith(button, out _);

        var (x, y) = host.FindCell(button);
        var position = host.CellCenter(x, y);
        Assert.True(host.PointerPressed(position));
        host.PointerReleased(position);

        Assert.True(clicked);
    }

    [Fact]
    public void PointerPress_WithoutTheLeftButton_IsIgnored()
    {
        bool clicked = false;
        var button = new Button { Content = "OK" };
        button.Click += (_, _) => clicked = true;
        using var host = HostWith(button, out _);

        var position = host.CellCenter(host.FindCell(button).X, host.FindCell(button).Y);
        Assert.False(host.PointerPressed(position, isLeftButtonPressed: false));
        host.PointerReleased(position);

        Assert.False(clicked);
    }

    [Fact]
    public void PointerPress_OutsideTheButton_DoesNotClick()
    {
        bool clicked = false;
        var button = new Button { Content = "OK" };
        button.Click += (_, _) => clicked = true;
        using var host = HostWith(button, out _);

        var farCorner = host.CellCenter(host.Columns - 1, host.Rows - 1);
        host.PointerPressed(farCorner);
        host.PointerReleased(farCorner);

        Assert.False(clicked);
    }

    [Fact]
    public void PointerMoved_IsForwardedOnlyWhenTheHoveredCellChanges()
    {
        var probe = new MoveProbe { Content = "hover me" };
        using var host = HostWith(probe, out _);
        var cells = host.FindCells(probe).Take(2).ToArray();
        Assert.Equal(2, cells.Length);

        var first = host.CellCenter(cells[0].X, cells[0].Y);
        host.PointerMoved(first);
        host.PointerMoved(new WinPoint(first.X + host.Surface.CellWidth * 0.25, first.Y)); // same cell, other sub-cell offset
        Assert.Equal(1, probe.Moves);

        host.PointerMoved(host.CellCenter(cells[1].X, cells[1].Y));
        Assert.Equal(2, probe.Moves);
    }

    [Fact]
    public void ToCell_ClampsPointerPositionsToTheRenderedGrid()
    {
        using var host = new WinUIHostModel();
        host.Controller.SetContent(new TuiWindow());
        var (width, height) = host.Surface.SizeForCells(10, 4);
        host.Paint((int)MathF.Ceiling(width), (int)MathF.Ceiling(height));

        Assert.Equal((0.0, 0.0), host.ToCell(new WinPoint(-100, -100)));
        var (cx, cy) = host.ToCell(new WinPoint(100000, 100000));
        Assert.Equal((9, 3), ((int)Math.Floor(cx), (int)Math.Floor(cy)));
        Assert.Equal((9.999, 3.999), (cx, cy));
    }

    [Fact]
    public void ToCell_AppliesTheRasterizationScale_SoLogicalPositionsMapToTheSameCell()
    {
        using var scale1 = new WinUIHostModel(rasterizationScale: 1.0);
        using var scale2 = new WinUIHostModel(rasterizationScale: 2.0);
        scale1.Controller.SetContent(new TuiWindow());
        scale2.Controller.SetContent(new TuiWindow());
        scale1.Paint(400, 200);
        scale2.Paint(800, 400); // same logical size at 200% DPI

        Assert.Equal((scale1.Columns, scale1.Rows), (scale2.Columns, scale2.Rows));

        var logical = scale1.CellCenter(3, 1); // logical pixels are DPI independent
        var (x1, y1) = scale1.ToCell(logical);
        var (x2, y2) = scale2.ToCell(logical);
        Assert.Equal(((int)x1, (int)y1), ((int)x2, (int)y2));
        Assert.Equal((3, 1), ((int)x2, (int)y2));
    }

    // ------------------------------------------------------------------ wheel

    private static ScrollViewer TallScrollViewer(int lines = 40)
    {
        var stack = new StackPanel();
        for (int i = 0; i < lines; i++)
            stack.Children.Add(new TextBlock { Text = $"line {i}" });
        return new ScrollViewer { Content = stack };
    }

    [Fact]
    public void PointerWheel_OneNotchTowardTheUser_ScrollsByWheelScrollLines()
    {
        var viewer = TallScrollViewer();
        using var host = HostWith(viewer, out _, pixelHeight: 120);
        var position = host.CellCenter(1, 1);

        Assert.True(host.PointerWheelChanged(position, -120)); // MouseWheelDelta: -120 = one notch toward the user
        Assert.Equal(ScrollViewer.WheelScrollLines, viewer.VerticalOffset);

        Assert.True(host.PointerWheelChanged(position, +120));
        Assert.Equal(0, viewer.VerticalOffset);
    }

    [Fact]
    public void PointerWheel_PrecisionDeltas_AccumulateIntoWholeNotches()
    {
        var viewer = TallScrollViewer();
        using var host = HostWith(viewer, out _, pixelHeight: 120);
        var position = host.CellCenter(1, 1);

        host.PointerWheelChanged(position, -40);
        host.PointerWheelChanged(position, -40);
        Assert.Equal(0, viewer.VerticalOffset); // 80/120 of a notch: nothing yet

        host.PointerWheelChanged(position, -40);
        Assert.Equal(ScrollViewer.WheelScrollLines, viewer.VerticalOffset);
    }

    [Fact]
    public void PointerWheel_ZeroDelta_IsDroppedByTheHost()
    {
        var viewer = TallScrollViewer();
        using var host = HostWith(viewer, out _, pixelHeight: 120);

        Assert.False(host.PointerWheelChanged(host.CellCenter(1, 1), 0));
        Assert.Equal(0, viewer.VerticalOffset);
    }

    // ------------------------------------------------------------------ keyboard

    [Fact]
    public void KeyDown_ControlKeys_ReachTheFocusedTextBox()
    {
        var textBox = new TextBox { Width = 15, Text = "abc" };
        using var host = HostWith(textBox, out _); // initial focus lands on the TextBox

        Assert.True(host.KeyDown(VirtualKey.End));
        Assert.True(host.KeyDown(VirtualKey.Back));

        Assert.Equal("ab", textBox.Text);
    }

    [Fact]
    public void KeyDown_PlainPrintableKey_IsLeftToCharacterReceived()
    {
        var textBox = new TextBox { Width = 15, Text = "abc" };
        using var host = HostWith(textBox, out _);

        Assert.False(host.KeyDown(VirtualKey.A));
        Assert.False(host.KeyDown(VirtualKey.Number1, ConsoleModifiers.Shift));

        Assert.Equal("abc", textBox.Text);
    }

    [Fact]
    public void KeyDown_CtrlChord_GoesThroughMap_SoCtrlASelectsAll()
    {
        var textBox = new TextBox { Width = 15, Text = "abc" };
        using var host = HostWith(textBox, out _);

        Assert.True(host.KeyDown(VirtualKey.A, ConsoleModifiers.Control));

        Assert.Equal(3, textBox.SelectionLength);
        Assert.Equal("abc", textBox.Text);
    }

    [Fact]
    public void KeyDown_UnmappedKey_IsNotHandled()
    {
        var textBox = new TextBox { Width = 15, Text = "abc" };
        using var host = HostWith(textBox, out _);

        Assert.False(host.KeyDown(VirtualKey.Shift));
        Assert.False(host.KeyDown(VirtualKey.Decimal, ConsoleModifiers.Control)); // chord, but Map has no key for it
    }

    [Fact]
    public void CharacterReceived_TypesIntoTheFocusedTextBox()
    {
        var textBox = new TextBox { Width = 15 };
        using var host = HostWith(textBox, out _);

        host.Type("Hi 5");

        Assert.Equal("Hi 5", textBox.Text);
    }

    [Fact]
    public void CharacterReceived_FiltersControlCharacters()
    {
        var textBox = new TextBox { Width = 15, Text = "abc" };
        using var host = HostWith(textBox, out _);

        Assert.False(host.CharacterReceived('\r'));
        Assert.False(host.CharacterReceived('\n'));
        Assert.False(host.CharacterReceived('\x1b'));
        Assert.False(host.CharacterReceived('\x7f'));

        Assert.Equal("abc", textBox.Text);
    }

    [Fact]
    public void KeyDown_Tab_MovesFocusToTheNextControl()
    {
        var first = new TextBox { Width = 10 };
        var second = new TextBox { Width = 10 };
        var stack = new StackPanel();
        stack.Children.Add(first);
        stack.Children.Add(second);
        using var host = HostWith(stack, out _);
        Assert.True(first.IsFocused);

        Assert.True(host.KeyDown(VirtualKey.Tab));
        host.Type("x");

        Assert.True(second.IsFocused);
        Assert.Equal("x", second.Text);
        Assert.Equal("", first.Text ?? "");
    }

    [Fact]
    public void KeyDown_Enter_ClicksTheFocusedButton_WhenItClicksOnPress()
    {
        bool clicked = false;
        var button = new Button { Content = "OK", ClickMode = ClickMode.Press };
        button.Click += (_, _) => clicked = true;
        using var host = HostWith(button, out _); // initial focus lands on the Button

        Assert.True(host.KeyDown(VirtualKey.Enter));

        Assert.True(clicked);
    }

    [Fact(Skip = "Known gap: TuiSurfaceController.ProcessKey only ever delivers KeyDown, but a Button with the default ClickMode.Release fires Click from OnKeyUp, so Enter/Space never clicks a focused button on the WinUI (or MAUI/Avalonia/Skia) host. Reported; fix belongs in the controller, not the tests.")]
    public void KeyDown_Enter_ClicksTheFocusedButton_WithTheDefaultClickMode()
    {
    }

    // ------------------------------------------------------------------ content

    [Fact]
    public void XamlWithController_BindsClickHandlersToControllerMethods()
    {
        var controller = new ClickController();
        using var host = new WinUIHostModel();
        host.Controller.SetContent(xaml: "<Button Content='Go' Click='OnGo'/>", controller: controller);
        host.Paint(640, 200);
        Assert.Null(host.Controller.LoadError);

        var button = Assert.IsType<Button>(host.Controller.Window.Content);
        var position = host.CellCenter(host.FindCell(button).X, host.FindCell(button).Y);
        host.PointerPressed(position);
        host.PointerReleased(position);

        Assert.Equal(1, controller.Clicks);
    }

    [Fact(Skip = "TuiHostControl is a Microsoft.UI.Xaml UserControl hosting an SKXamlCanvas; constructing it in a plain xunit process (STA or MTA) fails in Microsoft.UI.Xaml.Controls.UserControl..ctor with COMException 0x80040154 (REGDB_E_CLASSNOTREG) because no WinUI Application/XAML runtime is initialised. Its glue is covered through WinUIHostModel instead.")]
    public void TuiHostControl_RequiresTheWinUIXamlRuntime()
    {
    }
}
