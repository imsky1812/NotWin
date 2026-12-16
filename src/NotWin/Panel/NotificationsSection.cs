using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using NotWin.Core;
using NotWin.Core.Panel;
using NotWin.Dock;
using NotWin.Notifications;

using NotWin.Theme;

namespace NotWin.Panel;

/// <summary>
/// The panel's notifications (spec §6.3): grouped by app (count + newest text), ✕ dismisses a group, "Clear all",
/// a click opens the app. Plus the one-time guided tip about Windows' own pop-ups (the user flips the setting; we
/// never change it). Rebuilt when the panel opens and whenever the list changes while it is open.
/// </summary>
public sealed class NotificationsSection
{
    private readonly StackPanel _host;
    private readonly NotificationService _service;
    private readonly Func<ShellSettings> _settings;
    private readonly Action<Func<ShellSettings, ShellSettings>> _update;
    private readonly Action _closePanel;
    private readonly Func<bool> _panelOpen;
    private readonly AppIconCache _icons = new();
    private readonly HashSet<string> _dismissing = new(StringComparer.OrdinalIgnoreCase); // groups mid dismiss-animation
    private int _version;

    public NotificationsSection(StackPanel host, NotificationService service, Func<ShellSettings> settings,
        Action<Func<ShellSettings, ShellSettings>> update, Action closePanel, Func<bool> panelOpen)
    {
        _host = host;
        _service = service;
        _settings = settings;
        _update = update;
        _closePanel = closePanel;
        _panelOpen = panelOpen;
        _service.ListChanged += () => { if (_panelOpen()) _ = RefreshAsync(); };
    }

    public async Task RefreshAsync()
    {
        var version = ++_version;
        var items = _service.Available ? await _service.GetAllAsync() : [];
        if (version != _version) return; // a newer refresh is on its way
        Render(NotificationGroups.Build(items));
    }

    private void Render(IReadOnlyList<NotificationGroup> groups)
    {
        _host.Children.Clear();

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        if (groups.Count > 0)
        {
            var clear = Label("CLEAR ALL");
            clear.Cursor = Cursors.Hand;
            clear.MouseLeftButtonUp += (_, _) => _service.ClearAll();
            DockPanel.SetDock(clear, System.Windows.Controls.Dock.Right);
            header.Children.Add(clear);
        }
        header.Children.Add(Label("NOTIFICATIONS"));
        _host.Children.Add(header);

        if (!_settings().BannerTipDismissed && _service.Available) _host.Children.Add(BannerTip());

        if (!_service.Available)
        {
            _host.Children.Add(Dim(_service.UnavailableReason switch
            {
                "no package identity" => "Notifications need the NotWin package. Run build\\install.ps1.",
                "access denied" => "Notification access is off for NotWin.",
                _ => "Notifications are unavailable.",
            }));
            return;
        }
        if (groups.Count == 0) { _host.Children.Add(EmptyState()); return; }
        // Skip a group whose card is mid dismiss-animation: a refresh racing the animation must not re-add it at full
        // opacity (it would flash back before Remove lands). It reappears if it still has items once the animation ends.
        foreach (var g in groups) if (!_dismissing.Contains(g.AppId)) _host.Children.Add(Card(g));
    }

