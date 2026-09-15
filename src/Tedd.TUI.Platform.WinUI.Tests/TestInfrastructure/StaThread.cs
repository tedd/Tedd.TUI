namespace Tedd.TUI.Platform.WinUI.Tests.TestInfrastructure;

/// <summary>
/// Runs an action on a fresh single-threaded-apartment thread, the apartment type a WinUI
/// UI thread has. Returns the exception the action threw, if any.
/// </summary>
internal static class StaThread
{
    public static Exception? Run(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        return failure;
    }
}
