using System.IO;
using System.Windows.Interop;
using System.Windows.Threading;
using NotWin.Core.Files;
using NotWin.Native;

namespace NotWin.Shell;

/// <summary>
/// A pen drive or phone that is connected opens in NotWin Files, and the Explorer window Windows opens for it is closed
/// (user 2026-12-23). Only drives that can be pulled out, and never right after the PC woke up: then everything that was
/// connected all along announces itself again. Never logs a device's name.
/// </summary>
internal sealed class DeviceOpener : IDisposable
{
    private readonly Func<bool> _on;
    private readonly Func<string, bool> _start;
    private readonly HwndSource _window;
    private readonly DeviceArrivals _arrivals;
    private readonly DispatcherTimer _end = new() { Interval = TimeSpan.FromSeconds(12) };
    private readonly Dictionary<string, long> _announced = new(StringComparer.OrdinalIgnoreCase);
    private ExplorerPopHook? _hook;
    private long _awake;

    public DeviceOpener(Func<bool> on, Func<string, bool> start)
    {
        (_on, _start) = (on, start);
        _window = new HwndSource(new HwndSourceParameters("NotWin devices") { WindowStyle = unchecked((int)0x80000000), Width = 0, Height = 0 });
        _window.AddHook(Hook);
        _arrivals = new(_window.Handle);
        _end.Tick += (_, _) => End();
        Microsoft.Win32.SystemEvents.PowerModeChanged += Power;
        Log.Info($"device arrivals installed={_arrivals.Installed}");
    }

    private void Power(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Resume) Volatile.Write(ref _awake, Environment.TickCount64);
    }

    private nint Hook(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (DeviceArrivals.Read(msg, w, l) is { } device) _window.Dispatcher.BeginInvoke(() => Connected(device));
        return 0;
    }

    /// <summary>One device may announce itself several times in a row.</summary>
    internal void Connected(string device)
    {
        var now = Environment.TickCount64;
        if (!_on() || _awake != 0 && now - Volatile.Read(ref _awake) < 15_000) return;
        if (_announced.TryGetValue(device, out var last) && now - last < 5000) { _announced[device] = now; return; }
        var drive = device.Length <= 3;
        if (drive && !Removable(device)) return;
        _announced[device] = now;
        _end.Stop();
        _end.Start();
        _hook ??= new(Hidden);
        Log.Info($"{(drive ? "drive" : "phone")} connected -> files");
        if (!_start(FilesArgs.Connected(device))) End(); // Windows' window stays, then
    }

    private static bool Removable(string root)
    {
        try { return new DriveInfo(root).DriveType switch { DriveType.Removable => true, DriveType.Fixed => DriveNames.OnUsb(root[0]), _ => false }; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private void Hidden(nint window)
    {
        var devices = _announced.Where(a => Environment.TickCount64 - a.Value < 15_000).Select(a => a.Key).ToList();
        _ = Task.Run(async () =>
        {
            var closed = await ExplorerPopHook.Settle(window, at => devices.Any(d => ExplorerPopHook.Shows(at, d))).ConfigureAwait(false);
            Log.Info(closed ? "windows' own window for the device closed" : "an explorer window given back");
        });
    }

    private void End()
    {
        _end.Stop();
        _hook?.Dispose();
        _hook = null;
    }

    public void Dispose()
    {
        Microsoft.Win32.SystemEvents.PowerModeChanged -= Power;
        End();
        _arrivals.Dispose();
        _window.Dispose();
    }
}
