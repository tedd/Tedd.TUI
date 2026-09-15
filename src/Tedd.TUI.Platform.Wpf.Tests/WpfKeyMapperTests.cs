using System.Windows.Input;

namespace Tedd.TUI.Platform.Wpf.Tests;

/// <summary>Pure key translation tables; no WPF element or dispatcher involved.</summary>
public class WpfKeyMapperTests
{
    [Theory]
    [InlineData(Key.A, ConsoleKey.A)]
    [InlineData(Key.M, ConsoleKey.M)]
    [InlineData(Key.Z, ConsoleKey.Z)]
    [InlineData(Key.D0, ConsoleKey.D0)]
    [InlineData(Key.D5, ConsoleKey.D5)]
    [InlineData(Key.D9, ConsoleKey.D9)]
    [InlineData(Key.NumPad0, ConsoleKey.NumPad0)]
    [InlineData(Key.NumPad7, ConsoleKey.NumPad7)]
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
        Assert.Equal(expected, WpfKeyMapper.Map(key));
    }

    [Theory]
    [InlineData(Key.None)]
    [InlineData(Key.LeftShift)]
    [InlineData(Key.RightShift)]
    [InlineData(Key.LeftCtrl)]
    [InlineData(Key.LeftAlt)]
    [InlineData(Key.LWin)]
    [InlineData(Key.System)]
    [InlineData(Key.CapsLock)]
    [InlineData(Key.NumLock)]
    [InlineData(Key.Scroll)]
    [InlineData(Key.PrintScreen)]
    [InlineData(Key.Pause)]
    [InlineData(Key.Apps)]
    [InlineData(Key.OemComma)]
    [InlineData(Key.OemPeriod)]
    [InlineData(Key.OemMinus)]
    [InlineData(Key.OemPlus)]
    [InlineData(Key.Oem1)]
    [InlineData(Key.OemQuestion)]
    [InlineData(Key.Multiply)]
    [InlineData(Key.Add)]
    [InlineData(Key.Subtract)]
    [InlineData(Key.Decimal)]
    [InlineData(Key.Divide)]
    [InlineData(Key.BrowserBack)]
    [InlineData(Key.VolumeUp)]
    [InlineData(Key.DeadCharProcessed)]
    public void Map_ReturnsNullForKeysDeliveredThroughTextInputOrNotAtAll(Key key)
    {
        Assert.Null(WpfKeyMapper.Map(key));
    }

    [Fact]
    public void Map_CoversEveryLetterInOrder()
    {
        for (var key = Key.A; key <= Key.Z; key++)
        {
            var expected = ConsoleKey.A + (key - Key.A);
            Assert.Equal(expected, WpfKeyMapper.Map(key));
            Assert.Equal(expected, WpfKeyMapper.MapChar((char)('a' + (key - Key.A))));
            Assert.Equal(expected, WpfKeyMapper.MapChar((char)('A' + (key - Key.A))));
        }
    }

    [Fact]
    public void Map_CoversEveryDigitOnBothKeyRows()
    {
        for (int digit = 0; digit <= 9; digit++)
        {
            var expected = ConsoleKey.D0 + digit;
            Assert.Equal(expected, WpfKeyMapper.Map(Key.D0 + digit));
            Assert.Equal(expected, WpfKeyMapper.MapChar((char)('0' + digit)));
            Assert.Equal(ConsoleKey.NumPad0 + digit, WpfKeyMapper.Map(Key.NumPad0 + digit));
        }
    }

    [Fact]
    public void Map_CoversAll24FunctionKeys_AndTheyAreControlKeys()
    {
        for (int i = 0; i < 24; i++)
        {
            var key = Key.F1 + i;
            Assert.Equal(ConsoleKey.F1 + i, WpfKeyMapper.Map(key));
            Assert.True(WpfKeyMapper.IsControlKey(key), $"{key} must be handled in KeyDown");
        }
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
    [InlineData(Key.F24)]
    public void IsControlKey_IsTrueForNavigationEditingAndFunctionKeys(Key key)
    {
        Assert.True(WpfKeyMapper.IsControlKey(key));
        Assert.NotNull(WpfKeyMapper.Map(key)); // every control key has a ConsoleKey to deliver
    }

    [Theory]
    [InlineData(Key.A)]
    [InlineData(Key.Z)]
    [InlineData(Key.D1)]
    [InlineData(Key.NumPad1)]
    [InlineData(Key.Space)]
    [InlineData(Key.OemComma)]
    [InlineData(Key.LeftShift)]
    [InlineData(Key.LeftCtrl)]
    [InlineData(Key.None)]
    [InlineData(Key.System)]
    public void IsControlKey_IsFalseForPrintableAndModifierKeys(Key key)
    {
        Assert.False(WpfKeyMapper.IsControlKey(key));
    }

    [Theory]
    [InlineData(ModifierKeys.None, (ConsoleModifiers)0)]
    [InlineData(ModifierKeys.Control, ConsoleModifiers.Control)]
    [InlineData(ModifierKeys.Shift, ConsoleModifiers.Shift)]
    [InlineData(ModifierKeys.Alt, ConsoleModifiers.Alt)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift, ConsoleModifiers.Control | ConsoleModifiers.Shift)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Alt, ConsoleModifiers.Control | ConsoleModifiers.Alt)]
    [InlineData(ModifierKeys.Shift | ModifierKeys.Alt, ConsoleModifiers.Shift | ConsoleModifiers.Alt)]
    [InlineData(ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt, ConsoleModifiers.Control | ConsoleModifiers.Shift | ConsoleModifiers.Alt)]
    [InlineData(ModifierKeys.Windows, (ConsoleModifiers)0)]
    [InlineData(ModifierKeys.Windows | ModifierKeys.Control, ConsoleModifiers.Control)]
    public void MapModifiers_TranslatesControlShiftAlt_AndDropsWindows(ModifierKeys modifiers, ConsoleModifiers expected)
    {
        Assert.Equal(expected, WpfKeyMapper.MapModifiers(modifiers));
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
    [InlineData('+', ConsoleKey.Packet)]
    [InlineData('é', ConsoleKey.Packet)]
    [InlineData('日', ConsoleKey.Packet)]
    [InlineData('\t', ConsoleKey.Packet)]
    public void MapChar_MapsAlphanumericsAndSpace_EverythingElseIsPacket(char c, ConsoleKey expected)
    {
        Assert.Equal(expected, WpfKeyMapper.MapChar(c));
    }
}
