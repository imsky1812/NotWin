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
/// The "Update available" window (what's-new, 2026-12-04): shows the newer release's version and its release-notes
/// lines, then lets the user download+run the installer (Update now) or dismiss (Later). Nothing is fetched until
/// Update now is pressed — the click handler is <see cref="UpdateService.DownloadAndRunAsync"/>, passed in. Built in
/// code in the shell style like <see cref="Settings.SettingsWindow"/>; one instance, Esc or Later closes. All update
/// logic (version compare, notes parsing, trusted-asset download) lives in tested code, so this window stays thin.
/// </summary>
public sealed class UpdateWindow : Window
{
    private const double ShellWidth = 360;
    private static UpdateWindow? s_open;

    private UpdateWindow(UpdateService.UpdateInfo info, Action onUpdateNow)
    {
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
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = DashChrome.Font;
        Foreground = DashChrome.Text;

        var body = new StackPanel();

        // Header: red dot + "UPDATE" in the mono face, with the round ✕ chip — the notch's language.
        var head = new DockPanel { Margin = new Thickness(2, 0, 0, 16) };
        DockPanel.SetDock(head, System.Windows.Controls.Dock.Top);
        head.Children.Add(CloseChip());
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = DashChrome.Red, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        titleRow.Children.Add(new TextBlock { Text = "UPDATE", FontFamily = DashChrome.Mono, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = DashChrome.Text, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(titleRow);
        body.Children.Add(head);

        // Version line.
        body.Children.Add(DashChrome.Body($"NotWin {info.Version} is available", 16, FontWeights.SemiBold, DashChrome.Text));

        // "What's new" notes: a vertical list of the parsed lines, or a fallback when there are none. Capped height
        // with a scroll viewer so a long changelog never pushes the buttons off screen.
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
        body.Children.Add(new ScrollViewer
        {
            Content = notes, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        });

        // Buttons: Update now (prominent) downloads + runs then closes; Later just closes.
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var later = Secondary("Later");
        later.MouseLeftButtonUp += (_, _) => Close();
        var updateNow = Primary("Update now");
        updateNow.MouseLeftButtonUp += (_, _) => { onUpdateNow(); Close(); };
        buttons.Children.Add(later);
        buttons.Children.Add(updateNow);
        body.Children.Add(buttons);

        // The rounded shell, in the notch's materials.
        Content = new Border
        {
            Background = DashChrome.TileBrush, BorderBrush = DashChrome.Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(22), Padding = new Thickness(20), Child = body,
        };

        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        Closed += (_, _) => { if (s_open == this) s_open = null; };
        Loaded += (_, _) =>
        {
            ForegroundNative.Activate(new WindowInteropHelper(this).Handle);
            Activate();
        };
    }

    /// <summary>Shows the update window, or brings the open one to the front (single instance, like Settings).</summary>
    public static void ShowOrActivate(UpdateService.UpdateInfo info, Action onUpdateNow)
    {
        if (s_open is not null)
        {
            s_open.Activate();
            ForegroundNative.Activate(new WindowInteropHelper(s_open).Handle);
            return;
        }
        s_open = new UpdateWindow(info, onUpdateNow);
        s_open.Show();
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
