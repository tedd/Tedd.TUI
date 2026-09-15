using Windows.System;

namespace Tedd.TUI.Platform.WinUI.Tests;

/// <summary>
/// <see cref="WinUIKeyMapper"/> is pure and only depends on the <see cref="VirtualKey"/> enum,
/// so it is fully testable without the WinUI XAML runtime. <c>GetCurrentModifiers</c> is the one
/// exception: it reads live keyboard state through <c>InputKeyboardSource</c>, which needs a
/// thread that owns input (a XAML window), so it is not covered here.
/// </summary>
public class WinUIKeyMapperTests
{
    // ------------------------------------------------------------ Map: dense ranges

    public static TheoryData<VirtualKey, ConsoleKey> LetterKeys()
    {
        var data = new TheoryData<VirtualKey, ConsoleKey>();
        for (int i = 0; i < 26; i++)
            data.Add(VirtualKey.A + i, ConsoleKey.A + i);
        return data;
    }

    public static TheoryData<VirtualKey, ConsoleKey> DigitKeys()
    {
        var data = new TheoryData<VirtualKey, ConsoleKey>();
        for (int i = 0; i < 10; i++)
            data.Add(VirtualKey.Number0 + i, ConsoleKey.D0 + i);
        return data;
    }

    public static TheoryData<VirtualKey, ConsoleKey> NumPadKeys()
    {
        var data = new TheoryData<VirtualKey, ConsoleKey>();
        for (int i = 0; i < 10; i++)
            data.Add(VirtualKey.NumberPad0 + i, ConsoleKey.NumPad0 + i);
        return data;
    }

    public static TheoryData<VirtualKey, ConsoleKey> FunctionKeys()
    {
        var data = new TheoryData<VirtualKey, ConsoleKey>();
        for (int i = 0; i < 24; i++)
            data.Add(VirtualKey.F1 + i, ConsoleKey.F1 + i);
        return data;
    }

    [Theory]
    [MemberData(nameof(LetterKeys))]
    public void Map_TranslatesEveryLetter(VirtualKey key, ConsoleKey expected)
        => Assert.Equal(expected, WinUIKeyMapper.Map(key));

    [Theory]
    [MemberData(nameof(DigitKeys))]
    public void Map_TranslatesEveryTopRowDigit(VirtualKey key, ConsoleKey expected)
        => Assert.Equal(expected, WinUIKeyMapper.Map(key));

    [Theory]
    [MemberData(nameof(NumPadKeys))]
    public void Map_TranslatesEveryNumPadDigit(VirtualKey key, ConsoleKey expected)
        => Assert.Equal(expected, WinUIKeyMapper.Map(key));

    [Theory]
    [MemberData(nameof(FunctionKeys))]
    public void Map_TranslatesF1ThroughF24(VirtualKey key, ConsoleKey expected)
        => Assert.Equal(expected, WinUIKeyMapper.Map(key));

    // ------------------------------------------------------------ Map: navigation / editing

    [Theory]
    [InlineData(VirtualKey.Enter, ConsoleKey.Enter)]
    [InlineData(VirtualKey.Escape, ConsoleKey.Escape)]
    [InlineData(VirtualKey.Tab, ConsoleKey.Tab)]
    [InlineData(VirtualKey.Back, ConsoleKey.Backspace)]
    [InlineData(VirtualKey.Delete, ConsoleKey.Delete)]
    [InlineData(VirtualKey.Insert, ConsoleKey.Insert)]
    [InlineData(VirtualKey.Home, ConsoleKey.Home)]
    [InlineData(VirtualKey.End, ConsoleKey.End)]
    [InlineData(VirtualKey.PageUp, ConsoleKey.PageUp)]
    [InlineData(VirtualKey.PageDown, ConsoleKey.PageDown)]
    [InlineData(VirtualKey.Left, ConsoleKey.LeftArrow)]
    [InlineData(VirtualKey.Right, ConsoleKey.RightArrow)]
    [InlineData(VirtualKey.Up, ConsoleKey.UpArrow)]
    [InlineData(VirtualKey.Down, ConsoleKey.DownArrow)]
    [InlineData(VirtualKey.Space, ConsoleKey.Spacebar)]
    public void Map_TranslatesNavigationAndEditingKeys(VirtualKey key, ConsoleKey expected)
        => Assert.Equal(expected, WinUIKeyMapper.Map(key));

