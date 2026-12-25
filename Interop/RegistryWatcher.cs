using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Win10TaskbarOverlay.Interop;

/// <summary>Calls back on the UI thread whenever something under an HKCU key changes.</summary>
internal sealed class RegistryWatcher : IDisposable
{
    private readonly RegistryKey? _key;
    private readonly AutoResetEvent _changed = new(false);
    private readonly RegisteredWaitHandle? _wait;

    public RegistryWatcher(string path, Dispatcher dispatcher, Action callback)
    {
        _key = Registry.CurrentUser.OpenSubKey(path);
        if (_key == null) return;

        _wait = ThreadPool.RegisterWaitForSingleObject(_changed, (_, _) =>
        {
            Arm();
            dispatcher.BeginInvoke(callback);
        }, null, Timeout.Infinite, executeOnlyOnce: false);
        Arm();
    }

    private void Arm()
    {
        const uint changeName = 1, changeValue = 4, threadAgnostic = 0x10000000;
        RegNotifyChangeKeyValue(_key!.Handle, true, changeName | changeValue | threadAgnostic, _changed.SafeWaitHandle, true);
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _key?.Dispose();
        _changed.Dispose();
    }

    [DllImport("advapi32.dll")]
    private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, uint filter, SafeWaitHandle signal, bool asynchronous);
}
