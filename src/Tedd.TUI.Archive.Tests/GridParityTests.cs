using System.Text;
using Tedd.TUI.Archive.Controls;
using Tedd.TUI.Archive.Tests.TestInfrastructure;

namespace Tedd.TUI.Archive.Tests;

/// <summary>
/// <see cref="GridLegacy"/> (LINQ over definition lists) versus the live <see cref="Grid"/>
/// (CollectionsMarshal spans, manual loops). Identical trees are built for both from a spec, measured
/// with the same available size and arranged into the same final rect; the grid's DesiredSize and
/// RenderSize and every child's DesiredSize and RenderSize must match.
/// </summary>
public class GridParityTests
{
    /// <summary>Leaf with a fixed natural size, so Auto rows/columns get a deterministic input.</summary>
    private sealed class Box : UIElement
    {
        private readonly int _width;
        private readonly int _height;
        public Box(int width, int height) { _width = width; _height = height; }
        protected override Size MeasureOverride(Size availableSize) => new Size(_width, _height);
    }

    private enum ChildKind { Box, TextNoWrap, TextWrap, Stack }

    private sealed record ChildSpec(
        ChildKind Kind, int Row, int Column, int RowSpan, int ColumnSpan,
        int NaturalWidth, int NaturalHeight, string Text, Thickness Margin,
        HorizontalAlignment HorizontalAlignment, VerticalAlignment VerticalAlignment,
        int FixedWidth, int FixedHeight);

    private sealed record DefSpec(GridLength Length, int Min, int Max);

    private sealed record GridSpec(string Name, DefSpec[] Columns, DefSpec[] Rows, ChildSpec[] Children);

    private static readonly (Size Available, Size Final)[] Sizes =
    {
        (new Size(100, 50), new Size(100, 50)),
        (new Size(100, 50), new Size(120, 60)),   // arranged larger than measured: stars grow
        (new Size(100, 50), new Size(80, 40)),    // arranged smaller: stars shrink
        (new Size(40, 10), new Size(40, 10)),
        (new Size(0, 0), new Size(0, 0)),
        (new Size(1, 1), new Size(1, 1)),
        (new Size(37, 23), new Size(37, 23)),
        // Effectively unbounded (scroll viewer). Not int.MaxValue: a star column would then hand a
        // wrapping TextBlock a width of ~2^31 and TextBlock.WrapSingleLine rents that many chars
        // (see KnownIssue_WrappingTextBlockInAnAutoColumn_ThrowsOutOfMemoryInBothGrids).
        (new Size(100_000, 100_000), new Size(200, 100)),
    };

    private static ChildSpec Child(ChildKind kind, int row, int column, int rowSpan = 1, int columnSpan = 1,
        int w = 5, int h = 2, string text = "some words to wrap", Thickness? margin = null,
        HorizontalAlignment ha = HorizontalAlignment.Stretch, VerticalAlignment va = VerticalAlignment.Stretch,
        int fixedWidth = -1, int fixedHeight = -1) =>
        new(kind, row, column, rowSpan, columnSpan, w, h, text, margin ?? new Thickness(0), ha, va, fixedWidth, fixedHeight);

    private static DefSpec Auto(int min = 0, int max = int.MaxValue) => new(GridLength.Auto, min, max);
    private static DefSpec Star(double weight = 1, int min = 0, int max = int.MaxValue) => new(new GridLength(weight, GridUnitType.Star), min, max);
    private static DefSpec Pixel(int size, int min = 0, int max = int.MaxValue) => new(new GridLength(size, GridUnitType.Pixel), min, max);

