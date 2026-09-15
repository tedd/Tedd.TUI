namespace Tedd.TUI.Archive.Tests;

/// <summary>
/// Property value resolution, archived versus live: <see cref="DependencyObjectLegacy"/> (a
/// recursive walk that re-read the theme and allocated a delegate at every level) against the
/// live iterative <see cref="DependencyObject.GetValue"/>. Two parallel trees receive the same
/// script of local values, trigger values, clears, re-parenting and theme switches. After every
/// step each property of each node must resolve to the same value in both trees, and each node
/// must have raised the same PropertyChanged notifications; the archived results are the
/// expected values.
/// </summary>
public class DependencyObjectParityTests
{
    private class LiveNode : DependencyObject
    {
        public LiveNode? Parent { get; set; }

        public List<string> Log { get; } = new();

        protected override DependencyObject? InheritanceParent => Parent;

        protected override void OnPropertyChanged(DependencyProperty dp)
        {
            Log.Add(dp.Name);
            base.OnPropertyChanged(dp);
        }
    }

    // A small type hierarchy, so theme styles for base and derived types and the
    // most-derived-wins merge take part in the lookups.
    private class LiveNodeA : LiveNode { }

    private sealed class LiveNodeB : LiveNodeA { }

    private sealed class LegacyNode : DependencyObjectLegacy
    {
        public LegacyNode(Type mirrors) => Mirrors = mirrors;

        public Type Mirrors { get; }

        public LegacyNode? Parent { get; set; }

        public List<string> Log { get; } = new();

        protected override DependencyObjectLegacy? InheritanceParent => Parent;

        protected override Type StyleLookupType => Mirrors;

        protected override void OnPropertyChanged(DependencyProperty dp)
        {
            Log.Add(dp.Name);
            base.OnPropertyChanged(dp);
        }
    }

    private static readonly DependencyProperty InheritedText =
        DependencyProperty.Register("ParityInheritedText", typeof(string), typeof(LiveNode), "default", isInherited: true);
    private static readonly DependencyProperty InheritedNumber =
        DependencyProperty.Register("ParityInheritedNumber", typeof(int), typeof(LiveNode), 7, isInherited: true);
    private static readonly DependencyProperty InheritedObject =
        DependencyProperty.Register("ParityInheritedObject", typeof(object), typeof(LiveNode), null, isInherited: true);
    private static readonly DependencyProperty PlainColor =
        DependencyProperty.Register("ParityPlainColor", typeof(TuiColor?), typeof(LiveNode), null);
    private static readonly DependencyProperty PlainFlag =
        DependencyProperty.Register("ParityPlainFlag", typeof(bool), typeof(LiveNode), false);

    private static readonly DependencyProperty[] Properties = { InheritedText, InheritedNumber, InheritedObject, PlainColor, PlainFlag };

    // Candidate values per property. ConsoleColor entries exercise the TuiColor coercion.
    private static readonly object?[][] Values =
    {
        new object?[] { "a", "b", null, "default" },
        new object?[] { 0, 1, 7, 42 },
        new object?[] { null, "x", 42, TuiColor.Red, ConsoleColor.Green },
        new object?[] { null, TuiColor.Red, TuiColor.Blue, ConsoleColor.Yellow },
        new object?[] { true, false },
    };

    private static readonly Type[] Kinds = { typeof(LiveNode), typeof(LiveNodeA), typeof(LiveNodeB) };

