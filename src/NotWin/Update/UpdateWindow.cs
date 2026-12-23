using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using NotWin.Native;
using NotWin.Notch.Dashboard;
using NotWin.Theme;

namespace NotWin.Update;

/// <summary>
/// The update window (what's-new 2026-12-04; in-window download/install 2026-12-19). Shows the newer release's version
/// and notes, then — on "Update now" — swaps its own content to a styled "Downloading…" progress view and an
/// "Installing…" view, in place of the installer's old native message boxes. The installer runs quietly and restarts
/// NotWin, so the "done" confirmation is a notch card on the next launch (App). Built in code in the shell style; all
/// update logic (version compare, notes, trusted-asset download, phases) lives in tested code, so this window stays thin.
/// </summary>
public sealed class UpdateWindow : Window
{
    private const double ShellWidth = 360;
    private static UpdateWindow? s_open;

    private readonly Func<IProgress<double>, Action<UpdateService.Phase>, CancellationToken, Task> _startUpdate;
    private readonly StackPanel _body = new();
    private readonly CancellationTokenSource _cts = new();
    private Border? _progressFill;
    private bool _running; // once the download/install starts, closing cancels it

    private UpdateWindow(UpdateService.UpdateInfo info, Func<IProgress<double>, Action<UpdateService.Phase>, CancellationToken, Task> startUpdate)
    {
        _startUpdate = startUpdate;
        Motion.Smooth(this); // quick pop in, quicker fade out, matching the rest of the shell
        Title = "NotWin Update";
        Width = ShellWidth + 2 * 20; // content width plus the border padding
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        NotWin.Theme.Plate.SetKeys(this, true); // Tab and Enter work in it
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = DashChrome.Font;
        Foreground = DashChrome.Text;

        _body.Children.Add(Header());
        ShowAvailable(info);

        // The rounded shell, in the notch's materials.
        Content = new Border
        {
            Background = DashChrome.TileBrush, BorderBrush = DashChrome.Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(20), Child = _body,
        };

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        Closed += (_, _) => { _cts.Cancel(); if (s_open == this) s_open = null; };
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

    // ---- views (everything below the header is swapped in place) ----

    private void ShowAvailable(UpdateService.UpdateInfo info)
    {
        ClearBelowHeader();

        _body.Children.Add(DashChrome.Body($"NotWin {info.Version} is available", 16, FontWeights.SemiBold, DashChrome.Text));

        var notes = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        if (info.Notes.Count == 0)
        {
            notes.Children.Add(DashChrome.Body("No release notes.", 13, FontWeights.Normal, DashChrome.Text));
        }
        else
        {
            foreach (var line in info.Notes)
            {
                var t = DashChrome.Body(line, 13, FontWeights.Normal, DashChrome.Text);
                t.TextWrapping = TextWrapping.Wrap;
                t.Margin = new Thickness(0, 0, 0, 6);
                notes.Children.Add(t);
            }
        }
        _body.Children.Add(new ScrollViewer
        {
            Content = notes, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var later = Secondary("Later");
        later.MouseLeftButtonUp += (_, _) => Close();
        var updateNow = Primary("Update now");
        updateNow.MouseLeftButtonUp += (_, _) => StartUpdate();
        buttons.Children.Add(later);
        buttons.Children.Add(updateNow);
        _body.Children.Add(buttons);
    }

    private void StartUpdate()
    {
        if (_running) return;
        _running = true;
        ShowProgress("Downloading…", indeterminate: false);
        var progress = new Progress<double>(f => SetProgress(f)); // posts back to this UI thread
        _ = RunAsync(progress);
    }

    private async Task RunAsync(IProgress<double> progress)
    {
        try
        {
            await _startUpdate(progress, phase => Dispatcher.Invoke(() => OnPhase(phase)), _cts.Token);
        }
        catch (OperationCanceledException) { /* the window was closed */ }
        catch (Exception) { Dispatcher.Invoke(() => OnPhase(UpdateService.Phase.Failed)); }
    }

    private void OnPhase(UpdateService.Phase phase)
    {
        switch (phase)
        {
            case UpdateService.Phase.Installing:
                ShowProgress("Installing…", indeterminate: true); // NotWin is about to restart from under us
                break;
            case UpdateService.Phase.Failed:
                ShowFailed();
                break;
        }
    }

    // Downloading / Installing: a centred label and a progress bar, matching the notch's materials.
    private void ShowProgress(string label, bool indeterminate)
    {
        ClearBelowHeader();

        _body.Children.Add(new TextBlock
        {
            Text = label, FontFamily = DashChrome.Font, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = DashChrome.Text,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 18),
        });

        var track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = DashChrome.Chip, Width = ShellWidth, HorizontalAlignment = HorizontalAlignment.Left };
        _progressFill = new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = DashChrome.Accent, Width = indeterminate ? ShellWidth : 0, HorizontalAlignment = HorizontalAlignment.Left };
        _body.Children.Add(new Grid { Width = ShellWidth, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, indeterminate ? 6 : 0), Children = { track, _progressFill } });

