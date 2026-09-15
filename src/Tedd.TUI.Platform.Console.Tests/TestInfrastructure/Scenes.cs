// Shared terminal test infrastructure. Tedd.TUI.Platform.WindowsTerminal.Tests and
// Tedd.TUI.Platform.LinuxTerminal.Tests link this file (see their .csproj).
using Tedd.TUI.Tests.TestInfrastructure;

namespace Tedd.TUI.Platform.Console.Tests.TestInfrastructure;

/// <summary>
/// Small control trees rendered by the terminal renderer tests. Colours are set explicitly
/// so the expected output does not depend on the active theme.
/// </summary>
internal static class Scenes
{
    /// <summary>
    /// A 12x3 window holding a single-line <see cref="Border"/> around the text "Hi". Every
    /// cell is white on black, so each row is one uninterrupted run:
    /// <code>
    /// ┌──────────┐
    /// │Hi        │
    /// └──────────┘
    /// </code>
    /// </summary>
    public const string BorderedTextRow0 = "┌──────────┐";
    public const string BorderedTextRow1 = "│Hi        │";
    public const string BorderedTextRow2 = "└──────────┘";

    public static ControlTestHost BorderedText()
    {
        var text = new TextBlock { Text = "Hi", Foreground = TuiColor.White, Background = TuiColor.Black };
        var border = new Border
        {
            Child = text,
            Padding = new Thickness(0),
            BorderColor = TuiColor.White,
            Background = TuiColor.Black,
        };
        return new ControlTestHost(border, 12, 3);
    }

    /// <summary>
    /// A 12x5 <see cref="ScrollViewer"/> (11 text columns plus a visible vertical scrollbar)
    /// over forty lines "line 00" .. "line 39".
    /// </summary>
    public static ControlTestHost ScrollableLines()
    {
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        for (int i = 0; i < 40; i++)
        {
            stack.Children.Add(new TextBlock { Text = $"line {i:00}" });
        }

        var viewer = new ScrollViewer
        {
            Content = stack,
            VerticalScrollBarVisibility = ScrollBarVisibility.Visible,
        };
        return new ControlTestHost(viewer, 12, 5);
    }

    /// <summary>
    /// A 20x6 window with two header rows above a <see cref="Button"/> whose click handler
    /// relabels it from "OK" to "GO", so a click is guaranteed to change the button's cells
    /// and nothing above them.
    /// </summary>
    public static (ControlTestHost Host, Button Button) ButtonUnderHeader()
    {
        var stack = new StackPanel { Orientation = Orientation.Vertical };
        stack.Children.Add(new TextBlock { Text = "Header" });
        stack.Children.Add(new TextBlock { Text = "------" });

        var button = new Button { Content = "OK" };
        button.Click += (_, _) => button.Content = "GO";
        stack.Children.Add(button);

        return (new ControlTestHost(stack, 20, 6), button);
    }
}
