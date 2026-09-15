namespace Tedd.TUI.Controls;

/// <summary>
/// Attached properties that give any element a tooltip, equivalent to the WPF
/// <c>ToolTipService</c>. In XAML, <c>ToolTipService.ToolTip="Saves the file"</c> is the same as
/// <c>ToolTip="Saves the file"</c>.
/// </summary>
public static class ToolTipService
{
    public static readonly DependencyProperty ToolTipProperty =
        DependencyProperty.RegisterAttached("ToolTip", typeof(object), typeof(ToolTipService), null);

    /// <summary>The tooltip of <paramref name="element"/>: a string, a <see cref="ToolTip"/> or any other element.</summary>
    public static object? GetToolTip(UIElement element) => element.GetValue(ToolTipProperty);

    public static void SetToolTip(UIElement element, object? value) => element.SetValue(ToolTipProperty, value);

    public static readonly DependencyProperty InitialShowDelayProperty =
        DependencyProperty.RegisterAttached("InitialShowDelay", typeof(int), typeof(ToolTipService), 400);

    /// <summary>Milliseconds the pointer has to rest on the element before its tooltip shows. 0 shows it at once.</summary>
    public static int GetInitialShowDelay(UIElement element) => (int)element.GetValue(InitialShowDelayProperty)!;

    public static void SetInitialShowDelay(UIElement element, int value) => element.SetValue(InitialShowDelayProperty, value);

    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached("IsEnabled", typeof(bool), typeof(ToolTipService), true);

    /// <summary>False suppresses the tooltip of the element without removing it.</summary>
    public static bool GetIsEnabled(UIElement element) => (bool)element.GetValue(IsEnabledProperty)!;

    public static void SetIsEnabled(UIElement element, bool value) => element.SetValue(IsEnabledProperty, value);

    /// <summary>The tooltip to show for a <see cref="ToolTipProperty"/> value, or null for none.</summary>
    internal static ToolTip? CreateToolTip(object? value) => value switch
    {
        null => null,
        ToolTip tip => tip,
        string text when text.Length == 0 => null,
        _ => new ToolTip { Content = value },
    };
}
