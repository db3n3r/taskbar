using System.Runtime.InteropServices;

namespace Win10TaskbarOverlay.Tray;

/// <summary>Volume of the default playback device (Windows Core Audio).</summary>
internal sealed class Volume : ObservableObject
{
    private readonly IMMDeviceEnumerator _devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
    private IAudioEndpointVolume? _endpoint;
    private string? _deviceId;

    private int _level;
    private bool _isMuted;
    private string _deviceName = "";
    private string _glyph = "";
    private string _tip = "";

    /// <summary>0 to 100.</summary>
    public int Level { get => _level; private set => Set(ref _level, value); }
    public bool IsMuted { get => _isMuted; private set => Set(ref _isMuted, value); }
    public string DeviceName { get => _deviceName; private set => Set(ref _deviceName, value); }
    public string Glyph { get => _glyph; private set => Set(ref _glyph, value); }
    public string Tip { get => _tip; private set => Set(ref _tip, value); }

    /// <summary>Picks up changes made elsewhere, such as volume keys or a different output device.</summary>
    public void Refresh()
    {
        AttachToDefaultDevice();
        if (_endpoint == null)
        {
            Glyph = "\uE74F";
            Tip = "Nenhum dispositivo de saída de áudio instalado";
            return;
        }

        _endpoint.GetMasterVolumeLevelScalar(out float level);
        _endpoint.GetMute(out bool muted);
        Level = (int)Math.Round(level * 100);
        IsMuted = muted;
        Glyph = muted ? "\uE74F" : Level switch { 0 => "\uE992", < 34 => "\uE993", < 67 => "\uE994", _ => "\uE995" };
        Tip = muted ? $"{DeviceName}: Mudo" : $"{DeviceName}: {Level}%";
    }

    public void SetLevel(int level)
    {
        var context = Guid.Empty;
        _endpoint?.SetMasterVolumeLevelScalar(Math.Clamp(level, 0, 100) / 100f, ref context);
        if (IsMuted && level > 0) _endpoint?.SetMute(false, ref context);
        Refresh();
    }

    public void ToggleMute()
    {
        var context = Guid.Empty;
        _endpoint?.SetMute(!IsMuted, ref context);
        Refresh();
    }

    private void AttachToDefaultDevice()
    {
        const int render = 0, multimedia = 1, inProcServer = 1;
        if (_devices.GetDefaultAudioEndpoint(render, multimedia, out var device) != 0)
        {
            _endpoint = null;
            _deviceId = null;
            return;
        }

        device.GetId(out var id);
        if (id == _deviceId) return;
        _deviceId = id;
        var iid = typeof(IAudioEndpointVolume).GUID;
        _endpoint = device.Activate(ref iid, inProcServer, IntPtr.Zero, out var endpoint) == 0 ? (IAudioEndpointVolume)endpoint : null;
        DeviceName = ReadName(device);
    }

    private static string ReadName(IMMDevice device)
    {
        const int read = 0;
        device.OpenPropertyStore(read, out var properties);
        var friendlyName = new PropertyKey { Format = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
        properties.GetValue(ref friendlyName, out var value);
        try
        {
            return Marshal.PtrToStringUni(value.Pointer) ?? "";
        }
        finally
        {
            PropVariantClear(ref value);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey { public Guid Format; public int Id; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PropVariant { public ushort Type; private readonly ushort _r1, _r2, _r3; public IntPtr Pointer; private readonly IntPtr _r4; }

    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr callback);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr callback);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float decibels, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float decibels);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float decibels, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float decibels);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
