using System.Management;

namespace NotWin.Panel;

/// <summary>
/// Tells when the built-in display's brightness changed. A laptop's own brightness keys never reach a keyboard hook;
/// Windows only reports the new level. Without such a display it stays silent.
/// </summary>
public sealed class BrightnessWatcher : IDisposable
{
    private ManagementEventWatcher? _watcher;

    /// <summary>The new level, on a worker thread.</summary>
    public event Action<int>? Changed;

    public void Start() => _ = Task.Run(() =>
    {
        try
        {
            var w = new ManagementEventWatcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessEvent");
            w.EventArrived += (_, e) => { using (e.NewEvent) Changed?.Invoke(Convert.ToInt32(e.NewEvent["Brightness"])); };
            w.Start();
            _watcher = w;
        }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException or UnauthorizedAccessException) { Log.Info("brightness: this display does not report it"); }
    });

    public void Dispose()
    {
        try { _watcher?.Stop(); _watcher?.Dispose(); }
        catch (Exception e) when (e is ManagementException or System.Runtime.InteropServices.COMException) { }
    }
}
