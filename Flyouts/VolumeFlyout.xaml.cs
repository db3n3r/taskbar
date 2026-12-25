using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Win10TaskbarOverlay.Tray;

namespace Win10TaskbarOverlay.Flyouts;

public partial class VolumeFlyout : FlyoutWindow
{
    private readonly Volume _volume;

    internal VolumeFlyout(Volume volume)
    {
        _volume = volume;
        InitializeComponent();
        DataContext = volume;
        LevelSlider.Value = volume.Level;
        volume.PropertyChanged += OnVolumeChanged;
    }

    private void OnVolumeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Volume.Level)) LevelSlider.Value = _volume.Level;
    }

    private void OnLevelChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        int level = (int)Math.Round(e.NewValue);
        if (level != _volume.Level) _volume.SetLevel(level);
    }

    private void OnMuteClick(object sender, RoutedEventArgs e) => _volume.ToggleMute();

    private void OnMouseWheel(object sender, MouseWheelEventArgs e) => _volume.SetLevel(_volume.Level + Math.Sign(e.Delta) * 2);
}
