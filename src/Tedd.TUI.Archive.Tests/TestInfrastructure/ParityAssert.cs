using System.Text;

namespace Tedd.TUI.Archive.Tests.TestInfrastructure;

/// <summary>Aggregated reporting for corpus-driven parity tests.</summary>
internal static class ParityAssert
{
    /// <summary>
    /// Fails when any comparison in the corpus differed, listing the first few differing inputs
    /// verbatim so the offending case can be reproduced directly.
    /// </summary>
    public static void NoMismatches(IReadOnlyCollection<string> mismatches, int comparisons, int maxShown = 20)
    {
        Assert.True(comparisons > 0, "The parity corpus was empty; nothing was compared.");
        if (mismatches.Count == 0) return;

        var shown = string.Join(Environment.NewLine, mismatches.Take(maxShown));
        Assert.Fail($"{mismatches.Count} of {comparisons} comparisons differ. First {Math.Min(maxShown, mismatches.Count)}:{Environment.NewLine}{shown}");
    }

    /// <summary>Quotes a string with control characters escaped so it can be pasted back into a test.</summary>
    public static string Quote(string? value)
    {
        if (value is null) return "null";
        var sb = new StringBuilder(value.Length + 2).Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\0': sb.Append("\\0"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (char.IsControl(c) || c == (char)0x00A0 || c == (char)0x0085 || c == (char)0x2028 || c == (char)0x2029)
                        sb.Append("\\u").Append(((int)c).ToString("X4"));
                    else
                        sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    public static string List(IEnumerable<string> items) => "[" + string.Join(", ", items.Select(Quote)) + "]";
}