    private static TuiTheme[] CreateThemes()
    {
        var none = new TuiTheme("ParityNone");

        var a = new TuiTheme("ParityA");
        a.Styles.Add(new Style(typeof(LiveNode)).Set(InheritedText, "theme-node").Set(PlainFlag, true));
        a.Styles.Add(new Style(typeof(LiveNodeA)).Set(InheritedText, "theme-a").Set(PlainColor, ConsoleColor.Cyan));
        a.Styles.Add(new Style(typeof(LiveNodeB)).Set(InheritedNumber, 99));

        var b = new TuiTheme("ParityB");
        b.Styles.Add(new Style(typeof(DependencyObject)).Set(InheritedNumber, 5));
        b.Styles.Add(new Style(typeof(LiveNodeA)).Set(InheritedObject, null));
        b.Styles.Add(new Style(typeof(LiveNodeB)).Set(PlainColor, TuiColor.Red));
        b.Styles.Add(new Style(typeof(LiveNodeB)).Set(PlainColor, TuiColor.Blue));

        return new[] { none, a, b, TuiThemes.Dark };
    }

    private enum OpKind { Set, Clear, SetTrigger, ClearTrigger, Theme, Reparent }

    private readonly record struct Op(OpKind Kind, int Node, int Property, int Value, int Theme, int NewParent);

    private sealed class Scene : IDisposable
    {
        private readonly TuiTheme[] _themes = CreateThemes();
        private IDisposable _scope;

        public Scene(int[] parents, int[] kinds)
        {
            Legacy = new LegacyNode[parents.Length];
            Live = new LiveNode[parents.Length];
            for (int i = 0; i < parents.Length; i++)
            {
                var kind = Kinds[kinds[i]];
                Live[i] = (LiveNode)Activator.CreateInstance(kind, nonPublic: true)!;
                Legacy[i] = new LegacyNode(kind);
                if (parents[i] >= 0)
                {
                    Live[i].Parent = Live[parents[i]];
                    Legacy[i].Parent = Legacy[parents[i]];
                }
            }

            _scope = ThemeManager.BeginScope(_themes[0]);
        }

        public LegacyNode[] Legacy { get; }

        public LiveNode[] Live { get; }

        public void Apply(Op op)
        {
            var dp = Properties[op.Property];
            var value = Values[op.Property][op.Value];
            switch (op.Kind)
            {
                case OpKind.Set:
                    Legacy[op.Node].SetValue(dp, value);
                    Live[op.Node].SetValue(dp, value);
                    break;
                case OpKind.Clear:
                    Legacy[op.Node].ClearValue(dp);
                    Live[op.Node].ClearValue(dp);
                    break;
                case OpKind.SetTrigger:
                    Legacy[op.Node].SetTriggerValue(dp, value);
                    Live[op.Node].SetTriggerValue(dp, value);
                    break;
                case OpKind.ClearTrigger:
                    Legacy[op.Node].ClearTriggerValue(dp);
                    Live[op.Node].ClearTriggerValue(dp);
                    break;
                case OpKind.Theme:
                    _scope.Dispose();
                    _scope = ThemeManager.BeginScope(_themes[op.Theme]);
                    break;
                case OpKind.Reparent:
                    // Parents always precede their children, so the tree never gains a cycle.
                    Legacy[op.Node].Parent = op.NewParent < 0 ? null : Legacy[op.NewParent];
                    Live[op.Node].Parent = op.NewParent < 0 ? null : Live[op.NewParent];
                    break;
            }
        }

        public void AssertSame(string context)
        {
            for (int n = 0; n < Live.Length; n++)
            {
                foreach (var dp in Properties)
                {
                    var expected = Legacy[n].GetValue(dp);
                    var actual = Live[n].GetValue(dp);
                    Assert.True(Equals(expected, actual), $"{context}: node {n} {dp.Name} archived={Format(expected)} live={Format(actual)}");
                }

                Assert.True(Legacy[n].Log.SequenceEqual(Live[n].Log),
                    $"{context}: node {n} notifications archived=[{string.Join(",", Legacy[n].Log)}] live=[{string.Join(",", Live[n].Log)}]");
            }
        }

        public void Dispose() => _scope.Dispose();

        private static string Format(object? value) => value == null ? "null" : $"{value} ({value.GetType().Name})";
    }

