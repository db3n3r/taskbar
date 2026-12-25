using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Win32;
using Win10TaskbarOverlay.Interop;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.Tray;

/// <summary>
/// The icons registered with <see cref="TrayHost"/>, split like in Windows: the ones the user chose to always
/// show, and the ones behind the "show hidden icons" arrow. The choice comes from the Windows settings.
/// </summary>
internal sealed class TrayIcons : IDisposable
{
    private const string SettingsKey = @"Control Panel\NotifyIconSettings";

    /// <summary>Explorer's volume, network, power and notification icons. The bar draws its own.</summary>
    private static readonly HashSet<Guid> SystemIcons =
    [
        new("7820ae73-23e3-4229-82c1-e41cb67d5b9c"), new("7820ae74-23e3-4229-82c1-e41cb67d5b9c"),
        new("7820ae75-23e3-4229-82c1-e41cb67d5b9c"), new("7820ae76-23e3-4229-82c1-e41cb67d5b9c")
    ];

    private readonly Dictionary<NotifyIconId, TrayIcon> _icons = new();
    private readonly RegistryWatcher _settings;

    public TrayHost Host { get; } = new();
    public ObservableCollection<TrayIcon> Visible { get; } = new();
    public ObservableCollection<TrayIcon> Overflow { get; } = new();

    public TrayIcons(Dispatcher dispatcher)
    {
        Host.IconMessage += message => dispatcher.BeginInvoke(() => OnIconMessage(message));
        _settings = new RegistryWatcher(SettingsKey, dispatcher, () =>
        {
            foreach (var icon in _icons.Values) Place(icon);
        });
    }

    /// <summary>Drops icons whose app ended without removing them.</summary>
    public void RemoveOrphans()
    {
        foreach (var icon in _icons.Values.Where(icon => !IsWindow(icon.Hwnd)).ToList()) Remove(icon);
    }

    public void Dispose()
    {
        _settings.Dispose();
        Host.Dispose();
    }

    private void OnIconMessage(NotifyIconMessage message)
    {
        if (SystemIcons.Contains(message.Id.Guid)) return;

        _icons.TryGetValue(message.Id, out var icon);
        if (message.IsDelete)
        {
            if (icon != null) Remove(icon);
            return;
        }

        if (icon == null) _icons.Add(message.Id, icon = new TrayIcon(message.Id, Host));
        icon.Apply(message);
        Place(icon);
    }

    private void Remove(TrayIcon icon)
    {
        _icons.Remove(icon.Id);
        Host.Forget(icon.Id);
        Visible.Remove(icon);
        Overflow.Remove(icon);
    }

    private void Place(TrayIcon icon)
    {
        var target = icon.IsHidden || icon.Image == null ? null : IsAlwaysShown(icon) ? Visible : Overflow;
        foreach (var list in new[] { Visible, Overflow })
        {
            if (list != target) list.Remove(icon);
            else if (!list.Contains(icon)) list.Add(icon);
        }
    }

    private static bool IsAlwaysShown(TrayIcon icon)
    {
        var path = ProcessPath(ProcessId(icon.Hwnd));
        using var settings = Registry.CurrentUser.OpenSubKey(SettingsKey);
        foreach (var name in settings?.GetSubKeyNames() ?? [])
        {
            using var entry = settings!.OpenSubKey(name);
            if (entry?.GetValue("IsPromoted") is not 1) continue;
            if (entry.GetValue("ExecutablePath") is not string saved || !ExpandKnownFolder(saved).Equals(path, StringComparison.OrdinalIgnoreCase)) continue;

            bool sameIcon = entry.GetValue("IconGuid") is string guid
                ? Guid.TryParse(guid, out var parsed) && parsed == icon.Id.Guid
                : entry.GetValue("UID") is int uid && unchecked((uint)uid) == icon.Uid;
            if (sameIcon) return true;
        }
        return false;
    }

    /// <summary>Paths are stored like "{6D809377-...}\OpenVPN\bin\openvpn-gui.exe", where the GUID is a known folder.</summary>
    private static string ExpandKnownFolder(string path)
    {
        int end = path.IndexOf('}');
        if (!path.StartsWith('{') || end < 0 || !Guid.TryParse(path[..(end + 1)], out var folder)) return path;
        if (SHGetKnownFolderPath(ref folder, 0, IntPtr.Zero, out var pointer) != 0) return path;
        try
        {
            return Marshal.PtrToStringUni(pointer) + path[(end + 1)..];
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);
}