    private static readonly GridSpec[] HandPicked =
    {
        new("empty grid", Array.Empty<DefSpec>(), Array.Empty<DefSpec>(), Array.Empty<ChildSpec>()),
        new("implicit 1x1, three children", Array.Empty<DefSpec>(), Array.Empty<DefSpec>(), new[]
        {
            Child(ChildKind.Box, 0, 0, w: 10, h: 3), Child(ChildKind.TextNoWrap, 0, 0), Child(ChildKind.TextWrap, 0, 0),
        }),
        new("auto/star/pixel columns, auto/star rows", new[] { Auto(), Star(), Pixel(12) }, new[] { Auto(), Star() }, new[]
        {
            Child(ChildKind.Box, 0, 0, w: 8, h: 2), Child(ChildKind.TextNoWrap, 0, 1, text: "header text"), Child(ChildKind.Box, 0, 2, w: 30, h: 1),
            Child(ChildKind.TextWrap, 1, 1, text: "a fairly long wrapped text block"), Child(ChildKind.Stack, 1, 0), Child(ChildKind.Box, 1, 2, w: 3, h: 3),
        }),
        new("spans, including spans past the edge", new[] { Auto(), Star(), Star() }, new[] { Auto(), Auto(), Star() }, new[]
        {
            Child(ChildKind.Box, 0, 0, columnSpan: 2, w: 20, h: 1), Child(ChildKind.Box, 0, 2, rowSpan: 2, w: 4, h: 6),
            Child(ChildKind.TextWrap, 1, 0, columnSpan: 3, text: "spanning wrapped text across all columns"),
            Child(ChildKind.Box, 2, 1, rowSpan: 5, columnSpan: 5, w: 6, h: 2),
        }),
        new("min/max constraints", new[] { Auto(min: 10), Star(max: 20), Pixel(50, max: 30), Auto(max: 4) }, new[] { Auto(min: 3), Star(min: 8, max: 12), Pixel(2, min: 5) }, new[]
        {
            Child(ChildKind.Box, 0, 0, w: 2, h: 1), Child(ChildKind.Box, 0, 3, w: 40, h: 1), Child(ChildKind.Box, 1, 1, w: 5, h: 5), Child(ChildKind.Box, 2, 2, w: 5, h: 5),
        }),
        new("margins and alignments", new[] { Star(), Star() }, new[] { Star(), Auto() }, new[]
        {
            Child(ChildKind.Box, 0, 0, w: 6, h: 2, margin: new Thickness(1, 2, 3, 4), ha: HorizontalAlignment.Left, va: VerticalAlignment.Top),
            Child(ChildKind.Box, 0, 1, w: 6, h: 2, margin: new Thickness(2), ha: HorizontalAlignment.Right, va: VerticalAlignment.Bottom),
            Child(ChildKind.Box, 1, 0, w: 6, h: 2, ha: HorizontalAlignment.Center, va: VerticalAlignment.Center),
            Child(ChildKind.TextNoWrap, 1, 1, margin: new Thickness(0, 1, 0, 1), fixedWidth: 9, fixedHeight: 3),
        }),
        new("fractional stars", new[] { Star(0.5), Star(1.5), Star(2.5) }, new[] { Star(2), Star(3) }, new[]
        {
            Child(ChildKind.Box, 0, 0), Child(ChildKind.Box, 0, 1), Child(ChildKind.Box, 0, 2), Child(ChildKind.Box, 1, 0, columnSpan: 3),
        }),
        new("rows only", Array.Empty<DefSpec>(), new[] { Auto(), Pixel(3), Star() }, new[]
        {
            Child(ChildKind.TextWrap, 0, 0, text: "wrapped in an auto row"), Child(ChildKind.Box, 1, 0, w: 9, h: 9), Child(ChildKind.Box, 2, 0),
        }),
        new("columns only", new[] { Pixel(7), Auto(), Star(3) }, Array.Empty<DefSpec>(), new[]
        {
            Child(ChildKind.Box, 0, 0), Child(ChildKind.TextNoWrap, 0, 1, text: "auto column"), Child(ChildKind.Stack, 0, 2),
        }),
        new("indexes beyond the definitions are clamped", new[] { Auto(), Star() }, new[] { Auto(), Star() }, new[]
        {
            Child(ChildKind.Box, 7, 9, w: 4, h: 4), Child(ChildKind.Box, 1, 1, rowSpan: 0, columnSpan: 0, w: 3, h: 3), Child(ChildKind.TextNoWrap, 3, 0),
        }),
        new("only auto definitions, nothing to stretch", new[] { Auto(), Auto() }, new[] { Auto(), Auto() }, new[]
        {
            Child(ChildKind.Box, 0, 0, w: 4, h: 1), Child(ChildKind.Box, 1, 1, w: 8, h: 2), Child(ChildKind.TextNoWrap, 0, 1, text: "auto column measured unbounded"),
        }),
        new("wrapping text in an auto column (throws identically)", new[] { Auto(), Star() }, new[] { Star() }, new[]
        {
            Child(ChildKind.TextWrap, 0, 0), Child(ChildKind.Box, 0, 1),
        }),
    };

