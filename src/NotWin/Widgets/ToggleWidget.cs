using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Widgets;
using NotWin.Notch.Dashboard;

namespace NotWin.Widgets;

/// <summary>
/// Toggle tile (Plan 13, redesigned 2026-12-22): Wi-Fi, Bluetooth, Dark mode, Night light, Keep awake, Mic access, Camera
/// access or notification privacy, chosen in edit mode. 1×1 a line icon on a circle, red when on, in a dotted ring when
/// off; 2×1 a pill that is the switch itself: its knob sits right and red when on, left and grey when off, beside the name
/// and the state ("ON", never an SSID or device name). A blocked mic / camera has a slashed icon. A click flips it; an
/// unavailable tile, or one blocked by the machine-wide switch, opens Settings instead.
/// </summary>
public sealed class ToggleWidget : IDesktopWidget
{
    private static readonly Dictionary<string, string> Icons = new()
    {
        ["wifi"] = "wifi", ["bluetooth"] = "bluetooth", ["dark"] = "contrast", ["nightlight"] = "nightlight", ["awake"] = "cup", ["mic"] = "mic", ["camera"] = "camera", ["notifs"] = "eyeoff",
    };

    private readonly Func<string, IToggleBackend> _backendFor;
    private readonly Action<string> _launch;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private IToggleBackend? _backend;
    private string _id = "wifi";
    private ToggleState _state = ToggleState.Off;
    private ToggleState? _built;
    private WidgetSize _size = new(1, 1);
    private bool _busy;

    /// <param name="backendFor">Makes the backend for a toggle id.</param>
    /// <param name="launch">Opens a Settings URI.</param>
    public ToggleWidget(Func<string, IToggleBackend> backendFor, Action<string> launch)
    {
        _backendFor = backendFor;
        _launch = launch;
    }

    public WidgetKind Kind => WidgetKind.Toggle;

    public event Action? CardChanged;

    private bool IsPrivacy => _id is "mic" or "camera";

    // On = a red card at 1×1 (user, 2026-11-26); the 2×1 pill keeps the theme's card, its knob is red instead.
    public Surface Surface => _state == ToggleState.On && _size.W == 1 ? Surface.Red : Surface.Dark;

    private string StateWord => _state switch
    {
        ToggleState.On => "On",
        ToggleState.Unavailable => "Unavailable",
        ToggleState.Blocked => "Blocked",
        _ => IsPrivacy ? "Blocked" : "Off",
    };

    public void Configure(WidgetConfig? config)
    {
        var id = WidgetChoices.Normalize(WidgetKind.Toggle, config?.Choice) ?? "wifi";
        if (_backend is not null && id == _id) return;
        _id = id;
        _backend?.Dispose();
        _backend = _backendFor(id);
        _backend.Changed += OnBackendChanged;
        _ = RefreshAsync();
    }

    public FrameworkElement Build(WidgetSize size)
    {
        _built = _state;
        _size = size;
        var on = _state == ToggleState.On;
        var hit = Face.Round(size, Surface).Clickable();
        System.Windows.Automation.AutomationProperties.SetName(hit, $"{ChoicePicker.ToggleName(_id)} {StateWord.ToLowerInvariant()}");
        var ink = on ? Brushes.White : _state == ToggleState.Unavailable ? WidgetTheme.Dim : WidgetTheme.Text;
        if (size.W == 1)
        {
            if (!on) hit.Ring(68, 68, 57, 48, 2.4, 0);
            Icon(hit, 47, 47, 42, ink);
        }
        else
        {
            var (knob, text) = on ? (216.0, 38.0) : (68.0, 144.0);
            hit.Circle(knob, 68, 57, on ? TileChrome.Accent : WidgetTheme.Hover);
            Icon(hit, knob - 19, 49, 38, ink);
            var name = ChoicePicker.ToggleName(_id);
            hit.Text(name, text, 66, name.Length > 11 ? 16 : 19, FontWeights.Medium, on ? null : ink, max: 116);
            hit.Label(StateWord, text, 87, on ? WidgetTheme.AccentText : null, size: 12);
        }
        // A flip needs a press AND a release on the tile: a stray release (a popup dismissed by pressing outside it, a
        // press elsewhere released over the tile) must never change a setting.
        var pressed = false;
        hit.MouseLeftButtonDown += (_, e) => { e.Handled = true; pressed = true; };
        hit.MouseLeave += (_, _) => pressed = false;
        hit.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!pressed) return;
            pressed = false;
            Click();
        };
        return hit;
    }

    private void Icon(Face f, double x, double y, double size, Brush ink)
    {
        f.Icon(Icons[_id], x, y, size, ink);
        if (IsPrivacy && _state != ToggleState.On) f.Icon("slash", x, y, size, ink);
    }

    /// <summary>A click on the tile (outside edit mode).</summary>
    internal void Click() => _ = ClickAsync();

    private async Task ClickAsync()
    {
        if (_backend is not { } backend || _busy) return;
        if (_state is ToggleState.Unavailable or ToggleState.Blocked)
        {
            _launch(backend.SettingsUri);
            return;
        }
        _busy = true;
        try
        {
            await backend.FlipAsync();
            await RefreshAsync();
            Log.Info($"toggle {_id} -> {_state}");
        }
        catch (Exception e)
        {
            Log.Error($"toggle {_id} failed", e);
        }
        finally
        {
            _busy = false;
        }
    }

    private void OnBackendChanged()
    {
        if (_dispatcher.CheckAccess()) _ = RefreshAsync();
        else _dispatcher.BeginInvoke(() => _ = RefreshAsync());
    }

    private async Task RefreshAsync()
    {
        var backend = _backend;
        if (backend is null) return;
        ToggleState state;
        try { state = await backend.ReadAsync(); }
        catch (Exception e)
        {
            Log.Error($"toggle {_id} read failed", e);
            state = ToggleState.Unavailable;
        }
        if (!ReferenceEquals(backend, _backend)) return; // the choice changed meanwhile
        _state = state;
        if (_built is { } built && built != state) CardChanged?.Invoke();
    }

    public void Dispose()
    {
        if (_backend is null) return;
        _backend.Changed -= OnBackendChanged;
        _backend.Dispose();
        _backend = null;
    }
}
