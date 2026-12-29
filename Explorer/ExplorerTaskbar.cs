using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.Explorer;

/// <summary>
/// Hides Explorer's own taskbar while the overlay runs and puts everything back afterwards.
/// Two Windows settings change meanwhile: auto-hide (otherwise the hidden bar keeps reserving its 48 px)
/// and the alignment (so Start opens on the left). The user's values are saved to disk first, which lets the
/// watchdog, or the next run, restore them even if this process is killed.
/// </summary>
internal static class ExplorerTaskbar
{
    private const string AdvancedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string AlignmentValue = "TaskbarAl";
    private const int AlignLeft = 0;
    private const int AutoHide = 1;

    private static readonly string SavedPath = Path.Combine(AppContext.BaseDirectory, "taskbar-original.json");

    private sealed record SavedSettings(int State, int? Alignment);

    public static bool NeedsRestore => File.Exists(SavedPath);

    /// <summary>Explorer's Shell_TrayWnd. TrayHost owns a window of the same class, which has to be skipped.</summary>
    public static IntPtr FindWindow()
    {
        var hwnd = IntPtr.Zero;
        while ((hwnd = FindWindowEx(IntPtr.Zero, hwnd, "Shell_TrayWnd", null)) != IntPtr.Zero)
        {
            if (ProcessId(hwnd) != Environment.ProcessId) return hwnd;
        }
        return IntPtr.Zero;
    }

    public static void TakeOver()
    {
        // If the file is already there, a previous run was killed: it holds the user's values, the live ones are ours.
        if (!NeedsRestore)
        {
            var current = new SavedSettings(AppBar.GetTaskbarState(FindWindow()), ReadAlignment());
            File.WriteAllText(SavedPath, JsonSerializer.Serialize(current));
        }
        WriteAlignment(AlignLeft);
        AppBar.SetTaskbarState(FindWindow(), AutoHide);
        Hide();
    }

    public static void Hide()
    {
        var hwnd = FindWindow();
        if (hwnd != IntPtr.Zero && IsWindowVisible(hwnd)) ShowWindowAsync(hwnd, SW_HIDE);
    }

    public static void Restore()
    {
        if (!NeedsRestore) return;
        var saved = ReadSaved();
        var hwnd = FindWindow();
        AppBar.SetTaskbarState(hwnd, saved.State);
        WriteAlignment(saved.Alignment);
        ShowWindow(hwnd, SW_SHOWNA);
        File.Delete(SavedPath);
    }

    /// <summary>A damaged file must not keep the taskbar hidden, so it falls back to the Windows defaults.</summary>
    private static SavedSettings ReadSaved()
    {
        try
        {
            if (JsonSerializer.Deserialize<SavedSettings>(File.ReadAllText(SavedPath)) is { } saved) return saved;
        }
        catch (JsonException)
        {
            // The computer may have been turned off while the file was being written.
        }
        return new SavedSettings(State: 0, Alignment: null);
    }

    private static int? ReadAlignment()
    {
        using var key = Registry.CurrentUser.OpenSubKey(AdvancedKey);
        return key?.GetValue(AlignmentValue) as int?;
    }

    private static void WriteAlignment(int? value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(AdvancedKey);
        if (value is int alignment) key.SetValue(AlignmentValue, alignment, RegistryValueKind.DWord);
        else key.DeleteValue(AlignmentValue, throwOnMissingValue: false);
    }
}
