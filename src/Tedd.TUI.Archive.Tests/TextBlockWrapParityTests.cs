using System.Text;
using Tedd.TUI.Archive.Controls;
using Tedd.TUI.Archive.Tests.TestInfrastructure;

namespace Tedd.TUI.Archive.Tests;

/// <summary>
/// <see cref="TextBlockLegacy.WrapSingleLine"/> (StringBuilder) versus the live
/// <see cref="TextBlock.WrapSingleLine"/> (stackalloc / ArrayPool span). Both run over the same
/// corpus and must produce identical line lists; the archived output is the expected value.
/// </summary>
public class TextBlockWrapParityTests
{
    private const char NoBreakSpace = (char)0x00A0;
    private const char CombiningAcute = (char)0x0301;
    private const char CombiningRing = (char)0x030A;

    private static readonly string[] HandPicked =
    {
        "",
        " ",
        "   ",
        "a",
        "a b",
        "hello world",
        "  leading spaces",
        "trailing spaces  ",
        "  both sides  ",
        "multiple   spaces    between   words",
        "supercalifragilisticexpialidocious",
        "a supercalifragilisticexpialidocious b",
        "tab\tseparated\twords stay one word",
        "unicode: æøå ÆØÅ ß ñ 日本語 中文 한국어 words",
        "emoji 😀😃😄 surrogate pairs 👨‍👩‍👧 zwj",
        "combining e" + CombiningAcute + " marks a" + CombiningRing + " ring",
        new string('x', 500),
        string.Join(' ', Enumerable.Repeat("word", 200)),
        "x" + new string(' ', 130) + "y",
        "punctuation, and; other: chars! (parens) [brackets] {braces}",
        "line\nbreak inside is not a separator here",
        string.Join(NoBreakSpace, "", "nbsp", "is", "not", "a", "space"),
        "ends with space ",
        " starts with space",
        "1 22 333 4444 55555 666666 7777777 88888888 999999999 0000000000",
    };

    private static IEnumerable<int> Widths()
    {
        for (int w = 1; w <= 120; w++) yield return w;
        // Above 2048 the live implementation switches from stackalloc to ArrayPool.
        yield return 2047;
        yield return 2048;
        yield return 2049;
        yield return 4096;
    }

    [Fact]
    public void HandPickedTexts_WrapIdentically_AtEveryWidth()
    {
        var mismatches = new List<string>();
        int comparisons = 0;

        foreach (var text in HandPicked)
            foreach (var width in Widths())
                Compare(text, width, mismatches, ref comparisons);

        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void SeededRandomTexts_WrapIdentically()
    {
        var rng = new Random(0x5EED7E47);
        int[] widths = { 1, 2, 3, 5, 8, 13, 21, 34, 55, 89, 120, 2049 };
        var mismatches = new List<string>();
        int comparisons = 0;

        for (int i = 0; i < 600; i++)
        {
            string text = RandomText(rng);
            foreach (var width in widths)
                Compare(text, width, mismatches, ref comparisons);
        }

        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    private static void Compare(string text, int width, List<string> mismatches, ref int comparisons)
    {
        var legacy = new List<string>();
        TextBlockLegacy.WrapSingleLine(text, width, legacy);

        var live = new List<string>();
        TextBlock.WrapSingleLine(text, width, live);

        comparisons++;
        if (!legacy.SequenceEqual(live, StringComparer.Ordinal))
        {
            mismatches.Add($"width {width}, text {ParityAssert.Quote(text)}: legacy {ParityAssert.List(legacy)} vs live {ParityAssert.List(live)}");
        }
    }

    private static readonly string Alphabet =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.,;:!?-_/()[]{}æøåÆØÅßñ日本語😀\t" + NoBreakSpace;

    private static string RandomText(Random rng)
    {
        int length = rng.Next(0, 300);
        var sb = new StringBuilder(length);
        for (int i = 0; i < length; i++)
        {
            int r = rng.Next(100);
            if (r < 18) sb.Append(' ');
            else if (r < 21) sb.Append("  ");
            else sb.Append(Alphabet[rng.Next(Alphabet.Length)]);
        }
        return sb.ToString();
    }
}
