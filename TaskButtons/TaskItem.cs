namespace Win10TaskbarOverlay.TaskButtons;

/// <summary>One button on the bar. Stands for a pinned app, a single window, or all windows of an app.</summary>
internal sealed class TaskItem(string key, AppGroup group, bool showLabel) : ObservableObject
{
    private string _label = group.Name;
    private bool _isRunning, _isActive, _isGroup, _isFlashing;

    public string Key { get; } = key;
    public AppGroup Group { get; } = group;
    public bool ShowLabel { get; } = showLabel;
    public IReadOnlyList<TaskWindow> Windows { get; private set; } = [];

    public string Label { get => _label; private set => Set(ref _label, value); }
    public bool IsRunning { get => _isRunning; private set => Set(ref _isRunning, value); }
    public bool IsGroup { get => _isGroup; private set => Set(ref _isGroup, value); }
    public bool IsActive { get => _isActive; private set => Set(ref _isActive, value); }
    public bool IsFlashing { get => _isFlashing; private set => Set(ref _isFlashing, value); }

    public void Update(IReadOnlyList<TaskWindow> windows, TaskWindow? activeWindow)
    {
        Windows = windows;
        IsRunning = windows.Count > 0;
        IsGroup = windows.Count > 1;
        Label = windows.Count == 1 ? windows[0].Title : Group.Name;
        IsActive = windows.Any(window => window == activeWindow);
        IsFlashing = windows.Any(window => window.IsFlashing);
    }
}