    [Theory]
    [InlineData(VirtualKey.None)]
    [InlineData(VirtualKey.Cancel)]
    [InlineData(VirtualKey.Shift)]
    [InlineData(VirtualKey.Control)]
    [InlineData(VirtualKey.Menu)]
    [InlineData(VirtualKey.Pause)]
    [InlineData(VirtualKey.CapitalLock)]
    [InlineData(VirtualKey.Clear)]
    [InlineData(VirtualKey.Select)]
    [InlineData(VirtualKey.Print)]
    [InlineData(VirtualKey.Execute)]
    [InlineData(VirtualKey.Snapshot)]
    [InlineData(VirtualKey.Help)]
    [InlineData(VirtualKey.LeftWindows)]
    [InlineData(VirtualKey.RightWindows)]
    [InlineData(VirtualKey.Application)]
    [InlineData(VirtualKey.Sleep)]
    [InlineData(VirtualKey.Multiply)]
    [InlineData(VirtualKey.Add)]
    [InlineData(VirtualKey.Separator)]
    [InlineData(VirtualKey.Subtract)]
    [InlineData(VirtualKey.Decimal)]
    [InlineData(VirtualKey.Divide)]
    [InlineData(VirtualKey.NumberKeyLock)]
    [InlineData(VirtualKey.Scroll)]
    [InlineData(VirtualKey.LeftShift)]
    [InlineData(VirtualKey.RightShift)]
    [InlineData(VirtualKey.LeftControl)]
    [InlineData(VirtualKey.RightControl)]
    [InlineData(VirtualKey.LeftMenu)]
    [InlineData(VirtualKey.RightMenu)]
    [InlineData(VirtualKey.GoBack)]
    [InlineData(VirtualKey.GoForward)]
    [InlineData(VirtualKey.Refresh)]
    [InlineData(VirtualKey.Stop)]
    [InlineData(VirtualKey.Search)]
    [InlineData(VirtualKey.Favorites)]
    [InlineData(VirtualKey.GoHome)]
    [InlineData(VirtualKey.LeftButton)]
    [InlineData(VirtualKey.RightButton)]
    [InlineData(VirtualKey.MiddleButton)]
    [InlineData(VirtualKey.GamepadA)]
    public void Map_ReturnsNullForKeysWithNoConsoleEquivalent(VirtualKey key)
        => Assert.Null(WinUIKeyMapper.Map(key));

    /// <summary>
    /// Exhaustive sweep over the whole <see cref="VirtualKey"/> enum: the mapped set must be
    /// exactly letters, digits, numpad digits, F1..F24 and the documented navigation/editing keys.
    /// A new mapping (or a lost one) shows up here without anyone having to add a row.
    /// </summary>
    [Fact]
    public void Map_IsNonNullExactlyForTheDocumentedKeySet()
    {
        var expected = new HashSet<VirtualKey>
        {
            VirtualKey.Enter, VirtualKey.Escape, VirtualKey.Tab, VirtualKey.Back, VirtualKey.Delete,
            VirtualKey.Insert, VirtualKey.Home, VirtualKey.End, VirtualKey.PageUp, VirtualKey.PageDown,
            VirtualKey.Left, VirtualKey.Right, VirtualKey.Up, VirtualKey.Down, VirtualKey.Space
        };
        for (int i = 0; i < 26; i++) expected.Add(VirtualKey.A + i);
        for (int i = 0; i < 10; i++) expected.Add(VirtualKey.Number0 + i);
        for (int i = 0; i < 10; i++) expected.Add(VirtualKey.NumberPad0 + i);
        for (int i = 0; i < 24; i++) expected.Add(VirtualKey.F1 + i);

        foreach (var key in Enum.GetValues<VirtualKey>().Distinct())
        {
            var mapped = WinUIKeyMapper.Map(key);
            Assert.True(expected.Contains(key) == (mapped != null),
                $"{key} mapped to {(mapped.HasValue ? mapped.Value.ToString() : "null")}, expected {(expected.Contains(key) ? "a key" : "null")}");
        }
    }

    /// <summary>
    /// <c>Map</c> relies on VirtualKey letter/digit/numpad/function values matching the VK_*
    /// codes that <see cref="ConsoleKey"/> mirrors. Pin that assumption.
    /// </summary>
    [Theory]
    [InlineData(VirtualKey.A, ConsoleKey.A)]
    [InlineData(VirtualKey.Z, ConsoleKey.Z)]
    [InlineData(VirtualKey.Number0, ConsoleKey.D0)]
    [InlineData(VirtualKey.Number9, ConsoleKey.D9)]
    [InlineData(VirtualKey.NumberPad0, ConsoleKey.NumPad0)]
    [InlineData(VirtualKey.NumberPad9, ConsoleKey.NumPad9)]
    [InlineData(VirtualKey.F1, ConsoleKey.F1)]
    [InlineData(VirtualKey.F24, ConsoleKey.F24)]
    public void VirtualKeyAndConsoleKeyShareVkCodesForRangeArithmetic(VirtualKey key, ConsoleKey console)
        => Assert.Equal((int)console, (int)key);

    // ------------------------------------------------------------ IsControlKey