    private static void Run(int[] parents, int[] kinds, IEnumerable<Op> script, string name)
    {
        using var scene = new Scene(parents, kinds);
        scene.AssertSame($"{name} initial");

        int step = 0;
        foreach (var op in script)
        {
            scene.Apply(op);
            scene.AssertSame($"{name} step {step++} {op}");
        }
    }

    private static Op Set(int node, DependencyProperty dp, int value) => new(OpKind.Set, node, Array.IndexOf(Properties, dp), value, 0, 0);

    private static Op Clear(int node, DependencyProperty dp) => new(OpKind.Clear, node, Array.IndexOf(Properties, dp), 0, 0, 0);

    private static Op Trigger(int node, DependencyProperty dp, int value) => new(OpKind.SetTrigger, node, Array.IndexOf(Properties, dp), value, 0, 0);

    private static Op Untrigger(int node, DependencyProperty dp) => new(OpKind.ClearTrigger, node, Array.IndexOf(Properties, dp), 0, 0, 0);

    private static Op Theme(int theme) => new(OpKind.Theme, 0, 0, 0, theme, 0);

    [Fact]
    public void ALocalValueSetWhileATriggerIsActive_OverridesIt_UntilCleared()
    {
        Run(new[] { -1, 0, 1 }, new[] { 0, 1, 2 }, new[]
        {
            Trigger(1, InheritedText, 0),
            Set(1, InheritedText, 1),
            Untrigger(1, InheritedText),
            Clear(1, InheritedText),
            Set(2, PlainColor, 1),
            Trigger(2, PlainColor, 2),
            Clear(2, PlainColor),
            Untrigger(2, PlainColor),
        }, "override");
    }

    [Fact]
    public void ThemeStyles_StopInheritance_AtTheFirstStyledAncestor()
    {
        // Root sets the inherited values; a styled node in the middle of a deep chain wins
        // for everything below it once its theme is active.
        var parents = Enumerable.Range(-1, 20).ToArray();
        var kinds = Enumerable.Range(0, 20).Select(i => i == 10 ? 2 : i % 2).ToArray();
        Run(parents, kinds, new[]
        {
            Set(0, InheritedNumber, 3),
            Set(0, InheritedText, 1),
            Theme(1),
            Theme(2),
            Set(10, InheritedNumber, 0),
            Theme(1),
            Clear(10, InheritedNumber),
            Theme(3),
        }, "styled chain");
    }

    [Fact]
    public void NullAndCoercedValues_ResolveTheSame()
    {
        Run(new[] { -1, 0 }, new[] { 1, 2 }, new[]
        {
            Set(0, InheritedObject, 4),
            Set(1, InheritedObject, 0),
            Theme(2),
            Clear(1, InheritedObject),
            Set(1, PlainColor, 3),
            Trigger(1, PlainColor, 0),
            Theme(1),
            Untrigger(1, PlainColor),
        }, "null and coerced");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void SeededScripts_ResolveTheSameAfterEveryStep(int seed)
    {
        var random = new Random(seed);
        int count = random.Next(2, 12);
        var parents = new int[count];
        var kinds = new int[count];
        for (int i = 0; i < count; i++)
        {
            parents[i] = i == 0 ? -1 : random.Next(-1, i);
            kinds[i] = random.Next(Kinds.Length);
        }

        var script = new List<Op>();
        int themes = CreateThemes().Length;
        for (int i = 0; i < 400; i++)
        {
            int roll = random.Next(100);
            int node = random.Next(count);
            int property = random.Next(Properties.Length);
            int value = random.Next(Values[property].Length);
            var kind = roll switch
            {
                < 40 => OpKind.Set,
                < 55 => OpKind.Clear,
                < 70 => OpKind.SetTrigger,
                < 80 => OpKind.ClearTrigger,
                < 90 => OpKind.Theme,
                _ => OpKind.Reparent,
            };
            int newParent = node == 0 ? -1 : random.Next(-1, node);
            script.Add(new Op(kind, node, property, value, random.Next(themes), newParent));
        }

        Run(parents, kinds, script, $"seed {seed}");
    }
}
