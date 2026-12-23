using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using NotWin.Core.Panel;
using NotWin.Core.Widgets;
using NotWin.Theme;
using NotWin.Widgets;
using ToggleState = NotWin.Core.Widgets.ToggleState;

namespace NotWin.Panel;

/// <summary>The panel's row of round switches: the same ones as the desktop's toggle widgets. They listen only while the panel is open.</summary>
internal sealed class QuickToggles
{
    private sealed record Switch(string Id, string Name, Border Disc, FrameworkElement Icon)
    {
        public IToggleBackend? Backend;
        public ToggleState State;
        public bool Busy;
    }

    private static readonly Dictionary<string, (string Icon, string Name)> Faces = new()
    {
        ["dark"] = ("contrast", "Dark"), ["nightlight"] = ("nightlight", "Night light"), ["awake"] = ("cup", "Awake"), ["mic"] = ("mic", "Mic"), ["notifs"] = ("eyeoff", "Private"),
        ["saver"] = ("leaf", "Saver"), ["camera"] = ("camera", "Camera"),
    };

    private readonly List<Switch> _switches = [];
    private readonly Func<string, IToggleBackend> _make;
    private readonly Func<IReadOnlyList<string>?> _saved;
    private readonly Action<IReadOnlyList<string>> _save;
    private readonly StackPanel _body = new() { Margin = new(4, 12, 4, 10) };
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private bool _open;

    /// <summary>The user is choosing which switches are shown: a press adds or takes one away instead of switching it.</summary>
    public bool Choosing { get; private set; }

    /// <param name="saved">The ids to show; null: the usual five.</param>
    public QuickToggles(System.Windows.Controls.Panel host, Func<string, IToggleBackend> make, Func<IReadOnlyList<string>?>? saved = null, Action<IReadOnlyList<string>>? save = null)
    {
        (_make, _saved, _save) = (make, saved ?? (() => null), save ?? (_ => { }));
        host.Children.Add(PanelParts.Card(_body));
        Build();
    }

    public void Choose(bool on)
    {
        if (on == Choosing) return;
        Rest();
        Choosing = on;
        Build();
        if (!on && _open) Refresh();
    }

    private void Build()
    {
        _switches.Clear();
        _body.Children.Clear();
        var shown = QuickSwitches.Shown(_saved());
        var ids = Choosing ? [.. shown, .. QuickSwitches.All.Except(shown)] : shown;
        var columns = ids.Count > 5 ? 4 : ids.Count;
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = columns };
        foreach (var id in ids)
        {
            var (icon, name) = Faces[id];
            var glyph = PanelParts.Icon(icon, 19);
            var disc = PanelParts.Disc(glyph, 46);
            var label = PanelParts.Words(name, 11, "Shell.Dim");
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.Margin = new(0, 6, 0, 0);
            disc.HorizontalAlignment = HorizontalAlignment.Center;
            var cell = new StackPanel { Children = { disc, label }, Margin = new(0, grid.Children.Count >= columns ? 12 : 0, 0, 0) };
            if (Choosing)
            {
                var on = shown.Contains(id);
                disc.Press($"{name}: {(on ? "shown" : "hidden")}", () => { _save(QuickSwitches.Flip(_saved(), id)); Build(); });
                cell.Opacity = on ? 1 : 0.38;
            }
            else
            {
                var s = new Switch(id, name, disc, glyph);
                disc.Press(name, () => _ = FlipAsync(s));
                _switches.Add(s);
            }
            grid.Children.Add(cell);
        }
        _body.Children.Add(grid);
        if (!Choosing) return;
        var done = PanelParts.Pill("Done", () => Choose(false));
        DockPanel.SetDock(done, System.Windows.Controls.Dock.Right);
        _body.Children.Add(new DockPanel { Margin = new(8, 14, 8, 2), Children = { done, PanelParts.Words("Press a switch to show or hide it", 12, "Shell.Dim") } });
    }

    /// <summary>The panel opens.</summary>
    public void Refresh()
    {
        Rest();
        _open = true;
        if (Choosing) return;
        foreach (var s in _switches)
        {
            try { s.Backend = _make(s.Id); }
            catch (Exception e) { Log.Error($"quick toggle {s.Id} failed", e); continue; }
            var mine = s.Backend;
            mine.Changed += () => _ui.BeginInvoke(() => { if (s.Backend == mine && !s.Busy) _ = ReadAsync(s); });
            _ = ReadAsync(s);
        }
    }

    /// <summary>The panel closed.</summary>
    public void Closed()
    {
        Rest();
        _open = false;
        if (Choosing) { Choosing = false; Build(); }
    }

    private void Rest()
    {
        foreach (var s in _switches) { if (!s.Busy) s.Backend?.Dispose(); s.Backend = null; }
    }

    private async Task ReadAsync(Switch s)
    {
        if (s.Backend is not { } b) return;
        try { s.State = await b.ReadAsync(); }
        catch (Exception e) { Log.Error($"quick toggle {s.Id} failed", e); s.State = ToggleState.Unavailable; }
        Paint(s);
    }

    private static void Paint(Switch s)
    {
        var on = s.State == ToggleState.On;
        Theme.Shade.Change(s.Disc, Border.BackgroundProperty, on, () => s.Disc.SetResourceReference(Border.BackgroundProperty, on ? "Shell.OnBg" : "Shell.Disc"));
        PanelParts.Ink(s.Icon, on ? "Shell.OnText" : s.State is ToggleState.Off ? "Shell.Text" : "Shell.Faint");
        var says = $"{s.Name}: {s.State switch { ToggleState.On => "on", ToggleState.Off => "off", ToggleState.Blocked => "blocked in Windows", _ => "open Windows' settings" }}{(s.State == ToggleState.On && s.Backend is SaverToggle { Waiting: true } ? ", starts when unplugged" : "")}";
        s.Disc.ToolTip = says;
        AutomationProperties.SetName(s.Disc, says);
    }

    private async Task FlipAsync(Switch s)
    {
        if (s.Backend is not { } b || s.Busy) return;
        if (s.State is ToggleState.Blocked or ToggleState.Unavailable) { TilesSection.OpenSettings(b.SettingsUri); return; }
        s.Busy = true;
        s.State = s.State == ToggleState.On ? ToggleState.Off : ToggleState.On;
        Theme.Clicks.Play(s.State == ToggleState.On);
        Paint(s); // at once; what really happened is read afterwards
        try { await b.FlipAsync(); }
        catch (Exception e) { Log.Error($"quick toggle {s.Id} failed", e); }
        finally { s.Busy = false; }
        if (s.Backend == b) await ReadAsync(s); else b.Dispose(); // the panel closed meanwhile
    }
}
