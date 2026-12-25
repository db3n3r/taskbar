using System.IO;
using System.Windows;

namespace Win10TaskbarOverlay;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Restoring Explorer's taskbar after a crash is the watchdog's job; this only records what went wrong.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "errors.log"), $"{DateTime.Now:s} {args.ExceptionObject}\n\n");
        base.OnStartup(e);
        Theme.ApplyAccent(Resources);
    }
}
