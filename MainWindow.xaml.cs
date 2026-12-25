using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Win10TaskbarOverlay.Explorer;
using Win10TaskbarOverlay.Flyouts;
using Win10TaskbarOverlay.Interop;
using Win10TaskbarOverlay.TaskButtons;
using Win10TaskbarOverlay.Tray;
using static Win10TaskbarOverlay.Interop.Win32;

namespace Win10TaskbarOverlay;

public partial class MainWindow : Window
{
    private readonly uint _shellHook = RegisterWindowMessage("SHELLHOOK");
    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly Settings _settings = Settings.Load();
    private readonly TrayIcons _trayIcons;
    private readonly TaskList _tasks;
    private readonly Volume _volume = new();
    private readonly Network _network;
    private readonly RegistryWatcher _accentWatcher;

    // Created in the constructor: WPF takes the first window created as the main one, the one that ends the app.
    private readonly CalendarFlyout _calendar;
    private readonly ThumbnailFlyout _thumbnails;
    private readonly OverflowFlyout _overflow;
    private readonly VolumeFlyout _volumeFlyout;

    private readonly DispatcherTimer _tick, _openThumbnails, _closeThumbnails, _settingsSettled;
    private SettingsWindow? _settingsWindow;
    private FrameworkElement? _hoveredTask;
    private ContextMenu? _openMenu;
    private AppBar _appBar = null!;
    private IntPtr _hwnd, _explorerTaskbar, _focusBeforeMenu;

