using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Win10TaskbarOverlay.Tray;

/// <summary>What the network icon shows: connection type and the names of the connected networks.</summary>
internal sealed class Network : ObservableObject, IDisposable
{
    private const string Disconnected = "\uF384", Wired = "\uE839", WiredNoInternet = "\uEB56", Wireless = "\uE701";
    private static readonly Guid NetworkListManager = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");

    private readonly Dispatcher _dispatcher;
    private string _glyph = Disconnected;
    private string _tip = "";

    public string Glyph { get => _glyph; private set => Set(ref _glyph, value); }
    public string Tip { get => _tip; private set => Set(ref _tip, value); }

    public Network(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        Refresh();
    }

    public void Dispose() => NetworkChange.NetworkAddressChanged -= OnNetworkChanged;

    private void OnNetworkChanged(object? sender, EventArgs e) => _dispatcher.BeginInvoke(Refresh);

    /// <summary>The queries can take a while when the network is changing, so they run off the UI thread.</summary>
    public async void Refresh()
    {
        var (glyph, tip) = await Task.Run(Read);
        Glyph = glyph;
        Tip = tip;
    }

    private static (string Glyph, string Tip) Read()
    {
        const int connected = 1;
        var names = new List<string>();
        bool internet;
        try
        {
            dynamic manager = Activator.CreateInstance(Type.GetTypeFromCLSID(NetworkListManager)!)!;
            internet = manager.IsConnectedToInternet;
            foreach (dynamic network in manager.GetNetworks(connected))
                names.Add($"{network.GetName()}\n{(network.IsConnectedToInternet ? "Acesso à Internet" : "Sem Internet")}");
        }
        catch (COMException)
        {
            return (Disconnected, "Não conectado"); // the service stops answering while networks come and go
        }
        if (names.Count == 0) return (Disconnected, "Não conectado");

        // Virtual adapters (Hyper-V, VirtualBox) are always "up" but have no gateway.
        var types = NetworkInterface.GetAllNetworkInterfaces()
            .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up
                              && adapter.GetIPProperties().GatewayAddresses.Any(gateway => !gateway.Address.Equals(IPAddress.Any)))
            .Select(adapter => adapter.NetworkInterfaceType)
            .ToList();
        bool wireless = types.Contains(NetworkInterfaceType.Wireless80211) && !types.Contains(NetworkInterfaceType.Ethernet);
        return (wireless ? Wireless : internet ? Wired : WiredNoInternet, string.Join("\n\n", names));
    }
}
