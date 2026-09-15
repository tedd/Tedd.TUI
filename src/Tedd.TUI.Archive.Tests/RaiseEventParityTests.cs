using Tedd.TUI.Archive.Tests.TestInfrastructure;

namespace Tedd.TUI.Archive.Tests;

/// <summary>
/// Routed-event routing and panel z-ordering, archived versus live:
/// <list type="bullet">
/// <item><see cref="UIElementLegacy.RaiseEvent"/> (List-allocated route) versus the live
/// <see cref="UIElement.RaiseEvent"/> (ArrayPool route): the order in which the elements of the route
/// are visited must be identical for tunnel, bubble and direct events, regardless of the Handled flag,
/// and Source/OriginalSource must be assigned identically.</item>
/// <item><see cref="LegacyPanel"/> (LINQ OrderBy) versus the live <see cref="Panel"/> (in-place merge
/// sort): the z-sorted child order must be identical and stable.</item>
/// </list>
/// The archived RaiseEvent replaced the private per-element handler dispatch with a no-op hook, so it
/// has no handler semantics of its own; the hook exposes the visiting order, and the live
/// handledEventsToo filtering is asserted on the live side only (called out in the test).
/// </summary>
public class RaiseEventParityTests
{
    private static readonly RoutedEvent TunnelEvent = RoutedEvent.Register("ArchiveParityTunnel", RoutingStrategy.Tunnel, typeof(RoutedEventHandler), typeof(UIElement));
    private static readonly RoutedEvent BubbleEvent = RoutedEvent.Register("ArchiveParityBubble", RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(UIElement));
    private static readonly RoutedEvent DirectEvent = RoutedEvent.Register("ArchiveParityDirect", RoutingStrategy.Direct, typeof(RoutedEventHandler), typeof(UIElement));

    private sealed class LegacyNode : UIElementLegacy
    {
        public int Id { get; init; }
        public List<int> Log { get; init; } = new();

        protected override void InvokeHandlerMock(UIElement target, RoutedEventArgs e) => Log.Add(((LegacyNode)target).Id);
    }

    private sealed class LiveNode : UIElement
    {
        public int Id { get; init; }
    }

    /// <summary>Parent index of every node; -1 marks the root. Children follow their parents.</summary>
    private static readonly int[][] Shapes =
    {
        new[] { -1 },
        new[] { -1, 0 },
        new[] { -1, 0, 1 },
        new[] { -1, 0, 1, 2, 3, 4, 5, 6 },
        new[] { -1, 0, 0, 1, 1, 2, 2 },
        new[] { -1, 0, 1, 1, 3, 3, 0, 6 },
    };

    private sealed record Trees(LegacyNode[] Legacy, LiveNode[] Live, List<int> LegacyLog, List<int> LiveLog, List<int> LiveFilteredLog);

    private static Trees Build(int[] parents, RoutedEvent routedEvent, int? setHandledAt)
    {
        var legacyLog = new List<int>();
        var legacy = new LegacyNode[parents.Length];
        for (int i = 0; i < parents.Length; i++)
        {
            legacy[i] = new LegacyNode { Id = i, Log = legacyLog };
            if (parents[i] >= 0) legacy[i].Parent = legacy[parents[i]];
        }

        var liveLog = new List<int>();
        var liveFilteredLog = new List<int>();
        var live = new LiveNode[parents.Length];
        for (int i = 0; i < parents.Length; i++)
        {
            var node = new LiveNode { Id = i };
            live[i] = node;
            if (parents[i] >= 0) node.Parent = live[parents[i]];

            // Records every visit, even after the event was handled.
            node.AddHandler(routedEvent, (RoutedEventHandler)((sender, _) => liveLog.Add(((LiveNode)sender).Id)), handledEventsToo: true);
            // Records only visits before the event was handled.
            node.AddHandler(routedEvent, (RoutedEventHandler)((sender, _) => liveFilteredLog.Add(((LiveNode)sender).Id)));
            if (setHandledAt == i)
                node.AddHandler(routedEvent, (RoutedEventHandler)((_, e) => e.Handled = true), handledEventsToo: true);
        }

        return new Trees(legacy, live, legacyLog, liveLog, liveFilteredLog);
    }

    private static string Id(object? element) => element switch
    {
        LegacyNode legacy => legacy.Id.ToString(),
        LiveNode live => live.Id.ToString(),
        null => "null",
        _ => element.GetType().Name,
    };

    private static string Outcome(IEnumerable<int> visits, RoutedEventArgs args) =>
        $"visits [{string.Join(",", visits)}] source={Id(args.Source)} originalSource={Id(args.OriginalSource)} handled={args.Handled}";

