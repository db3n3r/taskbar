using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Media;
using Microsoft.Win32;

namespace Win10TaskbarOverlay;

public enum SearchMode { Hidden, Icon, Box }

/// <summary>When the windows of an app share one button. The values are the ones Windows stores.</summary>
public enum CombineMode { Always, WhenFull, Never }

/// <summary>
/// The user's choices about the bar. Whatever is not in the saved file follows the equivalent Windows setting.
/// The limits are those of the sliders in SettingsWindow; here they also guard against a file edited by hand.
/// </summary>
internal sealed class Settings : ObservableObject
{
    private const int RoomAroundIcon = 8; // the bar is always at least this much taller than its icons

    private static readonly string SavedPath = Path.Combine(AppContext.BaseDirectory, "settings.json");
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(), new ColorAsText() }
    };

    private int _barHeight, _iconSize, _iconSpacing, _labelWidth, _transparency;
    private Color _barColor = Color.FromRgb(0x10, 0x10, 0x10);
    private CombineMode _combine;
    private SearchMode _search;
    private bool _showTaskView, _showNetwork = true, _showVolume = true, _showClock = true, _showDate, _showNotifications = true;

    public int BarHeight
    {
        get => _barHeight;
        set
        {
            Set(ref _barHeight, Math.Clamp(value, 24, 64));
            if (IconSize > BarHeight - RoomAroundIcon) IconSize = BarHeight - RoomAroundIcon;
        }
    }

    public int IconSize
    {
        get => _iconSize;
        set
        {
            Set(ref _iconSize, Math.Clamp(value, 16, 48));
            if (BarHeight < IconSize + RoomAroundIcon) BarHeight = IconSize + RoomAroundIcon;
        }
    }

    /// <summary>Empty space on each side of an icon.</summary>
    public int IconSpacing { get => _iconSpacing; set => Set(ref _iconSpacing, Math.Clamp(value, 2, 20)); }

    /// <summary>Width of a button that shows the window's name, when there is enough room.</summary>
    public int LabelWidth { get => _labelWidth; set => Set(ref _labelWidth, Math.Clamp(value, 80, 300)); }

    public Color BarColor { get => _barColor; set => Set(ref _barColor, value); }

    /// <summary>From 0 (solid) to 100.</summary>
    public int Transparency { get => _transparency; set => Set(ref _transparency, Math.Clamp(value, 0, 100)); }

    public CombineMode Combine { get => _combine; set => Set(ref _combine, value); }
    public SearchMode Search { get => _search; set => Set(ref _search, value); }
    public bool ShowTaskView { get => _showTaskView; set => Set(ref _showTaskView, value); }
    public bool ShowNetwork { get => _showNetwork; set => Set(ref _showNetwork, value); }
    public bool ShowVolume { get => _showVolume; set => Set(ref _showVolume, value); }
    public bool ShowClock { get => _showClock; set => Set(ref _showClock, value); }
    public bool ShowDate { get => _showDate; set => Set(ref _showDate, value); }
    public bool ShowNotifications { get => _showNotifications; set => Set(ref _showNotifications, value); }

    /// <summary>Width of a button that only shows an icon.</summary>
    [JsonIgnore]
    public int ButtonWidth => IconSize + 2 * IconSpacing;

    public Settings()
    {
        const string windows = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\", taskbar = windows + @"Explorer\Advanced";
        UseWindows10Size(small: Registry.GetValue(taskbar, "TaskbarSmallIcons", null) is 1);
        Combine = Registry.GetValue(taskbar, "TaskbarGlomLevel", null) is int level ? (CombineMode)level : CombineMode.Always;
        ShowTaskView = Registry.GetValue(taskbar, "ShowTaskViewButton", null) is not 0;
        Search = Registry.GetValue(windows + "Search", "SearchboxTaskbarMode", null) switch { 0 => SearchMode.Hidden, 1 => SearchMode.Icon, _ => SearchMode.Box };
    }

    /// <summary>The two sizes of the Windows 10 option "use small taskbar buttons". The small clock only shows the time.</summary>
    public void UseWindows10Size(bool small)
    {
        IconSize = small ? 16 : 24;
        BarHeight = small ? 30 : 40;
        IconSpacing = 12;
        LabelWidth = 160;
        ShowDate = !small;
    }

    public void Reset()
    {
        var defaults = new Settings();
        foreach (var property in typeof(Settings).GetProperties().Where(property => property.CanWrite))
            property.SetValue(this, property.GetValue(defaults));
    }

    public static Settings Load()
    {
        try
        {
            if (File.Exists(SavedPath) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(SavedPath), Json) is { } saved) return saved;
        }
        catch (Exception e) when (e is JsonException or FormatException)
        {
            // A damaged file must not keep the bar from starting.
        }
        return new Settings();
    }

    public void Save() => File.WriteAllText(SavedPath, JsonSerializer.Serialize(this, Json));

    /// <summary>Stores colors as "#AARRGGBB".</summary>
    private sealed class ColorAsText : JsonConverter<Color>
    {
        public override Color Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => (Color)ColorConverter.ConvertFromString(reader.GetString());
        public override void Write(Utf8JsonWriter writer, Color value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
    }
}
