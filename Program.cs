using Win10TaskbarOverlay.Explorer;

namespace Win10TaskbarOverlay;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (Watchdog.TryRun(args)) return 0;

        // The wait covers a restart right after a forced kill, while the watchdog is still restoring things.
        using var instance = TryAcquireInstance(TimeSpan.FromSeconds(3));
        if (instance == null) return 0;

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }

    /// <summary>Returns the single-instance mutex, or null while another overlay is running.</summary>
    internal static Mutex? TryAcquireInstance(TimeSpan timeout)
    {
        var mutex = new Mutex(false, @"Local\Win10TaskbarOverlay");
        try
        {
            if (mutex.WaitOne(timeout)) return mutex;
        }
        catch (AbandonedMutexException)
        {
            return mutex; // the previous owner was killed; the mutex is ours now
        }
        mutex.Dispose();
        return null;
    }
}