    [Fact]
    public void RouteVisitingOrder_AndSources_AreIdentical_ForTunnelBubbleAndDirect()
    {
        var mismatches = new List<string>();
        int comparisons = 0;

        foreach (var shape in Shapes)
            foreach (var routedEvent in new[] { TunnelEvent, BubbleEvent, DirectEvent })
                for (int source = 0; source < shape.Length; source++)
                    foreach (bool preHandled in new[] { false, true })
                    {
                        var trees = Build(shape, routedEvent, setHandledAt: null);
                        var legacyArgs = new RoutedEventArgs(routedEvent) { Handled = preHandled };
                        var liveArgs = new RoutedEventArgs(routedEvent) { Handled = preHandled };

                        trees.Legacy[source].RaiseEvent(legacyArgs);
                        trees.Live[source].RaiseEvent(liveArgs);

                        string legacy = Outcome(trees.LegacyLog, legacyArgs);
                        string live = Outcome(trees.LiveLog, liveArgs);
                        comparisons++;
                        if (legacy != live)
                            mismatches.Add($"shape [{string.Join(",", shape)}], {routedEvent.Name} from node {source}, preHandled={preHandled}: legacy {legacy} vs live {live}");
                    }

        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void HandledMidRoute_DoesNotShortenTheRoute_OnEitherSide()
    {
        // Both implementations keep walking the whole route after Handled is set, so ancestors that
        // subscribed with handledEventsToo still see the event. The archive cannot set Handled itself
        // (its dispatch is a stub), so the live side sets it at every possible position and its
        // visiting order is compared with the archive's unconditional route.
        var mismatches = new List<string>();
        int comparisons = 0;

        foreach (var shape in Shapes)
            foreach (var routedEvent in new[] { TunnelEvent, BubbleEvent, DirectEvent })
                for (int source = 0; source < shape.Length; source++)
                    for (int handledAt = 0; handledAt < shape.Length; handledAt++)
                    {
                        var trees = Build(shape, routedEvent, handledAt);
                        var legacyArgs = new RoutedEventArgs(routedEvent);
                        var liveArgs = new RoutedEventArgs(routedEvent);

                        trees.Legacy[source].RaiseEvent(legacyArgs);
                        trees.Live[source].RaiseEvent(liveArgs);

                        comparisons++;
                        if (!trees.LegacyLog.SequenceEqual(trees.LiveLog))
                            mismatches.Add($"shape [{string.Join(",", shape)}], {routedEvent.Name} from node {source}, handled at {handledAt}: legacy [{string.Join(",", trees.LegacyLog)}] vs live [{string.Join(",", trees.LiveLog)}]");

                        // Live-only semantics (no archived counterpart): handlers registered without
                        // handledEventsToo run up to and including the element that set Handled.
                        int cut = trees.LiveLog.IndexOf(handledAt);
                        var expectedFiltered = cut < 0 ? trees.LiveLog : trees.LiveLog.Take(cut + 1).ToList();
                        Assert.Equal(expectedFiltered, trees.LiveFilteredLog);
                        Assert.Equal(cut >= 0, liveArgs.Handled);
                    }

        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void PreassignedOriginalSource_IsPreservedIdentically()
    {
        foreach (var shape in Shapes.Where(s => s.Length >= 2))
            foreach (var routedEvent in new[] { TunnelEvent, BubbleEvent, DirectEvent })
            {
                var trees = Build(shape, routedEvent, setHandledAt: null);
                int source = shape.Length - 1;
                int other = 0;

                var legacyArgs = new RoutedEventArgs(routedEvent, trees.Legacy[other]);
                var liveArgs = new RoutedEventArgs(routedEvent, trees.Live[other]);
                trees.Legacy[source].RaiseEvent(legacyArgs);
                trees.Live[source].RaiseEvent(liveArgs);

                Assert.Equal(Outcome(trees.LegacyLog, legacyArgs), Outcome(trees.LiveLog, liveArgs));
                Assert.Same(trees.Live[source], liveArgs.Source);
                Assert.Same(trees.Live[other], liveArgs.OriginalSource);
            }
    }

    // ------------------------------------------------------------------
    // Panel z-order
    // ------------------------------------------------------------------

    private sealed class TestLegacyPanel : LegacyPanel { }
    private sealed class TestPanel : Panel { }
    private sealed class Marker : UIElement { public int Id { get; init; } }

    private static (TestLegacyPanel Legacy, TestPanel Live) BuildPanels(int[] zIndexes)
    {
        var legacy = new TestLegacyPanel();
        var live = new TestPanel();
        for (int i = 0; i < zIndexes.Length; i++)
        {
            var a = new Marker { Id = i };
            Panel.SetZIndex(a, zIndexes[i]);
            legacy.AddChild(a);

            var b = new Marker { Id = i };
            Panel.SetZIndex(b, zIndexes[i]);
            live.AddChild(b);
        }
        return (legacy, live);
    }

    private static List<int> ZOrder(UIElement panel)
    {
        var order = new List<int>();
        for (int i = 0; i < panel.VisualChildrenCount; i++) order.Add(((Marker)panel.GetVisualChild(i)).Id);
        return order;
    }

    private static readonly int[][] ZHandPicked =
    {
        Array.Empty<int>(),
        new[] { 0 },
        new[] { 0, 0, 0 },
        new[] { 1, 2, 3 },
        new[] { 3, 2, 1 },
        new[] { 2, 1, 2, 1, 2, 1 },
        new[] { -1, 5, -1, 5, 0 },
        new[] { int.MaxValue, int.MinValue, 0, int.MaxValue, int.MinValue },
        Enumerable.Repeat(7, 33).ToArray(),
        Enumerable.Range(0, 40).Select(i => 40 - i).ToArray(),
        Enumerable.Range(0, 41).Select(i => i % 3).ToArray(),
    };

    private static void CompareZOrder(string name, int[] zIndexes, List<string> mismatches, ref int comparisons)
    {
        var (legacy, live) = BuildPanels(zIndexes);
        var legacyOrder = ZOrder(legacy);
        var liveOrder = ZOrder(live);
        // Reference: a stable ascending sort keeps insertion order among equal z-indexes.
        var stable = Enumerable.Range(0, zIndexes.Length).OrderBy(i => zIndexes[i]).ToList();

        comparisons++;
        if (!legacyOrder.SequenceEqual(liveOrder) || !legacyOrder.SequenceEqual(stable))
            mismatches.Add($"{name} z=[{string.Join(",", zIndexes)}]: legacy [{string.Join(",", legacyOrder)}] vs live [{string.Join(",", liveOrder)}] (stable reference [{string.Join(",", stable)}])");
    }

    [Fact]
    public void ZOrder_HandPicked_IsIdenticalAndStable()
    {
        var mismatches = new List<string>();
        int comparisons = 0;
        for (int i = 0; i < ZHandPicked.Length; i++) CompareZOrder($"hand-picked #{i}", ZHandPicked[i], mismatches, ref comparisons);
        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void ZOrder_SeededRandom_IsIdenticalAndStable()
    {
        var rng = new Random(0x2A1D);
        var mismatches = new List<string>();
        int comparisons = 0;

        for (int i = 0; i < 300; i++)
        {
            int count = rng.Next(0, 60);
            int range = rng.Next(3) == 0 ? 1000 : 3; // mostly small ranges so equal z-indexes are common
            var z = Enumerable.Range(0, count).Select(_ => rng.Next(-range, range + 1)).ToArray();
            CompareZOrder($"random #{i}", z, mismatches, ref comparisons);
        }

        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void ZOrder_AfterZIndexChangesAndRemovals_IsIdentical()
    {
        // LegacyPanel is not a Panel, so the UIElementCollection and ZIndex property-change hooks that
        // invalidate the live panel's sort cache never reach it; both panels are therefore
        // invalidated explicitly after each mutation.
        var rng = new Random(0x51A7);
        var mismatches = new List<string>();
        int comparisons = 0;

        for (int i = 0; i < 100; i++)
        {
            int count = rng.Next(2, 30);
            var z = Enumerable.Range(0, count).Select(_ => rng.Next(-2, 3)).ToArray();
            var (legacy, live) = BuildPanels(z);
            _ = ZOrder(legacy);
            _ = ZOrder(live);

            for (int step = 0; step < 4; step++)
            {
                if (legacy.Children.Count == 0) break;
                int index = rng.Next(legacy.Children.Count);
                if (rng.Next(2) == 0)
                {
                    int newZ = rng.Next(-2, 3);
                    Panel.SetZIndex(legacy.Children[index], newZ);
                    Panel.SetZIndex(live.Children[index], newZ);
                }
                else
                {
                    legacy.Children.RemoveAt(index);
                    live.Children.RemoveAt(index);
                }
                legacy.InvalidateZState();
                live.InvalidateZState();

                var legacyOrder = ZOrder(legacy);
                var liveOrder = ZOrder(live);
                comparisons++;
                if (!legacyOrder.SequenceEqual(liveOrder))
                    mismatches.Add($"mutation run #{i} step {step}: legacy [{string.Join(",", legacyOrder)}] vs live [{string.Join(",", liveOrder)}]");
            }
        }

        ParityAssert.NoMismatches(mismatches, comparisons);
    }

    [Fact]
    public void ZOrder_IndexOutOfRange_ThrowsIdentically()
    {
        var (legacy, live) = BuildPanels(new[] { 1, 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => legacy.GetVisualChild(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => live.GetVisualChild(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => legacy.GetVisualChild(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => live.GetVisualChild(-1));
    }
}
