using System.Windows;
using System.Windows.Controls;
using NotWin.Core.Panel;
using NotWin.Native;
using Windows.Devices.Radios;

namespace NotWin.Panel;

/// <summary>
/// The Wi-Fi and Bluetooth tiles (2 columns, 8 gap) and their expandable lists (spec §6.3). Tapping a tile toggles
/// its radio; ▸ expands one list at a time. Scans run only on expand; nothing polls while the panel is closed.
/// </summary>
public sealed class TilesSection
{
    private readonly Tile _wifi = new("Wi-Fi", "wifi");
    private readonly TileList _wifiList = new();
    private readonly Tile _bt = new("Bluetooth", "bluetooth");
    private readonly TileList _btList = new();
    private bool? _wifiOn;
    private bool? _btOn;
    private bool _wifiBusy, _btBusy;

    public TilesSection(StackPanel host)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(_wifi);
        Grid.SetColumn(_bt, 2);
        grid.Children.Add(_bt);
        this.Grid = grid;
        host.Children.Add(grid);
        host.Children.Add(_wifiList);
        host.Children.Add(_btList);
        Host = host;

        _wifi.Toggled += () => _ = ToggleWifiAsync();
        _wifi.Expanded += () => _ = ExpandWifiAsync();
        _bt.Toggled += () => _ = ToggleBtAsync();
        _bt.Expanded += () => _ = ExpandBtAsync();
    }

    // ---- Bluetooth ----

    private async Task RefreshBtAsync()
    {
        if (_btBusy) return;
        _btOn = await BluetoothService.RadioOnAsync();
        if (_btBusy) return;
        var connected = _btOn == true ? (await BluetoothService.PairedAsync()).FirstOrDefault(d => d.Connected) : null;
        _bt.SetOn(_btOn == true, _btOn switch
        {
            null => "Unavailable",
            false => "Off",
            _ => connected?.Name ?? "On",
        });
    }

    private async Task ToggleBtAsync()
    {
        if (_btOn is null) { OpenSettings("ms-settings:bluetooth"); return; }
        if (_btBusy) return;
        _btBusy = true;
        var on = _btOn != true;
        _bt.SetOn(on, on ? "Turning on" : "Off"); // at once: the radio itself takes a moment
        ShowBtList(false);
        try { if (await BluetoothService.SetRadioAsync(on)) await Until(on, BluetoothService.RadioOnAsync); }
        finally { _btBusy = false; }
        await RefreshBtAsync();
    }

    // Asks until the radio is where it was sent, for two seconds at most.
    private static async Task Until(bool on, Func<Task<bool?>> read)
    {
        for (var i = 0; i < 20 && await read() != on; i++) await Task.Delay(100);
    }

    private async Task ExpandBtAsync()
    {
        if (_btList.Visibility == Visibility.Visible) { ShowBtList(false); return; }
        ShowWifiList(false); // one list at a time
        _btList.Clear();
        _btList.AddRow("Loading…", null, null, dim: true);
        ShowBtList(true);
        var devices = _btOn == true ? await BluetoothService.PairedAsync() : [];
        _btList.Clear();
        if (_btOn != true) _btList.AddRow("Bluetooth is off", null, null, dim: true);
        foreach (var d in devices)
            _btList.AddRow(d.Name, BluetoothRules.ActionLabel(d), () => _ = ConnectAsync(d));
        _btList.AddRow("Bluetooth settings", "›", () => OpenSettings("ms-settings:bluetooth"), dim: true);
    }

    private async Task ConnectAsync(BtDevice d)
    {
        await BluetoothService.ToggleConnectionAsync(d);
        await Task.Delay(2000); // the stack needs a moment to (dis)connect
        await RefreshBtAsync();
        ShowBtList(false);
    }

    /// <summary>The 2-column tile row (Bluetooth adds itself into column 2, Task 11).</summary>
    public Grid Grid { get; }

    public StackPanel Host { get; }

    internal (Tile Wifi, Tile Bluetooth) Tiles => (_wifi, _bt);

    /// <summary>Panel opening: refresh the tile states (cheap: radio state + connected SSID).</summary>
    public void Refresh()
    {
        ShowWifiList(false);
        ShowBtList(false);
        _ = RefreshWifiAsync();
        _ = RefreshBtAsync();
    }

    /// <summary>Collapses the Wi-Fi list (another tile's list opened).</summary>
    public void CollapseWifi() => ShowWifiList(false);

    // Show/hide a tile's list and spin its chevron to match, in one place so the arrow can never disagree with the list.
    private void ShowWifiList(bool show)
    {
        _wifiList.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _wifi.SetExpanded(show);
    }

    private void ShowBtList(bool show)
    {
        _btList.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        _bt.SetExpanded(show);
    }

    public event Action? WifiListOpened;

    private async Task RefreshWifiAsync()
    {
        if (_wifiBusy) return;
        _wifiOn = await RadioService.IsOnAsync(RadioKind.WiFi);
        if (_wifiBusy) return;
        // No scan here: a scan is location-gated (Windows' location prompt + indicator on every Win+A). The interface
        // state says "connected"; the SSID comes from the connection profile when Windows allows it.
        var (connected, ssid) = _wifiOn == true ? await Task.Run(ConnectedSsid) : (false, null);
        _wifi.SetOn(_wifiOn == true, WifiRules.TileSubline(_wifiOn, connected, ssid));
    }

    private static (bool Connected, string? Ssid) ConnectedSsid()
    {
        if (!WlanNative.IsConnected()) return (false, null);
        try
        {
            var p = global::Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
            return (true, p?.IsWlanConnectionProfile == true ? p.WlanConnectionProfileDetails?.GetConnectedSsid() : null);
        }
        catch { return (true, null); }
    }

    private async Task ToggleWifiAsync()
    {
        if (_wifiOn is null) { OpenSettings("ms-settings:network-wifi"); return; }
        if (_wifiBusy) return;
        _wifiBusy = true;
        var on = _wifiOn != true;
        _wifi.SetOn(on, on ? "Turning on" : "Off"); // at once: the radio itself takes a moment
        ShowWifiList(false);
        try { if (await RadioService.SetAsync(RadioKind.WiFi, on)) await Until(on, () => RadioService.IsOnAsync(RadioKind.WiFi)); }
        finally { _wifiBusy = false; }
        await RefreshWifiAsync();
        if (!on || _wifiOn != true) return;
        // It joins a known network a few seconds later: the tile names it when it has.
        for (var i = 0; i < 8 && !await Task.Run(WlanNative.IsConnected); i++) await Task.Delay(1000);
        if (!_wifiBusy) await RefreshWifiAsync();
    }

    private async Task ExpandWifiAsync()
    {
        if (_wifiList.Visibility == Visibility.Visible) { ShowWifiList(false); return; }
        ShowBtList(false); // one list at a time
        WifiListOpened?.Invoke();
        _wifiList.Clear();
        _wifiList.AddRow("Searching…", null, null, dim: true);
        ShowWifiList(true);

        var (status, nets) = await Task.Run(WlanNative.GetNetworks);
        _wifiList.Clear();
        if (WifiRules.Hint(status) is { } hint)
        {
            var target = status == WifiScanStatus.LocationDenied ? "ms-settings:privacy-location" : "ms-settings:network-wifi";
            _wifiList.AddRow(hint, "Open", () => OpenSettings(target));
        }
        else
        {
            foreach (var n in WifiRules.Order(nets).Take(8))
            {
                var action = WifiRules.ActionFor(n);
                var label = action switch
                {
                    WifiAction.None => "Connected",
                    WifiAction.OpenSettings => "Join ›",
                    _ => "Join",
                };
                _wifiList.AddRow(n.Ssid, label, action == WifiAction.None ? null : () => _ = JoinAsync(n, action));
            }
        }
        _wifiList.AddRow("More Wi-Fi settings", "›", () => OpenSettings("ms-settings:network-wifi"), dim: true);
        Log.Info($"wifi list: status={status} rows={nets.Count}");
    }

    private async Task JoinAsync(WifiNetwork n, WifiAction action)
    {
        bool ok;
        switch (action)
        {
            case WifiAction.OpenSettings: OpenSettings("ms-settings:network-wifi"); return;
            case WifiAction.Connect: ok = await Task.Run(() => WlanNative.Connect(n.Ssid)); break;
            case WifiAction.ConnectWithNewOpenProfile: ok = await Task.Run(() => WlanNative.AddProfileAndConnect(WifiRules.OpenProfileXml(n.Ssid), n.Ssid)); break;
            default: return;
        }
        Log.Info($"wifi join ({action}) ok={ok}");
        await Task.Delay(1500);
        await RefreshWifiAsync();
        ShowWifiList(false);
    }

    internal static void OpenSettings(string uri) => ShellLinkNative.Open(uri);
}
