namespace Tedd.TUI.Controls;

/// <summary>
/// One entry in a <see cref="StatusBar"/>, equivalent to the WPF <c>StatusBarItem</c>: a
/// <see cref="ContentControl"/> with one cell of padding on each side so neighbouring items
/// never run together.
/// </summary>
public class StatusBarItem : ContentControl
{
    public StatusBarItem()
    {
        Padding = new Thickness(1, 0, 1, 0);
    }
}
