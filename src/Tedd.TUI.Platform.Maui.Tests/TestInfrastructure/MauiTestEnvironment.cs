using System.Runtime.CompilerServices;
using Microsoft.Maui.Dispatching;

namespace Tedd.TUI.Platform.Maui.Tests.TestInfrastructure;

/// <summary>
/// Makes MAUI bindable objects usable in a plain xunit process. On the plain <c>net10.0</c>
/// build of Microsoft.Maui there is no platform dispatcher, so <c>BindableObject.Dispatcher</c>
/// has nothing to find; this installs a synchronous <see cref="IDispatcherProvider"/> (the same
/// approach Microsoft.Maui.Controls.Core.UnitTests takes with its DispatcherProviderStub), which
/// also makes <c>TuiHostView</c>'s repaint marshalling run inline and deterministically.
/// </summary>
public static class MauiTestEnvironment
{
    private static readonly object Sync = new();
    private static bool _installed;

    [ModuleInitializer]
    internal static void Initialize() => Ensure();

    /// <summary>Idempotent; safe to call from any test.</summary>
    public static void Ensure()
    {
        lock (Sync)
        {
            if (_installed)
                return;
            DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
            _installed = true;
        }
    }

    private sealed class ImmediateDispatcherProvider : IDispatcherProvider
    {
        private readonly ImmediateDispatcher _dispatcher = new();
        public IDispatcher? GetForCurrentThread() => _dispatcher;
    }

    /// <summary>Runs every dispatched action inline (delays collapse to "now").</summary>
    private sealed class ImmediateDispatcher : IDispatcher
    {
        public bool IsDispatchRequired => false;

        public bool Dispatch(Action action)
        {
            action();
            return true;
        }

        public bool DispatchDelayed(TimeSpan delay, Action action)
        {
            action();
            return true;
        }

        public IDispatcherTimer CreateTimer() => new ManualTimer();
    }

    private sealed class ManualTimer : IDispatcherTimer
    {
        public TimeSpan Interval { get; set; }
        public bool IsRepeating { get; set; } = true;
        public bool IsRunning { get; private set; }
        public event EventHandler? Tick;
        public void Start() => IsRunning = true;
        public void Stop() => IsRunning = false;
        internal void Fire() => Tick?.Invoke(this, EventArgs.Empty);
    }
}
