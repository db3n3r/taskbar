using System.Windows.Media;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.Tray;

/// <summary>An app's icon in the notification area.</summary>
internal sealed class TrayIcon(NotifyIconId id, TrayHost host) : ObservableObject
{
    private ImageSource? _image;
    private string _tip = "";
    private uint _callbackMessage;

    public NotifyIconId Id { get; } = id;
    public IntPtr Hwnd { get; private set; }
    public uint Uid { get; private set; }

    /// <summary>Version of the callback protocol the app asked for: 0, 3 or 4.</summary>
    public uint Version { get; private set; }
    public bool IsHidden { get; private set; }

    public ImageSource? Image { get => _image; private set => Set(ref _image, value); }
    public string Tip { get => _tip; private set => Set(ref _tip, value); }

    public void Apply(NotifyIconMessage message)
    {
        Hwnd = message.Hwnd;
        Uid = message.Uid;
        if (message.CallbackMessage is uint callback) _callbackMessage = callback;
        if (message.HasImage) Image = message.Image;
        if (message.Tip != null) Tip = message.Tip;
        if (message.IsHidden is bool hidden) IsHidden = hidden;
        if (message.Version is uint version) Version = version;
    }

    /// <summary>Tells the host where the icon is, for apps that open their own flyout next to it.</summary>
    public void SetBounds(RECT bounds) => host.SetIconBounds(Id, bounds);

    /// <summary>Notifies the app about mouse input on its icon, in the format it registered for.</summary>
    public void Send(uint mouseMessage)
    {
        if (_callbackMessage == 0) return;

        // The app needs the foreground to show a menu that closes when the user clicks elsewhere.
        AllowSetForegroundWindow((int)ProcessId(Hwnd));

        if (Version == 4)
        {
            GetCursorPos(out var cursor);
            SendNotifyMessage(Hwnd, _callbackMessage, TrayHost.Pack(cursor.X, cursor.Y), TrayHost.Pack((int)mouseMessage, (int)Uid));
        }
        else
        {
            SendNotifyMessage(Hwnd, _callbackMessage, (IntPtr)Uid, (IntPtr)mouseMessage);
        }
    }
}
