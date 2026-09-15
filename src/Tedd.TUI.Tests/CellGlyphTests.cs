namespace Tedd.TUI.Tests;

/// <summary>
/// The character classes every surface painter relies on to keep glyphs on the cell grid:
/// which characters are controls (drawn as blanks), which a terminal prints exactly one
/// column wide, and which a monospace font can lay out as a single run.
/// </summary>
public class CellGlyphTests
{
    [Theory]
    [InlineData(0x00)] [InlineData(0x09)] [InlineData(0x0A)] [InlineData(0x0D)] [InlineData(0x1B)]
    [InlineData(0x7F)] [InlineData(0x80)] [InlineData(0x85)] [InlineData(0x9B)] [InlineData(0x9F)]
    public void ControlCharacters_AreDrawnAsBlanks(int code)
    {
        char c = (char)code;

        Assert.True(CellGlyph.IsControl(c));
        Assert.Equal(' ', CellGlyph.ToPrintable(c));
        Assert.False(CellGlyph.IsSingleColumn(c));
        Assert.False(CellGlyph.IsAsciiPrintable(c));
    }

    [Theory]
    [InlineData(0x20)] [InlineData(0x41)] [InlineData(0x7E)] [InlineData(0xE9)] [InlineData(0xDF)]
    [InlineData(0x3A9)] [InlineData(0x416)]
    [InlineData(0x2500)] [InlineData(0x2502)] [InlineData(0x250C)] [InlineData(0x2591)] [InlineData(0x2588)]
    [InlineData(0x25B2)] [InlineData(0x25BC)] [InlineData(0x25C4)] [InlineData(0x25BA)]
    [InlineData(0x2192)] [InlineData(0x2026)] [InlineData(0x20AC)] [InlineData(0x2264)]
    [InlineData(0x2800)] [InlineData(0x280B)] [InlineData(0x28FF)] // braille, used by ActivityIndicator
    public void NarrowCharacters_PrintOneColumnWide(int code)
    {
        char c = (char)code;

        Assert.False(CellGlyph.IsControl(c));
        Assert.Equal(c, CellGlyph.ToPrintable(c));
        Assert.True(CellGlyph.IsSingleColumn(c));
    }

    [Theory]
    [InlineData(0x65E5)] // CJK ideograph
    [InlineData(0xD55C)] // Hangul syllable
    [InlineData(0x30A2)] // Katakana
    [InlineData(0xFF21)] // fullwidth Latin capital A
    [InlineData(0x0301)] // combining acute accent
    [InlineData(0x0483)] // Cyrillic combining titlo
    [InlineData(0x200B)] // zero-width space
    [InlineData(0x200D)] // zero-width joiner
    [InlineData(0x00AD)] // soft hyphen
    [InlineData(0xFE0F)] // variation selector-16
    [InlineData(0xD83D)] // high surrogate of an emoji
    [InlineData(0xDE00)] // low surrogate of an emoji
    [InlineData(0x26A1)] // a symbol terminals print with emoji width
    public void WideZeroWidthAndSurrogateCharacters_AreNotOneColumn(int code)
    {
        Assert.False(CellGlyph.IsSingleColumn((char)code));
    }

    [Fact]
    public void OnlyPrintableAscii_CanBeLaidOutAsOneRun()
    {
        for (int code = 0; code < 0x80; code++)
            Assert.Equal(code >= 0x20 && code < 0x7F, CellGlyph.IsAsciiPrintable((char)code));

        Assert.False(CellGlyph.IsAsciiPrintable('\u2500'));
        Assert.False(CellGlyph.IsAsciiPrintable('\u00e9'));
        Assert.False(CellGlyph.IsAsciiPrintable('\u65e5'));
    }
}
