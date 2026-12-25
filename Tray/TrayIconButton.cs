using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay.Tray;

/// <summary>Draws a <see cref="TrayIcon"/> and turns mouse input into the messages its app expects.</summary>
public sealed class TrayIconButton : Button
{
    private const uint WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203,
        WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205, WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_CONTEXTMENU = 0x7B;
    private const uint NIN_SELECT = WM_USER;

    private bool _downSent;

    private TrayIcon Icon => (TrayIcon)DataContext;

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        var topLeft = PointToScreen(new Point(0, 0));
        var bottomRight = PointToScreen(new Point(ActualWidth, ActualHeight));
        Icon.SetBounds(new RECT { Left = (int)topLeft.X, Top = (int)topLeft.Y, Right = (int)bottomRight.X, Bottom = (int)bottomRight.Y });
        Icon.Send(WM_MOUSEMOVE);
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        switch (e.ChangedButton)
        {
            case MouseButton.Left:
                _downSent = true;
                Icon.Send(e.ClickCount == 2 ? WM_LBUTTONDBLCLK : WM_LBUTTONDOWN);
                break;
            case MouseButton.Right:
                Icon.Send(WM_RBUTTONDOWN);
                break;
            case MouseButton.Middle:
                Icon.Send(WM_MBUTTONDOWN);
                break;
        }
    }

    protected override void OnClick()
    {
        base.OnClick();
        if (!_downSent) Icon.Send(WM_LBUTTONDOWN); // clicked without a mouse, e.g. by an accessibility tool
        _downSent = false;
        Icon.Send(WM_LBUTTONUP);
        if (Icon.Version >= 3) Icon.Send(NIN_SELECT);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        switch (e.ChangedButton)
        {
            case MouseButton.Right:
                Icon.Send(WM_RBUTTONUP);
                if (Icon.Version >= 3) Icon.Send(WM_CONTEXTMENU);
                e.Handled = true; // the app shows its own menu, not the bar's
                break;
            case MouseButton.Middle:
                Icon.Send(WM_MBUTTONUP);
                break;
        }
    }
}
