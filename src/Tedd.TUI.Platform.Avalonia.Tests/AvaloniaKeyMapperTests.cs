using Avalonia.Input;

namespace Tedd.TUI.Platform.Avalonia.Tests;

public class AvaloniaKeyMapperTests
{
    [Theory]
    [InlineData(Key.A, ConsoleKey.A)]
    [InlineData(Key.M, ConsoleKey.M)]
    [InlineData(Key.Z, ConsoleKey.Z)]
    [InlineData(Key.D0, ConsoleKey.D0)]
    [InlineData(Key.D7, ConsoleKey.D7)]
    [InlineData(Key.D9, ConsoleKey.D9)]
    [InlineData(Key.NumPad0, ConsoleKey.NumPad0)]
    [InlineData(Key.NumPad5, ConsoleKey.NumPad5)]
    [InlineData(Key.NumPad9, ConsoleKey.NumPad9)]
    [InlineData(Key.F1, ConsoleKey.F1)]
    [InlineData(Key.F12, ConsoleKey.F12)]
    [InlineData(Key.F24, ConsoleKey.F24)]
    [InlineData(Key.Enter, ConsoleKey.Enter)]
    [InlineData(Key.Escape, ConsoleKey.Escape)]
    [InlineData(Key.Tab, ConsoleKey.Tab)]
    [InlineData(Key.Back, ConsoleKey.Backspace)]
    [InlineData(Key.Delete, ConsoleKey.Delete)]
    [InlineData(Key.Insert, ConsoleKey.Insert)]
    [InlineData(Key.Home, ConsoleKey.Home)]
    [InlineData(Key.End, ConsoleKey.End)]
    [InlineData(Key.PageUp, ConsoleKey.PageUp)]
    [InlineData(Key.PageDown, ConsoleKey.PageDown)]
    [InlineData(Key.Left, ConsoleKey.LeftArrow)]
    [InlineData(Key.Right, ConsoleKey.RightArrow)]
    [InlineData(Key.Up, ConsoleKey.UpArrow)]
    [InlineData(Key.Down, ConsoleKey.DownArrow)]
    [InlineData(Key.Space, ConsoleKey.Spacebar)]
    public void Map_TranslatesKnownKeys(Key key, ConsoleKey expected)
    {
        Assert.Equal(expected, AvaloniaKeyMapper.Map(key));
    }

    [Theory]
    [InlineData(Key.None)]
    [InlineData(Key.LeftShift)]
    [InlineData(Key.RightCtrl)]
    [InlineData(Key.LeftAlt)]
    [InlineData(Key.LWin)]
    [InlineData(Key.CapsLock)]
    [InlineData(Key.NumLock)]
    [InlineData(Key.OemComma)]
    [InlineData(Key.OemPlus)]
    [InlineData(Key.Multiply)]
    public void Map_ReturnsNull_ForModifiersAndKeysDeliveredAsText(Key key)
    {
        Assert.Null(AvaloniaKeyMapper.Map(key));
    }

    [Theory]
    [InlineData(Key.Enter)]
    [InlineData(Key.Escape)]
    [InlineData(Key.Tab)]
    [InlineData(Key.Back)]
    [InlineData(Key.Delete)]
    [InlineData(Key.Insert)]
    [InlineData(Key.Home)]
    [InlineData(Key.End)]
    [InlineData(Key.PageUp)]
    [InlineData(Key.PageDown)]
    [InlineData(Key.Left)]
    [InlineData(Key.Right)]
    [InlineData(Key.Up)]
    [InlineData(Key.Down)]
    [InlineData(Key.F1)]
    [InlineData(Key.F10)]
    [InlineData(Key.F24)]
    public void IsControlKey_IsTrue_ForKeysThatProduceNoTextInput(Key key)
    {
        Assert.True(AvaloniaKeyMapper.IsControlKey(key));
    }

    [Theory]
    [InlineData(Key.A)]
    [InlineData(Key.Z)]
    [InlineData(Key.D5)]
    [InlineData(Key.NumPad3)]
    [InlineData(Key.Space)]
    [InlineData(Key.LeftShift)]
    [InlineData(Key.OemComma)]
    [InlineData(Key.Multiply)]
    [InlineData(Key.None)]
    public void IsControlKey_IsFalse_ForPrintableKeysAndModifiers(Key key)
    {
        Assert.False(AvaloniaKeyMapper.IsControlKey(key));
    }

    [Fact]
    public void EveryControlKey_HasAMapping()
    {
        foreach (Key key in Enum.GetValues<Key>())
        {
            if (AvaloniaKeyMapper.IsControlKey(key))
                Assert.True(AvaloniaKeyMapper.Map(key).HasValue, $"{key} is a control key but has no ConsoleKey mapping");
        }
    }

    [Theory]
    [InlineData(KeyModifiers.None, ConsoleModifiers.None)]
    [InlineData(KeyModifiers.Control, ConsoleModifiers.Control)]
    [InlineData(KeyModifiers.Shift, ConsoleModifiers.Shift)]
    [InlineData(KeyModifiers.Alt, ConsoleModifiers.Alt)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Shift, ConsoleModifiers.Control | ConsoleModifiers.Shift)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Alt, ConsoleModifiers.Control | ConsoleModifiers.Alt)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift, ConsoleModifiers.Control | ConsoleModifiers.Alt | ConsoleModifiers.Shift)]
    [InlineData(KeyModifiers.Meta, ConsoleModifiers.None)]
    [InlineData(KeyModifiers.Meta | KeyModifiers.Control, ConsoleModifiers.Control)]
    public void MapModifiers_TranslatesControlShiftAlt_AndDropsMeta(KeyModifiers modifiers, ConsoleModifiers expected)
    {
        Assert.Equal(expected, AvaloniaKeyMapper.MapModifiers(modifiers));
    }

    [Theory]
    [InlineData('a', ConsoleKey.A)]
    [InlineData('z', ConsoleKey.Z)]
    [InlineData('A', ConsoleKey.A)]
    [InlineData('Q', ConsoleKey.Q)]
    [InlineData('0', ConsoleKey.D0)]
    [InlineData('9', ConsoleKey.D9)]
    [InlineData(' ', ConsoleKey.Spacebar)]
    [InlineData('!', ConsoleKey.Packet)]
    [InlineData('_', ConsoleKey.Packet)]
    [InlineData('é', ConsoleKey.Packet)]
    [InlineData('\t', ConsoleKey.Packet)]
    public void MapChar_MapsLettersDigitsAndSpace_AndPacketsEverythingElse(char c, ConsoleKey expected)
    {
        Assert.Equal(expected, AvaloniaKeyMapper.MapChar(c));
    }

    [Fact]
    public void Map_And_MapChar_AgreeOnLettersAndDigits()
    {
        for (char c = 'a'; c <= 'z'; c++)
            Assert.Equal(AvaloniaKeyMapper.MapChar(c), AvaloniaKeyMapper.Map(Key.A + (c - 'a')));
        for (char c = '0'; c <= '9'; c++)
            Assert.Equal(AvaloniaKeyMapper.MapChar(c), AvaloniaKeyMapper.Map(Key.D0 + (c - '0')));
    }
}
