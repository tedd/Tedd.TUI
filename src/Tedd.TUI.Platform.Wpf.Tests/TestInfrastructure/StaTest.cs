using System.Runtime.ExceptionServices;
using System.Windows.Threading;

namespace Tedd.TUI.Platform.Wpf.Tests.TestInfrastructure;

/// <summary>
/// Runs a test body on a dedicated STA thread that owns a WPF <see cref="Dispatcher"/>.
/// WPF elements are thread-affine and require STA, and xUnit's worker threads are MTA,
/// so every test that touches <c>TuiHostElement</c> goes through here. Exceptions
/// (assertion failures included) propagate to the calling xUnit thread unchanged.
/// </summary>
internal static class StaTest
{
    public static void Run(Action body) => Run<object?>(() =>
    {
        body();
        return null;
    });

    public static T Run<T>(Func<T> body)
    {
        T result = default!;
        ExceptionDispatchInfo? failure = null;

        var thread = new Thread(() =>
        {
            // Touching CurrentDispatcher creates the dispatcher for this thread; every
            // WPF object constructed by the body binds to it.
            var dispatcher = Dispatcher.CurrentDispatcher;
            try
            {
                result = body();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
            finally
            {
                try { dispatcher.InvokeShutdown(); } catch { /* best effort */ }
            }
        })
        {
            IsBackground = true,
            Name = "Tedd.TUI WPF test (STA)"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        failure?.Throw();
        return result;
    }

    /// <summary>
    /// Pumps the current thread's dispatcher until every operation queued at or above
    /// <paramref name="priority"/> has run. <c>TuiHostElement</c> coalesces TUI
    /// invalidations into a <see cref="DispatcherPriority.Render"/> callback, so pumping
    /// down to idle lets that callback (and WPF's own layout pass) execute.
    /// </summary>
    public static void Pump(DispatcherPriority priority = DispatcherPriority.ApplicationIdle)
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(priority, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