    // Mockup .nc: Shell.Card, radius 18, padding 12/14; 32 px icon circle; app + count SemiBold 13; text 12 Shell.Soft; ✕ top right.
    private Border Card(NotificationGroup g)
    {
        var icon = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(16),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 12, 0),
            Child = new Image { Width = 20, Height = 20, Source = string.IsNullOrEmpty(g.AppId) ? null : _icons.Get(g.AppId, 40) },
        }.Themed(Border.BackgroundProperty, "Shell.Tile");
        var title = new TextBlock
        {
            Text = g.Count > 1 ? $"{g.AppName}  ·  {g.Count}" : g.AppName, FontSize = 13, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 20, 0),
        };
        var summary = new TextBlock
        {
            Text = g.LatestText, FontSize = 12,
            TextWrapping = TextWrapping.Wrap, MaxHeight = 34, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0),
        }.Themed(TextBlock.ForegroundProperty, "Shell.Soft");
        var text = new StackPanel { Children = { title, summary } };

        // A grouped app (2+) can expand to show each notification; collapsed, it shows just the newest (the summary).
        if (g.Count > 1)
        {
            var items = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 4, 0, 0) };
            foreach (var it in g.Items) items.Children.Add(ItemRow(it));

            var toggleLabel = Label($"SHOW ALL · {g.Count}");
            var toggle = new Border { Padding = new Thickness(0, 7, 0, 1), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = toggleLabel };
            toggle.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true; // don't open the app or close the panel
                var expand = items.Visibility != Visibility.Visible;
                items.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
                summary.Visibility = expand ? Visibility.Collapsed : Visibility.Visible;
                toggleLabel.Text = expand ? "SHOW LESS" : $"SHOW ALL · {g.Count}";
            };
            text.Children.Add(items);
            text.Children.Add(toggle);
        }

        var row = new DockPanel();
        row.Children.Add(icon);
        row.Children.Add(text);

        var close = new TextBlock
        {
            Text = "✕", FontSize = 12, Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, ToolTip = "Dismiss all",
        }.Themed(TextBlock.ForegroundProperty, "Shell.Faint");

        var card = new Border
        {
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 8), Cursor = Cursors.Hand,
            Child = new Grid { Children = { row, close } },
        }.Themed(Border.BackgroundProperty, "Shell.Card");
        card.MouseEnter += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "Shell.Hover");
        card.MouseLeave += (_, _) => card.SetResourceReference(Border.BackgroundProperty, "Shell.Card");
        card.MouseLeftButtonUp += (_, _) =>
        {
            if (g.AppId == NotificationService.UpdateAppId) _service.RaiseUpdateClicked();
            else _service.OpenApp(g.AppId);
            _closePanel();
        };
        close.MouseLeftButtonUp += (_, e) => { e.Handled = true; DismissCard(card, g.AppId, () => _service.Remove(g.Ids)); };
        return card;
    }

    // Dismissing a group: recede and fade the card, then collapse the gap so the list closes up before it leaves. The
    // group is suppressed in Render while this runs, so a notification arriving mid-animation can't flash the card back.
    private void DismissCard(Border card, string appId, Action onDone)
    {
        _dismissing.Add(appId);
        card.IsHitTestVisible = false;
        card.RenderTransformOrigin = new Point(0.5, 0.5);
        var scale = new ScaleTransform(1, 1);
        card.RenderTransform = scale;
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = TimeSpan.FromMilliseconds(170);
        card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, 0, fade) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0.94, fade) { EasingFunction = ease });
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 0.94, fade) { EasingFunction = ease });
        var collapse = new DoubleAnimation(card.ActualHeight, 0, TimeSpan.FromMilliseconds(170))
        {
            BeginTime = TimeSpan.FromMilliseconds(110),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
        };
        collapse.Completed += (_, _) => { _dismissing.Remove(appId); onDone(); };
        card.BeginAnimation(FrameworkElement.HeightProperty, collapse);
    }

    // One notification inside an expanded group: its text with the time it arrived, set off from its neighbours by a
    // hairline rule above so two notifications never read as one block. Clicks bubble to the card (opens the app).
    private static Border ItemRow(NotificationItem it)
    {
        var time = Label(RelativeTime(it.Time));
        time.VerticalAlignment = VerticalAlignment.Top;
        time.Margin = new Thickness(8, 1, 0, 0);
        DockPanel.SetDock(time, System.Windows.Controls.Dock.Right);
        var body = new TextBlock
        {
            Text = it.Text, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxHeight = 48, TextTrimming = TextTrimming.CharacterEllipsis,
        }.Themed(TextBlock.ForegroundProperty, "Shell.Soft");
        var row = new Border
        {
            Padding = new Thickness(0, 9, 0, 9),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Background = Brushes.Transparent,
            Child = new DockPanel { Children = { time, body } },
        };
        row.SetResourceReference(Border.BorderBrushProperty, "Shell.Line");
        return row;
    }

    // Compact "time ago" for a notification row (mono caps to match the labels): NOW / 4M / 2H / 3D.
    private static string RelativeTime(DateTimeOffset t)
    {
        var d = DateTimeOffset.Now - t;
        if (d < TimeSpan.FromMinutes(1)) return "NOW";
        if (d < TimeSpan.FromHours(1)) return $"{(int)d.TotalMinutes}M";
        if (d < TimeSpan.FromDays(1)) return $"{(int)d.TotalHours}H";
        return $"{(int)d.TotalDays}D";
    }

    private Border BannerTip()
    {
        var text = new TextBlock
        {
            Text = "New notifications appear in the notch. To stop Windows' pop-ups too, turn on Do not disturb, or turn off banners for chatty apps.",
            TextWrapping = TextWrapping.Wrap, FontSize = 12,
        }.Themed(TextBlock.ForegroundProperty, "Shell.Soft");
        var open = Button("Open settings", () => TilesSection.OpenSettings("ms-settings:notifications"));
        var gotIt = Button("Got it", () =>
        {
            _update(s => s with { BannerTipDismissed = true });
            _ = RefreshAsync();
        });
        gotIt.Margin = new Thickness(8, 0, 0, 0);
        return new Border
        {
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(14, 12, 14, 12), Margin = new Thickness(0, 0, 0, 8),
            Child = new StackPanel
            {
                Children =
                {
                    text,
                    new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0), Children = { open, gotIt } },
                },
            },
        }.Themed(Border.BackgroundProperty, "Shell.Card");
    }

    private static Border Button(string text, Action onClick)
    {
        var b = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(10, 6, 10, 6), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = text.ToUpperInvariant(), FontFamily = (FontFamily)Application.Current.FindResource("Font.Mono"), FontSize = 11, FontWeight = FontWeights.Medium },
        }.Themed(Border.BackgroundProperty, "Shell.Tile");
        b.MouseLeftButtonUp += (_, _) => onClick();
        return b;
    }

    private static TextBlock Label(string text) => new TextBlock
    {
        Text = text, FontFamily = (FontFamily)Application.Current.FindResource("Font.Mono"), FontSize = 11,
        FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center,
    }.Themed(TextBlock.ForegroundProperty, "Shell.Dim");

    private static TextBlock Dim(string text) => new TextBlock
    {
        Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(2, 0, 0, 4),
    }.Themed(TextBlock.ForegroundProperty, "Shell.Dim");

    // Empty state (user 2026-12-16): a rounded card like a notification card, but one centred dim line, so the
    // NOTIFICATIONS section always has a filled box rather than a bare line of text when nothing is pending. It fades
    // and rises in on appear (a soft check-mark cue would be noise here — keep it calm, matching the Nothing feel).
    private static Border EmptyState()
    {
        var box = new Border
        {
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(14, 20, 14, 20),
            Opacity = 0,
            Child = new TextBlock
            {
                Text = "No notifications", FontSize = 12.5,
                HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center,
            }.Themed(TextBlock.ForegroundProperty, "Shell.Dim"),
        }.Themed(Border.BackgroundProperty, "Shell.Card");
        var slide = new TranslateTransform(0, 10);
        box.RenderTransform = slide;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        box.Loaded += (_, _) =>
        {
            box.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(360)) { EasingFunction = ease });
        };
        return box;
    }
}