    [Theory]
    [InlineData(VirtualKey.Enter)]
    [InlineData(VirtualKey.Escape)]
    [InlineData(VirtualKey.Tab)]
    [InlineData(VirtualKey.Back)]
    [InlineData(VirtualKey.Delete)]
    [InlineData(VirtualKey.Insert)]
    [InlineData(VirtualKey.Home)]
    [InlineData(VirtualKey.End)]
    [InlineData(VirtualKey.PageUp)]
    [InlineData(VirtualKey.PageDown)]
    [InlineData(VirtualKey.Left)]
    [InlineData(VirtualKey.Right)]
    [InlineData(VirtualKey.Up)]
    [InlineData(VirtualKey.Down)]
    [InlineData(VirtualKey.F1)]
    [InlineData(VirtualKey.F12)]
    [InlineData(VirtualKey.F24)]
    public void IsControlKey_TrueForKeysThatProduceNoCharacterReceived(VirtualKey key)
        => Assert.True(WinUIKeyMapper.IsControlKey(key));

    [Theory]
    [InlineData(VirtualKey.A)]
    [InlineData(VirtualKey.Z)]
    [InlineData(VirtualKey.Number0)]
    [InlineData(VirtualKey.Number5)]
    [InlineData(VirtualKey.NumberPad7)]
    [InlineData(VirtualKey.Space)]
    [InlineData(VirtualKey.Shift)]
    [InlineData(VirtualKey.Control)]
    [InlineData(VirtualKey.Menu)]
    [InlineData(VirtualKey.Decimal)]
    [InlineData(VirtualKey.None)]
    public void IsControlKey_FalseForPrintableAndModifierKeys(VirtualKey key)
        => Assert.False(WinUIKeyMapper.IsControlKey(key));

    /// <summary>
    /// Host contract: <c>TuiHostControl.OnKeyDown</c> forwards every control key through
    /// <c>Map</c>, so a control key that maps to null would be silently swallowed.
    /// </summary>
    [Fact]
    public void EveryControlKeyHasAMapping()
    {
        foreach (var key in Enum.GetValues<VirtualKey>().Distinct())
        {
            if (WinUIKeyMapper.IsControlKey(key))
                Assert.True(WinUIKeyMapper.Map(key).HasValue, $"{key} is a control key but Map returned null");
        }
    }

    [Fact]
    public void IsControlKey_MatchesExactlyFunctionKeysPlusNavigationAndEditing()
    {
        var expected = new HashSet<VirtualKey>
        {
            VirtualKey.Enter, VirtualKey.Escape, VirtualKey.Tab, VirtualKey.Back, VirtualKey.Delete,
            VirtualKey.Insert, VirtualKey.Home, VirtualKey.End, VirtualKey.PageUp, VirtualKey.PageDown,
            VirtualKey.Left, VirtualKey.Right, VirtualKey.Up, VirtualKey.Down
        };
        for (int i = 0; i < 24; i++) expected.Add(VirtualKey.F1 + i);

        foreach (var key in Enum.GetValues<VirtualKey>().Distinct())
            Assert.True(expected.Contains(key) == WinUIKeyMapper.IsControlKey(key), $"IsControlKey({key}) unexpected");
    }

    // ------------------------------------------------------------ MapChar

    [Theory]
    [InlineData('a', ConsoleKey.A)]
    [InlineData('m', ConsoleKey.M)]
    [InlineData('z', ConsoleKey.Z)]
    [InlineData('A', ConsoleKey.A)]
    [InlineData('Q', ConsoleKey.Q)]
    [InlineData('Z', ConsoleKey.Z)]
    [InlineData('0', ConsoleKey.D0)]
    [InlineData('5', ConsoleKey.D5)]
    [InlineData('9', ConsoleKey.D9)]
    [InlineData(' ', ConsoleKey.Spacebar)]
    public void MapChar_TranslatesLettersDigitsAndSpace(char c, ConsoleKey expected)
        => Assert.Equal(expected, WinUIKeyMapper.MapChar(c));

    [Theory]
    [InlineData('!')]
    [InlineData('/')]
    [InlineData(';')]
    [InlineData('=')]
    [InlineData('~')]
    [InlineData('æ')] // ae ligature: non-ASCII letters have no ConsoleKey
    [InlineData('\t')]     // control characters never reach MapChar in the host, but stay Packet
    public void MapChar_UsesPacketForEverythingElse(char c)
        => Assert.Equal(ConsoleKey.Packet, WinUIKeyMapper.MapChar(c));

    /// <summary>Uppercase and lowercase letters must land on the same key; the char carries the case.</summary>
    [Fact]
    public void MapChar_IsCaseInsensitiveForLetters()
    {
        for (char c = 'a'; c <= 'z'; c++)
            Assert.Equal(WinUIKeyMapper.MapChar(c), WinUIKeyMapper.MapChar(char.ToUpperInvariant(c)));
    }

    [Fact(Skip = "GetCurrentModifiers reads live keyboard state via Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread, which requires a thread that owns WinUI input (a XAML window); a plain xunit process has none.")]
    public void GetCurrentModifiers_RequiresAnInputThread()
    {
    }
}
