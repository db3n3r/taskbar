using Microsoft.Win32;
using Win10TaskbarOverlay.Interop;

namespace Win10TaskbarOverlay.TaskButtons;

/// <summary>
/// The apps pinned to the Windows taskbar, in the user's order. Pinning or unpinning from the Start menu
/// updates the same registry value, so the bar follows it.
/// </summary>
internal static class PinnedApps
{
    public const string Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband";

    public static List<ShellItem> Load()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        var pins = new List<ShellItem>();
        if (key?.GetValue("Favorites") is not byte[] data) return pins;

        // A sequence of [0][length][shell id list], ended by 0xFF.
        const byte entryMarker = 0;
        const int headerSize = 5;
        int position = 0;
        while (position + headerSize <= data.Length && data[position] == entryMarker)
        {
            int length = BitConverter.ToInt32(data, position + 1);
            position += headerSize;
            if (length <= 0 || position + length > data.Length) break;
            if (ShellItem.FromPidl(data[position..(position + length)]) is { } item) pins.Add(item);
            position += length;
        }
        return pins;
    }
}
