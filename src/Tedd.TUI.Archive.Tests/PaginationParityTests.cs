using Tedd.TUI.Archive.Tests.TestInfrastructure;

namespace Tedd.TUI.Archive.Tests;

/// <summary>
/// <see cref="PaginationLegacy.GetPaginationString"/> (allocating) versus the live
/// <see cref="Table.GetPaginationString"/> (span-writing) for every width, page count and current
/// page in the corpus. The live result is materialised from its span and compared with the string
/// the archived implementation returns.
/// </summary>
public class PaginationParityTests
{
    private static readonly int[] TotalPages =
    {
        0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 20, 25, 50, 99, 100, 101,
        999, 1000, 1001, 12345, 99999, 100000, 1_000_000,
    };

    private static IEnumerable<int> Widths()
    {
        for (int w = 1; w <= 80; w++) yield return w;
        yield return 0;
        yield return -1;
        yield return 81;
        yield return 100;
        yield return 200;
    }

    // currentPage >= -1 keeps cp = currentPage + 1 non-negative; negative page numbers are covered
    // by KnownDifference_NegativePageNumbers_CrashTheArchivedBuilderOnly.
    private static IEnumerable<int> CurrentPages(int total)
    {
        var pages = new SortedSet<int>
        {
            -1, 0, 1, 2, 3, 4, 5,
            total / 2 - 1, total / 2, total / 2 + 1,
            total - 3, total - 2, total - 1, total, total + 1,
        };
        return pages.Where(p => p >= -1);
    }

    [Fact]
    public void EveryWidthPageCountAndCurrentPage_ProducesIdenticalStrings()
    {
        var mismatches = new List<string>();
        int comparisons = 0;
        Span<char> destination = stackalloc char[256];

        foreach (int total in TotalPages)
        {
            foreach (int current in CurrentPages(total))
            {
                foreach (int width in Widths())
                {
                    string legacy = PaginationLegacy.GetPaginationString(width, total, current);

                    destination.Clear();
                    int length = Table.GetPaginationString(destination, width, total, current);
                    string live = new string(destination.Slice(0, length));

                    comparisons++;
                    if (!string.Equals(legacy, live, StringComparison.Ordinal))
                    {
                        mismatches.Add($"width {width}, totalPages {total}, currentPage {current}: legacy {ParityAssert.Quote(legacy)} vs live {ParityAssert.Quote(live)}");
                    }
                }
            }
        }

        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void SeededRandomInputs_ProduceIdenticalStrings()
    {
        var rng = new Random(0x9A61);
        var mismatches = new List<string>();
        int comparisons = 0;
        Span<char> destination = stackalloc char[256];

        for (int i = 0; i < 20_000; i++)
        {
            int total = rng.Next(0, 5000);
            int current = rng.Next(-1, total + 3);
            int width = rng.Next(-1, 120);

            string legacy = PaginationLegacy.GetPaginationString(width, total, current);
            int length = Table.GetPaginationString(destination, width, total, current);
            string live = new string(destination.Slice(0, length));

            comparisons++;
            if (!string.Equals(legacy, live, StringComparison.Ordinal))
            {
                mismatches.Add($"width {width}, totalPages {total}, currentPage {current}: legacy {ParityAssert.Quote(legacy)} vs live {ParityAssert.Quote(live)}");
            }
        }

        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void KnownDifference_NegativePageNumbers_CrashTheArchivedBuilderOnly()
    {
        // GENUINE DIFFERENCE (out-of-range inputs only). Both implementations size the
        // "< cp of total >" status string with GetDigitCount, which ignores the '-' of a negative
        // number. The archived builder allocates the result with string.Create(exactLength) and
        // throws IndexOutOfRangeException as soon as cp (currentPage + 1) or totalPages is negative
        // on the status-string path (width <= 30, or the detailed page list not fitting); the live
        // version formats into the caller's 256-char span and returns the well-formed text. Table
        // keeps CurrentPage within range, so production never passes these values.
        var cases = new (int Width, int Total, int Current, string Live)[]
        {
            (12, 3, -3, "< -2 of 3 >"),
            (20, -1, 0, "< 1 of -1 >"),
            (30, 100, -5, "< -4 of 100 >"),
        };

        Span<char> destination = stackalloc char[256];
        foreach (var (width, total, current, expectedLive) in cases)
        {
            int length = Table.GetPaginationString(destination, width, total, current);
            Assert.Equal(expectedLive, new string(destination.Slice(0, length)));

            // <-- differing assertion: the archived builder cannot produce this string.
            Assert.Throws<IndexOutOfRangeException>(() => PaginationLegacy.GetPaginationString(width, total, current));
        }
    }
}
