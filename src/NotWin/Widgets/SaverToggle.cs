using Microsoft.Win32;
using NotWin.Core.Panel;
using NotWin.Core.Widgets;
using NotWin.Native;

namespace NotWin.Widgets;

/// <summary>
/// The battery saver. Windows starts it below a charge the user set and has no switch for programs: on moves that charge to 100 %,
/// off puts the user's own back. While the PC is plugged in Windows doesn't save, so it waits (<see cref="Waiting"/>).
/// </summary>
public sealed class SaverToggle : IToggleBackend
{
    private const string Key = @"Software\NotWin", Usual = "SaverStartsAt";

    public SaverToggle() => SystemEvents.PowerModeChanged += OnPower;

    public string SettingsUri => "ms-settings:batterysaver";
    public event Action? Changed;

    /// <summary>On, but it only begins when the charger is taken out.</summary>
    public bool Waiting => PowerSaverNative.Now().PluggedIn;

    public Task<ToggleState> ReadAsync() => Task.Run(() =>
    {
        var now = PowerSaverNative.Now();
        if (!now.HasBattery || PowerSaverNative.Threshold() is not { } at) return ToggleState.Unavailable;
        return now.On || at >= SaverRule.Always ? ToggleState.On : ToggleState.Off;
    });

    public Task FlipAsync() => Task.Run(async () =>
    {
        var on = await ReadAsync() != ToggleState.On;
        if (PowerSaverNative.Threshold() is not { } at) return;
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        var usual = k.GetValue(Usual) is int had ? had : at < SaverRule.Always ? at : 30;
        var back = SaverRule.Off(usual, PowerSaverNative.Now().Percent);
        if (on || back != usual) k.SetValue(Usual, usual); // kept until the user's own charge is really back
        if (!PowerSaverNative.SetThreshold(on ? SaverRule.Always : back)) { Log.Info("battery saver: Windows did not take it"); return; }
        if (!on && back == usual) k.DeleteValue(Usual, false);
        await Task.Delay(300); // Windows starts or ends it a moment later
    });

    private void OnPower(object? sender, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.StatusChange) Changed?.Invoke(); }

    public void Dispose() => SystemEvents.PowerModeChanged -= OnPower;
}
