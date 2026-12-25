using System.Diagnostics;

namespace Win10TaskbarOverlay.Explorer;

/// <summary>
/// A second copy of this program that waits for the overlay to end. A forced kill gives the overlay no chance
/// to clean up, so the watchdog brings Explorer's taskbar back in its place.
/// </summary>
internal static class Watchdog
{
    private const string Launch = "--launch-watchdog", Watch = "--watchdog";

    /// <summary>
    /// Goes through a short-lived intermediate process so the watchdog is not a child of the overlay:
    /// Task Manager's "End task" also ends child processes.
    /// </summary>
    public static void Start() => Run(Launch, Environment.ProcessId.ToString());

    /// <summary>Handles the watchdog command lines. Returns false for a normal start.</summary>
    public static bool TryRun(string[] args)
    {
        switch (args)
        {
            case [Launch, var pid]:
                Run(Watch, pid);
                return true;
            case [Watch, var pid]:
                WaitAndRestore(int.Parse(pid));
                return true;
            default:
                return false;
        }
    }

    private static void WaitAndRestore(int overlayPid)
    {
        try
        {
            using var overlay = Process.GetProcessById(overlayPid);
            overlay.WaitForExit();
        }
        catch (ArgumentException)
        {
            // Already gone.
        }

        if (!ExplorerTaskbar.NeedsRestore) return;

        // If a new overlay took over in the meantime, the taskbar must stay hidden.
        using var instance = Program.TryAcquireInstance(TimeSpan.FromMilliseconds(500));
        if (instance != null) ExplorerTaskbar.Restore();
    }

    private static void Run(params string[] args)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        Process.Start(start)?.Dispose();
    }
}
