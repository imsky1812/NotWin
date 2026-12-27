using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using NotWin.Native;
using NotWin.Startup;
using NotWin.Theme;

namespace NotWin.Update;

/// <summary>
/// The update card (what's-new 2026-12-04; in-window download 2026-12-19; on the films 2026-12-27). Says which version is
/// out, with its notes behind a button, then shows the download and the install in the same place. The installer runs
/// quietly and restarts NotWin, so the "done" confirmation is a notch card on the next launch (App).
/// </summary>
internal sealed class UpdateView : FilmCard
{
    private const double NotesRoom = 220;
    private readonly UpdateService.UpdateInfo _info;
    private readonly Func<IProgress<double>, Action<UpdateService.Phase>, CancellationToken, Task> _startUpdate;
    private readonly Action _close;
    private readonly CancellationTokenSource _cts = new();
    private readonly string _version;
    private TextBlock _state = Look.Mono("");
    private bool _running, _notes;

    public UpdateView(UpdateService.UpdateInfo info, Func<IProgress<double>, Action<UpdateService.Phase>, CancellationToken, Task> startUpdate, Action close) : base(close)
    {
        (_info, _startUpdate, _close) = (info, startUpdate, close);
        _version = info.Version.Build < 0 ? info.Version.ToString() : info.Version.ToString(3);
        ShowAvailable();
    }

    /// <summary>The window closed: a download that still runs stops.</summary>
    public void Stop() => _cts.Cancel();

    private void ShowAvailable()
    {
        using var dark = Look.Dark();
        ScrollViewer? notes = null;
        if (_notes)
        {
            var lines = new StackPanel();
            foreach (var line in _info.Notes.Count > 0 ? _info.Notes : ["No release notes."]) lines.Children.Add(Lines(line).Gap(bottom: 6));
            foreach (TextBlock t in lines.Children) t.Foreground = Look.Text;
            notes = Look.Scroller(lines).Gap(left: 10, top: 12, right: 6, bottom: 2);
        }
        Put($"NotWin {_version} is available", null, notes, notes is null ? 0 : NotesRoom,
        [
            Tile("doc", _notes ? "Hide notes" : "What's new", () => { _notes = !_notes; ShowAvailable(); }),
            Tile("x", "Later", _close),
            Tile("dl", "Update now", Start, meant: true),
        ]);
    }

    private async void Start()
    {
        if (_running) return;
        _running = true;
        ShowProgress($"Downloading NotWin {_version}", "0%", "You can keep working. Closing this card stops the download.");
        var progress = new Progress<double>(share => // posts back to this UI thread
        {
            if (!_running) return;
            _state.Text = $"{Math.Clamp(share, 0, 1) * 100:F0}%";
            Reach(share);
        });
        try { await _startUpdate(progress, phase => Dispatcher.Invoke(() => OnPhase(phase)), _cts.Token); }
        catch (OperationCanceledException) { /* the window was closed */ }
        catch (Exception) { OnPhase(UpdateService.Phase.Failed); }
    }

    private void OnPhase(UpdateService.Phase phase)
    {
        if (phase == UpdateService.Phase.Installing)
        {
            _running = false; // a late step of the download must not write over this
            ShowProgress($"Installing NotWin {_version}", "", "Windows asks for your permission. NotWin closes and comes back by itself.");
            Reach(1);
        }
        else if (phase == UpdateService.Phase.Failed)
        {
            _running = false;
            if (_cts.IsCancellationRequested) return;
            using var dark = Look.Dark();
            Put("The update did not finish", null, Lines("Nothing was changed. Try again, or get the latest NotWin-Setup.exe from GitHub.").Gap(left: 10, top: 10, right: 10), 30,
                [Tile("x", "Close", _close), Tile("rot", "Try again", Start, meant: true)]);
        }
    }

    private void ShowProgress(string title, string state, string says)
    {
        using var dark = Look.Dark();
        PutProgress(title, _state = Look.Mono(state), says);
    }
}

/// <summary>The window around <see cref="UpdateView"/>; one at a time, like Settings.</summary>
public sealed class UpdateWindow : Window
{
    private static UpdateWindow? s_open;

    private UpdateWindow(UpdateService.UpdateInfo info, Func<IProgress<double>, Action<UpdateService.Phase>, CancellationToken, Task> startUpdate)
    {
        Motion.Smooth(this); // quick pop in, quicker fade out, matching the rest of the shell
        Title = "NotWin Update";
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        NotWin.Theme.Plate.SetKeys(this, true); // Tab and Enter work in it
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var view = new UpdateView(info, startUpdate, Close);
        Content = view;

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        Closed += (_, _) => { view.Stop(); if (s_open == this) s_open = null; };
        Loaded += (_, _) =>
        {
            ForegroundNative.Activate(new WindowInteropHelper(this).Handle);
            Activate();
        };
    }

    /// <summary>Shows the update window, or brings the open one to the front (single instance, like Settings).</summary>
    public static void ShowOrActivate(UpdateService.UpdateInfo info, Func<IProgress<double>, Action<UpdateService.Phase>, CancellationToken, Task> startUpdate)
    {
        if (s_open is not null)
        {
            s_open.Activate();
            ForegroundNative.Activate(new WindowInteropHelper(s_open).Handle);
            return;
        }
        s_open = new UpdateWindow(info, startUpdate);
        s_open.Show();
    }
}
