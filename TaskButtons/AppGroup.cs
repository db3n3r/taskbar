using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using Win10TaskbarOverlay.Interop;

namespace Win10TaskbarOverlay.TaskButtons;

/// <summary>An app on the bar: pinned, running, or both.</summary>
internal sealed class AppGroup : ObservableObject
{
    private readonly ShellItem? _item;
    private readonly bool _usesWindowIcon;
    private ImageSource? _icon;

    public string AppId { get; }
    public bool IsPinned { get; }
    public string Name { get; }
    public List<TaskWindow> Windows { get; } = new();

    /// <summary>The icon on the bar. See <see cref="LoadIcon"/>.</summary>
    public ImageSource? Icon { get => _icon; private set => Set(ref _icon, value); }

    public AppGroup(ShellItem pin)
    {
        _item = pin;
        IsPinned = true;
        AppId = pin.AppId;
        Name = pin.DisplayName;
    }

    public AppGroup(TaskWindow window)
    {
        AppId = window.AppId;
        var program = Win32.ProcessPath(Win32.ProcessId(window.Handle));
        _item = ShellItem.FromApp(AppId, program);

        bool isPackaged = AppId.Contains('!');
        Name = (isPackaged ? _item?.DisplayName : Description(program)) ?? window.Title;
        _usesWindowIcon = !isPackaged;
    }

    /// <summary>Gets the icon made for a size in pixels. Shown at exactly that size it stays sharp.</summary>
    public ImageSource? GetIcon(int size) => (_usesWindowIcon ? Windows.FirstOrDefault()?.GetIcon(size) : null) ?? _item?.GetIcon(size);

    public void LoadIcon(int size) => Icon = GetIcon(size);

    /// <summary>Starts the app, or opens another window of it.</summary>
    public void Launch() => _item?.Open();

    private static string? Description(string program)
    {
        if (!File.Exists(program)) return null;
        var description = FileVersionInfo.GetVersionInfo(program).FileDescription;
        return string.IsNullOrWhiteSpace(description) ? Path.GetFileNameWithoutExtension(program) : description;
    }
}