    private static UIElement MakeChild(ChildSpec spec)
    {
        UIElement element = spec.Kind switch
        {
            ChildKind.Box => new Box(spec.NaturalWidth, spec.NaturalHeight),
            ChildKind.TextNoWrap => new TextBlock { Text = spec.Text },
            ChildKind.TextWrap => new TextBlock { Text = spec.Text, TextWrapping = TextWrapping.Wrap },
            _ => MakeStack(spec),
        };

        element.Margin = spec.Margin;
        element.HorizontalAlignment = spec.HorizontalAlignment;
        element.VerticalAlignment = spec.VerticalAlignment;
        if (spec.FixedWidth >= 0) element.Width = spec.FixedWidth;
        if (spec.FixedHeight >= 0) element.Height = spec.FixedHeight;
        return element;

        static StackPanel MakeStack(ChildSpec spec)
        {
            var stack = new StackPanel();
            stack.AddChild(new Box(spec.NaturalWidth, spec.NaturalHeight));
            stack.AddChild(new TextBlock { Text = spec.Text });
            return stack;
        }
    }

    private static (UIElement Grid, List<UIElement> Children) Build(GridSpec spec, bool legacy)
    {
        var children = new List<UIElement>();
        if (legacy)
        {
            var grid = new GridLegacy();
            foreach (var c in spec.Columns) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = c.Length, MinWidth = c.Min, MaxWidth = c.Max });
            foreach (var r in spec.Rows) grid.RowDefinitions.Add(new RowDefinition { Height = r.Length, MinHeight = r.Min, MaxHeight = r.Max });
            foreach (var cs in spec.Children)
            {
                var child = MakeChild(cs);
                GridLegacy.SetRow(child, cs.Row);
                GridLegacy.SetColumn(child, cs.Column);
                GridLegacy.SetRowSpan(child, cs.RowSpan);
                GridLegacy.SetColumnSpan(child, cs.ColumnSpan);
                grid.AddChild(child);
                children.Add(child);
            }
            return (grid, children);
        }
        else
        {
            var grid = new Grid();
            foreach (var c in spec.Columns) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = c.Length, MinWidth = c.Min, MaxWidth = c.Max });
            foreach (var r in spec.Rows) grid.RowDefinitions.Add(new RowDefinition { Height = r.Length, MinHeight = r.Min, MaxHeight = r.Max });
            foreach (var cs in spec.Children)
            {
                var child = MakeChild(cs);
                Grid.SetRow(child, cs.Row);
                Grid.SetColumn(child, cs.Column);
                Grid.SetRowSpan(child, cs.RowSpan);
                Grid.SetColumnSpan(child, cs.ColumnSpan);
                grid.AddChild(child);
                children.Add(child);
            }
            return (grid, children);
        }
    }

    private static string Fmt(Size s) => $"{s.Width}x{s.Height}";
    private static string Fmt(Rect r) => $"({r.X},{r.Y} {r.Width}x{r.Height})";

    private static string Layout(GridSpec spec, bool legacy, Size available, Size finalSize)
    {
        var (grid, children) = Build(spec, legacy);
        grid.Measure(available);
        grid.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));

        var sb = new StringBuilder();
        sb.Append("grid desired=").Append(Fmt(grid.DesiredSize)).Append(" render=").Append(Fmt(grid.RenderSize));
        for (int i = 0; i < children.Count; i++)
        {
            sb.Append(" | child").Append(i).Append(" desired=").Append(Fmt(children[i].DesiredSize)).Append(" render=").Append(Fmt(children[i].RenderSize));
        }
        return sb.ToString();
    }

    private static void CompareSpec(GridSpec spec, List<string> mismatches, ref int comparisons)
    {
        foreach (var (available, finalSize) in Sizes)
        {
            string legacy = Layout(spec, legacy: true, available, finalSize);
            string live = Layout(spec, legacy: false, available, finalSize);
            comparisons++;
            if (!string.Equals(legacy, live, StringComparison.Ordinal))
                mismatches.Add($"{spec.Name}, available {Fmt(available)}, final {Fmt(finalSize)}:{Environment.NewLine}  legacy {legacy}{Environment.NewLine}  live   {live}");
        }
    }

    [Fact]
    public void HandPickedGrids_MeasureAndArrangeIdentically()
    {
        var mismatches = new List<string>();
        int comparisons = 0;
        foreach (var spec in HandPicked) CompareSpec(spec, mismatches, ref comparisons);
        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void SeededRandomGrids_MeasureAndArrangeIdentically()
    {
        var rng = new Random(0x6E1D);
        var mismatches = new List<string>();
        int comparisons = 0;
        for (int i = 0; i < 200; i++) CompareSpec(RandomSpec(rng, i), mismatches, ref comparisons);
        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void WrappingTextBlockInAnAutoColumn_MeasuresIdentically()
    {
        // Both grids measure the children of an Auto column with an unbounded width
        // (int.MaxValue) to learn their natural size. This used to throw OutOfMemoryException
        // on both sides: a wrapping TextBlock forwarded that width to TextBlock.WrapSingleLine,
        // whose scratch buffer was sized by the offer instead of by what the line could actually
        // fill (see TextBlock.WrapSingleLine and UnboundedMeasureTests). Now a plain parity
        // comparison, like every other spec in this file.
        var spec = new GridSpec("wrapping text in an auto column", new[] { Auto() }, new[] { Star() }, new[] { Child(ChildKind.TextWrap, 0, 0) });
        var mismatches = new List<string>();
        int comparisons = 0;
        CompareSpec(spec, mismatches, ref comparisons);
        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    private static GridSpec RandomSpec(Random rng, int index)
    {
        var columns = RandomDefs(rng);
        var rows = RandomDefs(rng);
        var children = new ChildSpec[rng.Next(0, 9)];
        for (int i = 0; i < children.Length; i++)
        {
            children[i] = new ChildSpec(
                Kind: (ChildKind)rng.Next(4),
                Row: rng.Next(0, Math.Max(1, rows.Length) + 1),
                Column: rng.Next(0, Math.Max(1, columns.Length) + 1),
                RowSpan: rng.Next(1, 4),
                ColumnSpan: rng.Next(1, 4),
                NaturalWidth: rng.Next(0, 30),
                NaturalHeight: rng.Next(0, 8),
                Text: string.Join(' ', Enumerable.Range(0, rng.Next(1, 9)).Select(_ => new string('w', rng.Next(1, 12)))),
                Margin: rng.Next(3) == 0 ? new Thickness(rng.Next(0, 3), rng.Next(0, 3), rng.Next(0, 3), rng.Next(0, 3)) : new Thickness(0),
                HorizontalAlignment: (HorizontalAlignment)rng.Next(4),
                VerticalAlignment: (VerticalAlignment)rng.Next(4),
                FixedWidth: rng.Next(4) == 0 ? rng.Next(0, 40) : -1,
                FixedHeight: rng.Next(4) == 0 ? rng.Next(0, 12) : -1);
        }
        return new GridSpec($"random #{index}", columns, rows, children);
    }

    private static DefSpec[] RandomDefs(Random rng)
    {
        double[] weights = { 0.5, 1, 1, 1.5, 2, 3 };
        var defs = new DefSpec[rng.Next(0, 5)];
        for (int i = 0; i < defs.Length; i++)
        {
            GridLength length = rng.Next(3) switch
            {
                0 => GridLength.Auto,
                1 => new GridLength(rng.Next(1, 30), GridUnitType.Pixel),
                _ => new GridLength(weights[rng.Next(weights.Length)], GridUnitType.Star),
            };
            int min = rng.Next(4) == 0 ? rng.Next(0, 15) : 0;
            int max = rng.Next(4) == 0 ? rng.Next(min, min + 40) : int.MaxValue;
            defs[i] = new DefSpec(length, min, max);
        }
        return defs;
    }
}
