using System;
using System.Reflection;
using Tedd.TUI.Tests.TestInfrastructure;
using Xunit;

namespace Tedd.TUI.Tests;

public class ComboBoxTests
{
    [Fact]
    public void TestDropdownHeight_WithManyItems_FitsInSpace()
    {
        // Setup
        var window = new TuiWindow();
        window.Measure(new Size(80, 25));
        window.Arrange(new Rect(0, 0, 80, 25));

        var comboBox = new ComboBox { VerticalAlignment = VerticalAlignment.Top };
        for (int i = 0; i < 10; i++)
        {
            comboBox.Items.Add($"Item {i}");
        }
        window.Content = comboBox;

        // Ensure layout
        window.Measure(new Size(80, 25));
        window.Arrange(new Rect(0, 0, 80, 25));

        // Act - Open dropdown
        var method = typeof(ComboBox).GetMethod("OpenDropdown", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(method);
        method.Invoke(comboBox, new object[] { window });

        // Assert - Check _popupListBox height
        var field = typeof(ComboBox).GetField("_popupListBox", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        var popupListBox = (ListBox)field.GetValue(comboBox);

        // Should be 10 (number of items) as there is plenty of space (24 lines below)
        Assert.Equal(10, popupListBox.Height);
    }

    [Fact]
    public void TestDropdownHeight_WithFewItems()
    {
        // Setup
        var window = new TuiWindow();
        window.Measure(new Size(80, 25));
        window.Arrange(new Rect(0, 0, 80, 25));

        var comboBox = new ComboBox { VerticalAlignment = VerticalAlignment.Top };
        comboBox.Items.Add("Item 1");
        comboBox.Items.Add("Item 2");
        window.Content = comboBox;

        // Ensure layout
        window.Measure(new Size(80, 25));
        window.Arrange(new Rect(0, 0, 80, 25));

        // Act - Open dropdown
        var method = typeof(ComboBox).GetMethod("OpenDropdown", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(method);
        method.Invoke(comboBox, new object[] { window });

        // Assert - Check _popupListBox height
        var field = typeof(ComboBox).GetField("_popupListBox", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        var popupListBox = (ListBox)field.GetValue(comboBox);

        // Should be 2 (number of items)
        Assert.Equal(2, popupListBox.Height);
    }

    [Fact]
    public void TestDropdownHeight_ClampedBySpace()
    {
        // Setup small window
        var window = new TuiWindow();
        // 5 height total. ComboBox takes 1. Space below is 4.
        // Border takes 2. Content space is 2.
        window.Measure(new Size(80, 5));
        window.Arrange(new Rect(0, 0, 80, 5));

        var comboBox = new ComboBox { VerticalAlignment = VerticalAlignment.Top };
        for (int i = 0; i < 10; i++)
        {
            comboBox.Items.Add($"Item {i}");
        }
        window.Content = comboBox;

        // Ensure layout
        window.Measure(new Size(80, 5));
        window.Arrange(new Rect(0, 0, 80, 5));

        // Act - Open dropdown
        var method = typeof(ComboBox).GetMethod("OpenDropdown", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(method);
        method.Invoke(comboBox, new object[] { window });

        // Assert
        var field = typeof(ComboBox).GetField("_popupListBox", BindingFlags.NonPublic | BindingFlags.Instance);
        var popupListBox = (ListBox)field.GetValue(comboBox);

        // Expected: Window H=5. ComboBox Y=0, H=1. Bottom=1. Space below=4.
        // Border H = ContentH + 2.
        // ContentH max = SpaceBelow - 2 = 2.
        Assert.Equal(2, popupListBox.Height);
    }

    [Fact]
    public void Properties_SetAndGet()
    {
        var cb = new ComboBox();

        cb.FocusedForeground = ConsoleColor.Red;
        Assert.Equal(ConsoleColor.Red, cb.FocusedForeground);

        cb.FocusedTextBackgroundColor = ConsoleColor.Blue;
        Assert.Equal(ConsoleColor.Blue, cb.FocusedTextBackgroundColor);

        cb.ArrowColor = ConsoleColor.Green;
        Assert.Equal(ConsoleColor.Green, cb.ArrowColor);

        cb.ArrowBackgroundColor = ConsoleColor.Yellow;
        Assert.Equal(ConsoleColor.Yellow, cb.ArrowBackgroundColor);

        cb.FocusedArrowColor = ConsoleColor.Cyan;
        Assert.Equal(ConsoleColor.Cyan, cb.FocusedArrowColor);

        cb.FocusedArrowBackgroundColor = ConsoleColor.Magenta;
        Assert.Equal(ConsoleColor.Magenta, cb.FocusedArrowBackgroundColor);

        cb.PopupBackground = ConsoleColor.DarkGray;
        Assert.Equal(ConsoleColor.DarkGray, cb.PopupBackground);

        cb.PopupBorderColor = ConsoleColor.DarkRed;
        Assert.Equal(ConsoleColor.DarkRed, cb.PopupBorderColor);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Render_FocusStateAndArrowFocus(bool isFocused, bool arrowFocused)
    {
        var cb = new ComboBox();
        cb.Items.Add("Test");
        cb.SelectedIndex = 0;
        cb.Measure(new Size(10, 1));
        cb.Arrange(new Rect(0, 0, 10, 1));

        if (isFocused) cb.Focus();

        if (arrowFocused)
        {
            // Shift to arrow focus
            cb.OnKeyDown(new KeyEventArgs { Key = ConsoleKey.Tab });
        }

        var buffer = new VirtualBuffer(10, 1);
        cb.Render(buffer, 0, 0);

        // Focus affects text and arrow colors based on arrowFocused state
        var pixelText = buffer.GetPixel(0, 0);
        var pixelArrow = buffer.GetPixel(9, 0);

        // Note: ComboBox text color depends on IsFocused && !_arrowFocused ? FocusedForeground : Foreground
        // and Background ?? ConsoleColor.Black
        var expectedTextFg = (cb.IsFocused && !arrowFocused) ? cb.FocusedForeground : cb.Foreground;
        var expectedTextBg = (cb.IsFocused && !arrowFocused) ? cb.FocusedTextBackgroundColor : (cb.Background ?? ConsoleColor.Black);

        var expectedArrowFg = (cb.IsFocused && arrowFocused) ? cb.FocusedArrowColor : cb.ArrowColor;
        var expectedArrowBg = (cb.IsFocused && arrowFocused) ? cb.FocusedArrowBackgroundColor : cb.ArrowBackgroundColor;

        Assert.Equal(expectedTextFg, pixelText.Foreground);
        Assert.Equal(expectedTextBg, pixelText.Background);
        Assert.Equal(expectedArrowFg, pixelArrow.Foreground);
        Assert.Equal(expectedArrowBg, pixelArrow.Background);
    }

    [Fact]
    public void Focus_OnGotFocus_ResetsArrowFocus()
    {
        var cb = new ComboBox();
        cb.Focus();

        cb.OnKeyDown(new KeyEventArgs { Key = ConsoleKey.Tab });
        // arrow is focused now

        cb.OnLostFocus();
        cb.OnGotFocus(); // arrow focus should be reset

        cb.Measure(new Size(10, 1));
        cb.Arrange(new Rect(0, 0, 10, 1));
        var buffer = new VirtualBuffer(10, 1);
        cb.Render(buffer, 0, 0);

        var pixelArrow = buffer.GetPixel(9, 0);
        Assert.Equal(cb.ArrowColor, pixelArrow.Foreground);
    }

    [Fact]
    public void MouseClick_NestedComboBoxes_OpensOnlyTargetAndSelectsClickedItem()
    {
        var first = new ComboBox { Width = 12 };
        first.Items.Add("First A");
        first.Items.Add("First B");

        var second = new ComboBox { Width = 12 };
        second.Items.Add("Second A");
        second.Items.Add("Second B");

        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.AddChild(first);
        controls.AddChild(new TextBlock { Text = "   " });
        controls.AddChild(second);

        var surface = new StackPanel();
        surface.AddChild(new TextBlock { Text = "Choose one:" });
        surface.AddChild(controls);
        surface.AddChild(new TextBlock { Text = "status area" });

        var host = new ControlTestHost(new Border { Child = surface }, 32, 10);

        host.Click(first, 4, 0);

        Assert.Equal(-1, first.SelectedIndex);
        var firstPopup = Assert.IsAssignableFrom<Border>(host.Window.GetVisualChild(1));
        var firstPopupList = Assert.IsType<ListBox>(firstPopup.Child);
        Assert.True(firstPopupList.IsFocused);

        host.Click(firstPopupList, 2, 1);

        Assert.Equal(1, first.SelectedIndex);
        Assert.Equal("First B", first.SelectedItem);
        Assert.Equal(1, host.Window.VisualChildrenCount);

        host.Click(second, 4, 0);
        var secondPopup = Assert.IsAssignableFrom<Border>(host.Window.GetVisualChild(1));
        var secondPopupList = Assert.IsType<ListBox>(secondPopup.Child);
        host.Click(secondPopupList, 2, 0);

        Assert.Equal(1, first.SelectedIndex);
        Assert.Equal(0, second.SelectedIndex);
        Assert.Equal("Second A", second.SelectedItem);
        Assert.Equal(1, host.Window.VisualChildrenCount);
    }

    [Theory]
    [InlineData(ConsoleKey.Spacebar)]
    [InlineData(ConsoleKey.Enter)]
    [InlineData(ConsoleKey.DownArrow)]
    [InlineData(ConsoleKey.UpArrow)]
    public void ToggleDropdown_OnKeyDown(ConsoleKey key)
    {
        var window = new TuiWindow();
        var cb = new ComboBox();
        cb.Items.Add("Item 1");
        window.Content = cb;

        window.Measure(new Size(80, 24));
        window.Arrange(new Rect(0, 0, 80, 24));

        // Should open dropdown
        cb.OnKeyDown(new KeyEventArgs { Key = key });
        Assert.Equal(2, window.VisualChildrenCount);

        // Should close dropdown
        cb.OnKeyDown(new KeyEventArgs { Key = key });
        Assert.Equal(1, window.VisualChildrenCount);
    }

    [Fact]
    public void KeyboardNavigation_TabAndShiftTab()
    {
        var cb = new ComboBox();
        cb.Focus();

        // Tab shifts to arrow
        var eTab = new KeyEventArgs { Key = ConsoleKey.Tab };
        cb.OnKeyDown(eTab);
        Assert.True(eTab.Handled);

        // Another Tab lets it pass through
        var eTab2 = new KeyEventArgs { Key = ConsoleKey.Tab };
        cb.OnKeyDown(eTab2);
        Assert.False(eTab2.Handled);

        // Shift+Tab shifts back to text
        var eShiftTab = new KeyEventArgs { Key = ConsoleKey.Tab, Modifiers = ConsoleModifiers.Shift };
        cb.OnKeyDown(eShiftTab);
        Assert.True(eShiftTab.Handled);

        // Another Shift+Tab lets it pass through
        var eShiftTab2 = new KeyEventArgs { Key = ConsoleKey.Tab, Modifiers = ConsoleModifiers.Shift };
        cb.OnKeyDown(eShiftTab2);
        Assert.False(eShiftTab2.Handled);
    }

    [Fact]
    public void Popup_KeyboardSelection_StaysOpenUntilEnterCommitsIt()
    {
        var window = new TuiWindow();
        var cb = new ComboBox();
        cb.Items.Add("Item 1");
        cb.Items.Add("Item 2");
        window.Content = cb;

        window.Measure(new Size(80, 24));
        window.Arrange(new Rect(0, 0, 80, 24));

        cb.OnKeyDown(new KeyEventArgs { Key = ConsoleKey.Enter });
        Assert.Equal(2, window.VisualChildrenCount); // Dropdown open

        var overlay = window.GetVisualChild(1) as Border;
        Assert.NotNull(overlay);
        var popupListBox = overlay.Child as ListBox;
        Assert.NotNull(popupListBox);
        Assert.True(popupListBox.IsFocused);

        // Moving the highlight (arrows, or any non-pointer selection change) keeps the list open.
        window.ProcessKey(new KeyEventArgs { Key = ConsoleKey.DownArrow });
        window.ProcessKey(new KeyEventArgs { Key = ConsoleKey.DownArrow });
        Assert.Equal(2, window.VisualChildrenCount);
        Assert.Equal(1, popupListBox.SelectedIndex);
        Assert.Equal(-1, cb.SelectedIndex);

        // Enter commits the highlighted item and closes the list.
        window.ProcessKey(new KeyEventArgs { Key = ConsoleKey.Enter });
        Assert.Equal(1, window.VisualChildrenCount);
        Assert.Equal(1, cb.SelectedIndex);
        Assert.True(cb.IsFocused);
    }

    [Fact]
    public void Popup_Escape_DismissesWithoutChangingTheSelection()
    {
        var window = new TuiWindow();
        var cb = new ComboBox();
        cb.Items.Add("Item 1");
        cb.Items.Add("Item 2");
        cb.SelectedIndex = 0;
        window.Content = cb;

        window.Measure(new Size(80, 24));
        window.Arrange(new Rect(0, 0, 80, 24));

        cb.OnKeyDown(new KeyEventArgs { Key = ConsoleKey.Enter });
        window.ProcessKey(new KeyEventArgs { Key = ConsoleKey.DownArrow });
        window.ProcessKey(new KeyEventArgs { Key = ConsoleKey.Escape });

        Assert.Equal(1, window.VisualChildrenCount);
        Assert.Equal(0, cb.SelectedIndex);
        Assert.True(cb.IsFocused);
    }

    [Fact]
    public void OpenDropdown_WithNoItems()
    {
        var window = new TuiWindow();
        var cb = new ComboBox();
        window.Content = cb;

        window.Measure(new Size(80, 24));
        window.Arrange(new Rect(0, 0, 80, 24));

        // Open dropdown
        cb.OnKeyDown(new KeyEventArgs { Key = ConsoleKey.Enter });
        Assert.Equal(2, window.VisualChildrenCount);

        var overlay = window.GetVisualChild(1) as Border;
        Assert.NotNull(overlay);
        var popupListBox = overlay.Child as ListBox;
        Assert.NotNull(popupListBox);

        // ComboBox takes up the whole window height because it's the root content.
        // `MeasureOverride` returns (15, 1), but `Arrange` on TuiWindow expands to fill available size (80, 24).
        // `absY` = RenderSize.Y + RenderSize.Height = 0 + 24 = 24.
        // `spaceBelow` = 24 - 24 = 0. MaxContentHeight = 0.
        // Therefore, Height is 0.
        Assert.Equal(0, popupListBox.Height);
    }

    [Fact]
    public void OpenDropdown_CalculatesAvailableHeight()
    {
        var window = new TuiWindow();
        var cb = new ComboBox();
        for (int i = 0; i < 20; i++) cb.Items.Add($"Item {i}");

        // Place ComboBox near the bottom of the window
        var canvas = new Canvas();
        Canvas.SetTop(cb, 22);
        canvas.AddChild(cb);
        window.Content = canvas;

        window.Measure(new Size(80, 24));
        window.Arrange(new Rect(0, 0, 80, 24));

        // Open dropdown
        cb.OnKeyDown(new KeyEventArgs { Key = ConsoleKey.Enter });

        var overlay = window.GetVisualChild(1) as Border;
        Assert.NotNull(overlay);

        // Height + 2 for border -> overlay height = 2
        Assert.Equal(2, overlay.Height);
    }

    [Fact]
    public void OpenDropdown_PropagatesItemTemplate_ToPopupListBox()
    {
        var window = new TuiWindow();
        var cb = new ComboBox();
        cb.Items.Add(new { Name = "Item 1" });
        cb.Items.Add(new { Name = "Item 2" });

        var template = new DataTemplate(() => new TextBlock());
        cb.ItemTemplate = template;

        window.Content = cb;
        window.Measure(new Size(80, 24));
        window.Arrange(new Rect(0, 0, 80, 24));

        // Open dropdown
        var method = typeof(ComboBox).GetMethod("OpenDropdown", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(method);
        method.Invoke(cb, new object[] { window });

        var field = typeof(ComboBox).GetField("_popupListBox", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(field);
        var popupListBox = (ListBox)field.GetValue(cb)!;

        Assert.Equal(template, popupListBox.ItemTemplate);
    }

    [Fact]
    public void SelectionMode_StaysSingle_BecauseAComboBoxShowsOneItem()
    {
        var cb = new ComboBox();
        cb.Items.Add("A");
        cb.Items.Add("B");
        cb.Items.Add("C");

        cb.SelectionMode = SelectionMode.Extended;

        Assert.Equal(SelectionMode.Single, cb.SelectionMode);

        cb.SelectSingle(0);
        cb.ToggleSelection(2);
        Assert.Equal(new[] { 2 }, cb.SelectedIndices);
    }
}