        if (indeterminate)
            _body.Children.Add(new TextBlock
            {
                Text = "Please don't close NotWin.", FontFamily = DashChrome.Mono, FontSize = 11, Foreground = DashChrome.Dim,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0),
            });
    }

    private void SetProgress(double fraction)
    {
        if (_progressFill is null) return;
        _progressFill.Width = ShellWidth * Math.Clamp(fraction, 0, 1);
    }

    private void ShowFailed()
    {
        ClearBelowHeader();
        _body.Children.Add(new TextBlock
        {
            Text = "Update failed", FontFamily = DashChrome.Font, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = DashChrome.Text,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 6),
        });
        _body.Children.Add(new TextBlock
        {
            Text = "The download didn't finish. You can get the latest NotWin-Setup.exe from GitHub.",
            FontFamily = DashChrome.Font, FontSize = 13, Foreground = DashChrome.Dim, TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 16),
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        var close = Primary("Close");
        close.MouseLeftButtonUp += (_, _) => Close();
        buttons.Children.Add(close);
        _body.Children.Add(buttons);
    }

    private void ClearBelowHeader()
    {
        while (_body.Children.Count > 1) _body.Children.RemoveAt(1);
    }

    // ---- chrome ----

    private DockPanel Header()
    {
        // Header: red dot + "UPDATE" in the mono face, with the round ✕ chip — the notch's language.
        var head = new DockPanel { Margin = new Thickness(2, 0, 0, 16) };
        head.Children.Add(CloseChip());
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = DashChrome.Accent, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        titleRow.Children.Add(new TextBlock { Text = "UPDATE", FontFamily = DashChrome.Mono, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = DashChrome.Text, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(titleRow);
        return head;
    }

    private Border CloseChip()
    {
        var chip = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = DashChrome.Chip, Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "✕", FontSize = 12, Foreground = DashChrome.Text, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        chip.MouseEnter += (_, _) => chip.Background = DashChrome.ChipHover;
        chip.MouseLeave += (_, _) => chip.Background = DashChrome.Chip;
        chip.MouseLeftButtonUp += (_, _) => Close();
        DockPanel.SetDock(chip, System.Windows.Controls.Dock.Right);
        return chip;
    }

    // The accent button: filled with the foreground colour, dark text — the shell's primary pill.
    private static Border Primary(string text) => new()
    {
        Background = DashChrome.Text, CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 8, 18, 8), Cursor = Cursors.Hand,
        Child = new TextBlock { Text = text, FontFamily = DashChrome.Font, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = DashChrome.Dark },
    };

    // The quiet button: a chip, so Later reads as the lesser choice next to Update now.
    private static Border Secondary(string text)
    {
        var pill = new Border
        {
            Background = DashChrome.Chip, CornerRadius = new CornerRadius(12), Padding = new Thickness(18, 8, 18, 8),
            Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = text, FontFamily = DashChrome.Font, FontSize = 13, FontWeight = FontWeights.Medium, Foreground = DashChrome.Text },
        };
        pill.MouseEnter += (_, _) => pill.Background = DashChrome.ChipHover;
        pill.MouseLeave += (_, _) => pill.Background = DashChrome.Chip;
        return pill;
    }
}