    public MainWindow()
    {
        InitializeComponent();

        _trayIcons = new TrayIcons(Dispatcher);
        _tasks = new TaskList(Dispatcher, _settings, this.ToPixels(_settings.IconSize));
        _network = new Network(Dispatcher);
        _calendar = new CalendarFlyout();
        _thumbnails = new ThumbnailFlyout();
        _overflow = new OverflowFlyout(_trayIcons.Overflow);
        _volume.Refresh();
        _volumeFlyout = new VolumeFlyout(_volume);
        _accentWatcher = new RegistryWatcher(Theme.AccentKey, Dispatcher, () => Theme.ApplyAccent(Application.Current.Resources));

        TaskButtons.ItemsSource = _tasks.Items;
        TaskButtons.SizeChanged += (_, e) => _tasks.SetAvailableWidth(e.NewSize.Width);
        TrayButtons.ItemsSource = _trayIcons.Visible;
        NetworkButton.DataContext = _network;
        VolumeButton.DataContext = _volume;

        _trayIcons.Overflow.CollectionChanged += (_, _) => UpdateOverflowButton();
        UpdateOverflowButton();

        ApplySettings();
        _settingsSettled = CreateTimer(300, () => { FitToScreen(); _settings.Save(); });
        _settings.PropertyChanged += (_, _) =>
        {
            ApplySettings();
            _settingsSettled.Stop();
            _settingsSettled.Start();
        };

        ConnectFlyout(OverflowButton, _overflow, _overflow.ShowIcons);
        ConnectFlyout(VolumeButton, _volumeFlyout, _volumeFlyout.ShowAbove);
        ConnectFlyout(ClockButton, _calendar, _calendar.ShowToday);

        _openThumbnails = CreateTimer(400, OpenThumbnails);
        _closeThumbnails = CreateTimer(250, () => _thumbnails.Hide());
        _thumbnails.MouseEnter += (_, _) => _closeThumbnails.Stop();
        _thumbnails.MouseLeave += (_, _) => _closeThumbnails.Start();

        _tick = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Normal, (_, _) => OnTick(), Dispatcher);
    }

    private DispatcherTimer CreateTimer(int milliseconds, Action action)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); action(); };
        return timer;
    }

    // ---- Window and docking ----

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;

        // Not in Alt+Tab, and clicking the bar leaves the user's window focused, as with the real taskbar.
        AddExtendedStyle(_hwnd, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, remove: WS_EX_APPWINDOW);
        HwndSource.FromHwnd(_hwnd).AddHook(OnMessage);
        RegisterShellHookWindow(_hwnd);

        Watchdog.Start(); // before anything it may have to undo
        ExplorerTaskbar.TakeOver();
        _explorerTaskbar = ExplorerTaskbar.FindWindow();
        _appBar = new AppBar(_hwnd);
        _appBar.Register();
        Dock();
        _trayIcons.Host.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _tick.Stop();
        _tasks.Dispose();
        _network.Dispose();
        _accentWatcher.Dispose();
        _trayIcons.Dispose();
        _appBar.Unregister();
        ExplorerTaskbar.Restore();
        base.OnClosed(e);
    }

    private RECT BarBounds()
    {
        var monitor = PrimaryMonitorBounds();
        return monitor with { Top = monitor.Bottom - this.ToPixels(_settings.BarHeight) };
    }

    private void MoveTo(RECT bounds) =>
        SetWindowPos(_hwnd, IntPtr.Zero, bounds.Left, bounds.Top, bounds.Width, bounds.Height, SWP_NOACTIVATE | SWP_NOZORDER);

    /// <summary>Takes the bar's place at the bottom of the screen, which makes maximized windows resize.</summary>
    private void Dock()
    {
        var bounds = BarBounds();
        _trayIcons.Host.YieldToExplorer(() => _appBar.Reserve(bounds));
        MoveTo(bounds);
        _trayIcons.Host.SetBarBounds(bounds);
    }

    private void FitToScreen()
    {
        Dock();
        _tasks.LoadIcons(this.ToPixels(_settings.IconSize));
    }

    private IntPtr OnMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int mouseActivate = 0x0021, displayChange = 0x007E, dpiChanged = 0x02E0;
        const int noActivate = 3;
        switch (message)
        {
            case mouseActivate:
                handled = true;
                return noActivate;
            case displayChange or dpiChanged:
                Dispatcher.BeginInvoke(FitToScreen);
                return IntPtr.Zero;
        }

        if ((uint)message == AppBar.CallbackMessage) OnAppBarMessage((int)wParam, lParam != IntPtr.Zero);
        else if ((uint)message == _shellHook) OnShellHook((int)wParam, lParam);
        else if ((uint)message == _taskbarCreated) OnTaskbarCreated();
        return IntPtr.Zero;
    }

    private void OnAppBarMessage(int notification, bool flag)
    {
        switch (notification)
        {
            case AppBar.PositionChanged:
                Dock();
                break;
            case AppBar.FullscreenApp:
                // Games and full-screen videos go over the bar. Dock() leaves this order alone: it also runs meanwhile.
                SetWindowPos(_hwnd, flag ? HWND_BOTTOM : HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                break;
        }
    }

    private void OnShellHook(int code, IntPtr hwnd)
    {
        const int flash = 0x8006;
        if (code == flash) _tasks.SetFlashing(hwnd);
    }

    /// <summary>Explorer restarted, so its new taskbar has to be hidden and our space reserved again.</summary>
    private void OnTaskbarCreated()
    {
        var current = ExplorerTaskbar.FindWindow();
        if (current == _explorerTaskbar) return; // our own broadcast from TrayHost
        _explorerTaskbar = current;
        _trayIcons.Host.YieldToExplorer(() =>
        {
            ExplorerTaskbar.TakeOver();
            _appBar.Register();
        });
        Dock();
    }

    private void OnTick()
    {
        UpdateClock();
        _volume.Refresh();
        _trayIcons.RemoveOrphans();
        ExplorerTaskbar.Hide(); // Explorer brings its bar back on some events
    }

    // ---- Settings ----

    /// <summary>
    /// Shows the current settings at once. What is slow or affects other windows waits until the user
    /// stops changing them: see FitToScreen.
    /// </summary>
    private void ApplySettings()
    {
        Resources["IconSize"] = (double)_settings.IconSize;
        Resources["IconMargin"] = new Thickness(_settings.IconSpacing, 0, _settings.IconSpacing, 0);
        Resources["ButtonWidth"] = (double)_settings.ButtonWidth;
        Resources["LabelWidth"] = (double)_settings.LabelWidth;
        Resources["GlyphSize"] = _settings.IconSize switch { <= 24 => 16.0, <= 32 => 20.0, _ => 24.0 }; // the icon font is sharp at these sizes
        Theme.ApplyBarColor(Resources, _settings.BarColor, _settings.Transparency);

        SetVisible(SearchBox, _settings.Search == SearchMode.Box);
        SetVisible(SearchIcon, _settings.Search == SearchMode.Icon);
        SetVisible(TaskViewButton, _settings.ShowTaskView);
        SetVisible(NetworkButton, _settings.ShowNetwork);
        SetVisible(VolumeButton, _settings.ShowVolume);
        SetVisible(ClockButton, _settings.ShowClock);
        SetVisible(NotificationsButton, _settings.ShowNotifications);

        UpdateClock();
        _tasks.UpdateItems();
        if (_hwnd != IntPtr.Zero) MoveTo(BarBounds());
    }

    private static void SetVisible(UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;

    private void OpenSettings()
    {
        if (_settingsWindow == null)
        {
            _settingsWindow = new SettingsWindow(_settings);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    // ---- Buttons on the left ----

    private void OnStartClick(object sender, RoutedEventArgs e) => PressKeys(VK_LWIN);

    private void OnStartRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        PressKeys(VK_LWIN, (byte)'X');
    }

    private void OnSearchClick(object sender, RoutedEventArgs e) => PressKeys(VK_LWIN, (byte)'S');

    private void OnTaskViewClick(object sender, RoutedEventArgs e) => PressKeys(VK_LWIN, VK_TAB);

    // ---- Task buttons ----

    private static TaskItem ItemOf(object sender) => (TaskItem)((FrameworkElement)sender).DataContext;

    private void OnTaskClick(object sender, RoutedEventArgs e)
    {
        var item = ItemOf(sender);
        _openThumbnails.Stop();
        if (item.Windows.Count > 1)
        {
            if (_thumbnails.IsVisible && _thumbnails.Item == item) _thumbnails.Hide();
            else _thumbnails.ShowWindows(item, BoundsOf((FrameworkElement)sender));
            return;
        }

        _thumbnails.Hide();
        if (item.Windows.Count == 0) item.Group.Launch();
        else if (item.Windows[0] == _tasks.ActiveWindow) item.Windows[0].Minimize();
        else item.Windows[0].Activate();
    }

    private void OnTaskMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle) return;
        _thumbnails.Hide();
        ItemOf(sender).Group.Launch();
    }

    private void OnTaskRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _openThumbnails.Stop();
        _thumbnails.Hide();

        var item = ItemOf(sender);
        var menu = new ContextMenu();
        AddItem(menu, item.Group.Name, item.Group.Launch).Icon = new Image { Source = item.Group.GetIcon(this.ToPixels(16)), Width = 16, Height = 16 };
        if (item.Windows.Count > 0)
        {
            menu.Items.Add(new Separator());
            AddItem(menu, item.Windows.Count == 1 ? "Fechar janela" : "Fechar todas as janelas", () =>
            {
                foreach (var window in item.Windows) window.Close();
            });
        }
        OpenMenu(menu, (UIElement)sender);
    }

    private void OnTaskMouseEnter(object sender, MouseEventArgs e)
    {
        _closeThumbnails.Stop();
        _hoveredTask = (FrameworkElement)sender;
        if (_thumbnails.IsVisible) OpenThumbnails();
        else _openThumbnails.Start();
    }

    private void OnTaskMouseLeave(object sender, MouseEventArgs e)
    {
        _openThumbnails.Stop();
        _closeThumbnails.Start();
    }

    private void OpenThumbnails()
    {
        if (_hoveredTask is not { IsMouseOver: true } button) return;
        var item = ItemOf(button);
        if (item.Windows.Count == 0) _thumbnails.Hide();
        else if (!_thumbnails.IsVisible || _thumbnails.Item?.Group != item.Group) _thumbnails.ShowWindows(item, BoundsOf(button));
    }

    // ---- Notification area ----

    private void UpdateOverflowButton() => SetVisible(OverflowButton, _trayIcons.Overflow.Count > 0);

    private void OnNetworkClick(object sender, RoutedEventArgs e) => Open("ms-availablenetworks:");

    private void OnNetworkRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var menu = new ContextMenu();
        AddItem(menu, "Abrir configurações de Rede e Internet", () => Open("ms-settings:network-status"));
        OpenMenu(menu, NetworkButton);
    }

    private void OnVolumeWheel(object sender, MouseWheelEventArgs e) => _volume.SetLevel(_volume.Level + Math.Sign(e.Delta) * 2);

    private void OnVolumeRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var menu = new ContextMenu();
        AddItem(menu, "Abrir Mixer de volume", () => Open("sndvol.exe"));
        AddItem(menu, "Abrir configurações de som", () => Open("ms-settings:sound"));
        OpenMenu(menu, VolumeButton);
    }

    private void UpdateClock()
    {
        const int roomForTwoLines = 36;
        var now = DateTime.Now;
        var text = now.ToString("t", CultureInfo.CurrentCulture);
        if (_settings.ShowDate) text += (_settings.BarHeight < roomForTwoLines ? "  " : "\n") + now.ToString("d", CultureInfo.CurrentCulture);
        if (ClockText.Text == text) return;
        ClockText.Text = text;
        ClockButton.ToolTip = now.ToString("D", CultureInfo.CurrentCulture);
    }

    private void OnClockRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var menu = new ContextMenu();
        AddItem(menu, "Ajustar data/hora", () => Open("ms-settings:dateandtime"));
        menu.Items.Add(new Separator());
        AddBarItems(menu);
        OpenMenu(menu, ClockButton);
    }

    private void OnNotificationsClick(object sender, RoutedEventArgs e) => PressKeys(VK_LWIN, (byte)'N');

    private void OnShowDesktopClick(object sender, RoutedEventArgs e)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        shell.ToggleDesktop();
    }

    // ---- Flyouts and menus ----

    /// <summary>Bounds in the device-independent screen units windows are positioned with.</summary>
    private Rect BoundsOf(FrameworkElement element)
    {
        var bounds = element.TransformToAncestor(this).TransformBounds(new Rect(element.RenderSize));
        bounds.Offset(Left, 0);
        return new Rect(bounds.Left, Top, bounds.Width, ActualHeight);
    }

    /// <summary>The button opens and closes the flyout, and stays lit while it is open.</summary>
    private void ConnectFlyout(ToggleButton button, FlyoutWindow flyout, Action<Rect> show)
    {
        button.Checked += (_, _) => show(BoundsOf(button));
        button.Unchecked += (_, _) => flyout.Hide();
        flyout.IsVisibleChanged += (_, _) => button.IsChecked = flyout.IsVisible;
    }

    private void OnBarPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        // The bar never takes focus, so clicking it does not close an open flyout by itself.
        foreach (var (flyout, button) in new (FlyoutWindow, UIElement)[] { (_overflow, OverflowButton), (_volumeFlyout, VolumeButton), (_calendar, ClockButton) })
        {
            if (flyout.IsVisible && !button.IsMouseOver) flyout.Hide();
        }
    }

    private void OnBarRightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu();
        AddBarItems(menu);
        OpenMenu(menu, this);
    }

    private void AddBarItems(ContextMenu menu)
    {
        var search = new MenuItem { Header = "Pesquisar" };
        foreach (var (mode, text) in new[] { (SearchMode.Hidden, "Oculto"), (SearchMode.Icon, "Mostrar ícone de pesquisa"), (SearchMode.Box, "Mostrar caixa de pesquisa") })
            AddItem(search, text, () => _settings.Search = mode).IsChecked = _settings.Search == mode;
        menu.Items.Add(search);
        AddItem(menu, "Mostrar botão Visão de Tarefas", () => _settings.ShowTaskView = !_settings.ShowTaskView).IsChecked = _settings.ShowTaskView;
        menu.Items.Add(new Separator());
        AddItem(menu, "Mostrar a área de trabalho", () => OnShowDesktopClick(this, new RoutedEventArgs()));
        AddItem(menu, "Gerenciador de Tarefas", () => Open("taskmgr.exe"));
        menu.Items.Add(new Separator());
        AddItem(menu, "Configurações da barra de tarefas", OpenSettings);
        AddItem(menu, "Sair e voltar à barra do Windows 11", Close);
    }

    private static MenuItem AddItem(ItemsControl menu, string text, Action action)
    {
        var item = new MenuItem { Header = text };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
        return item;
    }

    private void OpenMenu(ContextMenu menu, UIElement target)
    {
        // A menu only notices clicks in other apps while its own app is in the foreground.
        if (_openMenu == null) _focusBeforeMenu = GetForegroundWindow();
        _openMenu = menu;
        SetForegroundWindow(_hwnd);
        menu.Closed += (_, _) =>
        {
            if (_openMenu != menu) return; // right-clicking elsewhere opened the next menu before this one was gone
            _openMenu = null;
            if (GetForegroundWindow() == _hwnd) SetForegroundWindow(_focusBeforeMenu);
        };
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    private static void Open(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();

    [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(IntPtr hwnd);
}
