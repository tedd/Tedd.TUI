using System;
using System.Collections.Generic;
using Tedd.TUI;

namespace Tedd.TUI.Archive;

// Legacy implementation for benchmarking purposes
public class UIElementLegacy : UIElement
{
    // A copy of the old RaiseEvent logic
    public new void RaiseEvent(RoutedEventArgs e)
    {
        if (e == null) throw new ArgumentNullException(nameof(e));

        e.Source = this;
        if (e.OriginalSource == null) e.OriginalSource = this;

        // Build Route
        var route = new List<UIElement>();
        var current = (UIElement)this;
        while (current != null)
        {
            route.Add(current);
            current = current.Parent;
        }

        // Tunnel Phase (Root -> Source)
        if (e.RoutedEvent.RoutingStrategy == RoutingStrategy.Tunnel)
        {
            for (int i = route.Count - 1; i >= 0; i--)
            {
                // The original code called route[i].InvokeHandler(e); InvokeHandler is private on
                // UIElement. The archive keeps the route walk (the part that was optimized) and
                // replaces the handler dispatch with an overridable no-op hook, so the benchmark
                // measures the allocation only and the parity tests can observe the visiting order.
                InvokeHandlerMock(route[i], e);
            }
        }
        // Bubble Phase (Source -> Root)
        else if (e.RoutedEvent.RoutingStrategy == RoutingStrategy.Bubble)
        {
            for (int i = 0; i < route.Count; i++)
            {
                InvokeHandlerMock(route[i], e);
            }
        }
        else // Direct
        {
            InvokeHandlerMock(this, e);
        }
    }

    /// <summary>
    /// Stands in for the private <c>UIElement.InvokeHandler</c> the original code invoked on each
    /// element of the route. No-op by default so the benchmark stays fair; overridden by
    /// <c>RaiseEventParityTests</c> to record the visiting order.
    /// </summary>
    protected virtual void InvokeHandlerMock(UIElement target, RoutedEventArgs e)
    {
        // Dummy mock for InvokeHandler so it's a fair test.
    }
}
