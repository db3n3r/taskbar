using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Win10TaskbarOverlay.Interop;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.TaskButtons;

/// <summary>Keeps the buttons in step with the pinned apps and the open windows.</summary>
internal sealed class TaskList : IDisposable
{
    private const double CrowdedWidth = 80; // below this a labeled button is little more than its icon
    private const long SettlingMs = 10_000;
    private const uint Foreground = 0x0003, NameChange = 0x800C; // WinEvent types

    private readonly Settings _settings;
    private readonly List<AppGroup> _groups = new(); // pinned apps first, then the others in order of appearance
    private readonly Dictionary<IntPtr, TaskWindow> _windows = new();
    private readonly List<IntPtr> _hooks = new();
    private readonly WinEventProc _onEvent; // the field keeps the delegate alive for native code
    private readonly DispatcherTimer _refresh;
    private readonly RegistryWatcher _pinsWatcher;
    private double _availableWidth = double.PositiveInfinity;
    private int _iconPixels;

    public ObservableCollection<TaskItem> Items { get; } = new();

    /// <summary>The window with the focus, or the one behind a focused dialog.</summary>
    public TaskWindow? ActiveWindow
    {
        get
        {
            for (var hwnd = GetForegroundWindow(); hwnd != IntPtr.Zero; hwnd = GetWindow(hwnd, GW_OWNER))
            {
                if (_windows.TryGetValue(hwnd, out var window)) return IsIconic(hwnd) ? null : window;
            }
            return null;
        }
    }

    public TaskList(Dispatcher dispatcher, Settings settings, int iconPixels)
    {
        _settings = settings;
        _iconPixels = iconPixels;

        // Events come in bursts, so the first one schedules a refresh that covers those right after it.
        _refresh = new DispatcherTimer(TimeSpan.FromMilliseconds(80), DispatcherPriority.Normal, (_, _) => Refresh(), dispatcher);
        _refresh.Stop();
        _onEvent = OnWindowEvent;
        _pinsWatcher = new RegistryWatcher(PinnedApps.Key, dispatcher, () => { LoadPins(); Refresh(); });

        LoadPins();
        Refresh();

        const uint create = 0x8000, hide = 0x8003, cloaked = 0x8017, uncloaked = 0x8018;
        Hook(Foreground, Foreground);
        Hook(create, hide);
        Hook(NameChange, NameChange);
        Hook(cloaked, uncloaked);
    }

    /// <summary>The space for buttons, which decides when windows of the same app have to be combined.</summary>
    public void SetAvailableWidth(double width)
    {
        _availableWidth = width;
        UpdateItems();
    }

    /// <summary>Replaces the icons with ones made for another size.</summary>
    public void LoadIcons(int pixels)
    {
        if (pixels == _iconPixels) return;
        _iconPixels = pixels;
        foreach (var group in _groups) group.LoadIcon(pixels);
    }

    public void SetFlashing(IntPtr hwnd)
    {
        if (!_windows.TryGetValue(hwnd, out var window) || window == ActiveWindow) return;
        window.IsFlashing = true;
        UpdateItems();
    }

    public void Dispose()
    {
        foreach (var hook in _hooks) UnhookWinEvent(hook);
        _pinsWatcher.Dispose();
        _refresh.Stop();
    }

    private void Hook(uint first, uint last)
    {
        const uint outOfContext = 0;
        _hooks.Add(SetWinEventHook(first, last, IntPtr.Zero, _onEvent, 0, 0, outOfContext));
    }

    private void OnWindowEvent(IntPtr hook, uint type, IntPtr hwnd, int objectId, int childId, uint thread, uint time)
    {
        const int wholeWindow = 0;
        if (objectId != wholeWindow || childId != 0) return;

        bool known = _windows.TryGetValue(hwnd, out var window);
        if (type == Foreground)
        {
            UpdateItems();
        }
        else if (type == NameChange && known)
        {
            // Terminals can change their title many times a second, so this path avoids a full refresh.
            window!.Title = WindowText(hwnd);
            UpdateItems();
            return;
        }

        if (!known && GetAncestor(hwnd, GA_ROOT) != hwnd) return;
        if (!_refresh.IsEnabled) _refresh.Start();
    }

