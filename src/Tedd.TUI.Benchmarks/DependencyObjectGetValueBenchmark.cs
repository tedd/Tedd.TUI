using System;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace Tedd.TUI.Benchmarks;

/// <summary>
/// Property value resolution: the archived recursive lookup
/// (<see cref="Tedd.TUI.Archive.DependencyObjectLegacy"/>) against the live iterative
/// <see cref="DependencyObject.GetValue"/>, for the three reads a render pass makes most often:
/// an inherited value set far up the tree, a local value, and a theme style value.
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class DependencyObjectGetValueBenchmark
{
    // A typical control sits a dozen or more levels below the window.
    private const int Depth = 16;

    private static readonly DependencyProperty Inherited =
        DependencyProperty.Register("BenchInherited", typeof(int), typeof(BenchNode), 0, isInherited: true);
    private static readonly DependencyProperty Local =
        DependencyProperty.Register("BenchLocal", typeof(int), typeof(BenchNode), 0);
    private static readonly DependencyProperty Styled =
        DependencyProperty.Register("BenchStyled", typeof(int), typeof(BenchNode), 0);

    public sealed class BenchNode : DependencyObject
    {
        public BenchNode? Parent;

        protected override DependencyObject? InheritanceParent => Parent;
    }

    public sealed class LegacyBenchNode : Tedd.TUI.Archive.DependencyObjectLegacy
    {
        public LegacyBenchNode? Parent;

        protected override Tedd.TUI.Archive.DependencyObjectLegacy? InheritanceParent => Parent;

        protected override Type StyleLookupType => typeof(BenchNode);
    }

    private TuiTheme _previousTheme = null!;
    private BenchNode _leaf = null!;
    private LegacyBenchNode _legacyLeaf = null!;

    [GlobalSetup]
    public void Setup()
    {
        var theme = new TuiTheme("Bench");
        theme.Styles.Add(new Style(typeof(BenchNode)).Set(Styled, 5));
        _previousTheme = ThemeManager.Current;
        ThemeManager.Current = theme;

        var root = new BenchNode();
        var legacyRoot = new LegacyBenchNode();
        root.SetValue(Inherited, 42);
        legacyRoot.SetValue(Inherited, 42);

        _leaf = root;
        _legacyLeaf = legacyRoot;
        for (int i = 1; i < Depth; i++)
        {
            _leaf = new BenchNode { Parent = _leaf };
            _legacyLeaf = new LegacyBenchNode { Parent = _legacyLeaf };
        }

        _leaf.SetValue(Local, 3);
        _legacyLeaf.SetValue(Local, 3);
    }

    [GlobalCleanup]
    public void Cleanup() => ThemeManager.Current = _previousTheme;

    [BenchmarkCategory("Inherited"), Benchmark(Baseline = true)]
    public object? Legacy_Inherited() => _legacyLeaf.GetValue(Inherited);

    [BenchmarkCategory("Inherited"), Benchmark]
    public object? Live_Inherited() => _leaf.GetValue(Inherited);

    [BenchmarkCategory("Local"), Benchmark(Baseline = true)]
    public object? Legacy_Local() => _legacyLeaf.GetValue(Local);

    [BenchmarkCategory("Local"), Benchmark]
    public object? Live_Local() => _leaf.GetValue(Local);

    [BenchmarkCategory("Styled"), Benchmark(Baseline = true)]
    public object? Legacy_Styled() => _legacyLeaf.GetValue(Styled);

    [BenchmarkCategory("Styled"), Benchmark]
    public object? Live_Styled() => _leaf.GetValue(Styled);
}
