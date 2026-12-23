using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NotWin.Core;
using NotWin.Core.Dock;
using NotWin.Native;

namespace NotWin.Dock;

/// <summary>The tray icons other programs have, for NotWin's own list above the arrow. Windows' own tray keeps them all too.</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly object _gate = new();
    private readonly TrayList _list = new();
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private TrayHostNative? _host;
    private bool _told;

    /// <summary>On the UI thread, once for several changes together.</summary>
    public event Action? Changed;

    public bool Running => _host?.Running == true;

    public void Use(bool on)
    {
        if (on == _host is not null) return;
        if (!on)
        {
            _host?.Dispose();
            _host = null;
            return;
        }
        var host = _host = new TrayHostNative(Heard, m => Log.Info(m));
        if (!host.Running) return;
        Task.Run(() =>
        {
            var asked = host.AskAll();
            Thread.Sleep(3000);
            int icons;
            lock (_gate) icons = _list.Shown.Count;
            Log.Info($"tray icons running, windows asked={asked} icons={icons}");
        });
    }

    public void Raise() => _host?.Raise();

    /// <summary>The icons to show, without those of programs that ended.</summary>
    public IReadOnlyList<TrayIcon> Icons()
    {
        lock (_gate)
        {
            _list.Prune(TrayHostNative.Alive);
            return _list.Shown;
        }
    }

    // On the host's thread, while the program waits: its icon can be copied now, later it may be gone.
    private bool Heard(TrayNote note, bool known)
    {
        var picture = note.Icon is { } icon && icon != 0 && note.Verb is TrayVerb.Add or TrayVerb.Modify ? Copy(note.Icon ?? 0) : null;
        bool accepted, changed;
        lock (_gate) (accepted, changed) = _list.Apply(note, picture, known);
        if (changed && !_told)
        {
            _told = true;
            _ui.BeginInvoke(DispatcherPriority.Background, () => { _told = false; Changed?.Invoke(); });
        }
        return accepted;
    }

    private static BitmapSource? Copy(nint icon)
    {
        if (icon == 0) return null;
        try
        {
            var b = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            b.Freeze();
            return b;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException or System.ComponentModel.Win32Exception) { return null; }
    }

    public void Dispose() => Use(false);
}