    private void LoadPins()
    {
        _groups.Clear();
        foreach (var pin in PinnedApps.Load())
        {
            var group = new AppGroup(pin);
            group.LoadIcon(_iconPixels);
            _groups.Add(group);
        }
        foreach (var window in _windows.Values) AddToGroup(window);
    }

    private void AddToGroup(TaskWindow window)
    {
        var group = _groups.Find(group => group.AppId.Equals(window.AppId, StringComparison.OrdinalIgnoreCase));
        if (group == null) _groups.Add(group = new AppGroup(window));
        group.Windows.Add(window);
        if (group.Icon == null) group.LoadIcon(_iconPixels);
    }

    private void Refresh()
    {
        _refresh.Stop();

        var open = new List<IntPtr>();
        EnumWindows((hwnd, _) =>
        {
            if (TaskWindow.BelongsOnTaskbar(hwnd)) open.Add(hwnd);
            return true;
        }, IntPtr.Zero);

        foreach (var window in _windows.Values.ToList())
        {
            // An app can change a window's identity shortly after opening it, which moves it to another group.
            bool settled = Environment.TickCount64 - window.FirstSeen > SettlingMs;
            if (open.Contains(window.Handle) && (settled || ShellItem.AppIdOfWindow(window.Handle) == window.AppId)) continue;
            _windows.Remove(window.Handle);
            foreach (var group in _groups) group.Windows.Remove(window);
        }

        // Windows are listed front to back; reversed, those already open at startup keep a stable order.
        foreach (var hwnd in Enumerable.Reverse(open))
        {
            if (_windows.TryGetValue(hwnd, out var known))
            {
                known.Title = WindowText(hwnd);
                continue;
            }
            var window = new TaskWindow(hwnd, ShellItem.AppIdOfWindow(hwnd));
            _windows.Add(hwnd, window);
            AddToGroup(window);
        }

        _groups.RemoveAll(group => !group.IsPinned && group.Windows.Count == 0);
        UpdateItems();
    }

    /// <summary>Rebuilds the buttons, reusing the ones that stay.</summary>
    public void UpdateItems()
    {
        var active = ActiveWindow;
        if (active != null) active.IsFlashing = false;

        var combined = GroupsToCombine();
        int index = 0;
        foreach (var group in _groups)
        {
            if (group.Windows.Count == 0)
            {
                Place($"pin:{group.AppId}", group, showLabel: false, []);
            }
            else if (combined.Contains(group))
            {
                Place($"app:{group.AppId}", group, showLabel: _settings.Combine != CombineMode.Always, group.Windows.ToList());
            }
            else
            {
                foreach (var window in group.Windows) Place($"window:{window.Handle}", group, showLabel: true, [window]);
            }
        }
        while (Items.Count > index) Items.RemoveAt(Items.Count - 1);

        void Place(string key, AppGroup group, bool showLabel, IReadOnlyList<TaskWindow> windows)
        {
            int current = index;
            while (current < Items.Count && (Items[current].Key != key || Items[current].Group != group || Items[current].ShowLabel != showLabel)) current++;
            if (current == Items.Count) Items.Insert(index, new TaskItem(key, group, showLabel));
            else if (current != index) Items.Move(current, index);
            Items[index].Update(windows, active);
            index++;
        }
    }

    private HashSet<AppGroup> GroupsToCombine()
    {
        if (_settings.Combine == CombineMode.Always) return _groups.ToHashSet();

        var combined = new HashSet<AppGroup>();
        if (_settings.Combine == CombineMode.Never) return combined;

        double crowded = Math.Min(CrowdedWidth, _settings.LabelWidth);
        int iconOnly = _groups.Count(group => group.Windows.Count == 0);
        int labeled = _groups.Sum(group => group.Windows.Count);
        foreach (var group in _groups.Where(group => group.Windows.Count > 1).OrderByDescending(group => group.Windows.Count))
        {
            if (TaskPanel.LabeledWidth(_availableWidth, _settings.ButtonWidth, _settings.LabelWidth, iconOnly, labeled) >= crowded) break;
            combined.Add(group);
            labeled -= group.Windows.Count - 1;
        }
        return combined;
    }

    private delegate void WinEventProc(IntPtr hook, uint type, IntPtr hwnd, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
}
