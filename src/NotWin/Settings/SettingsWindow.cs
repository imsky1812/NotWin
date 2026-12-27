using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core;
using NotWin.Core.Forecast;
using NotWin.Forecast;
using NotWin.GoogleCalendar;
using NotWin.Native;
using NotWin.Notch.Dashboard;

using NotWin.Theme;

namespace NotWin.Settings;

/// <summary>
/// NotWin's settings (spec §6.7, Plan 4 contents): weather city, start with Windows, keep dock visible, and
/// Quit. Opened from the notch's Settings tile, the gear in the open notch's corner, NotWin's entry in Start, and the dock's start-button menu.
/// One instance; Esc or ✕ closes. Widget scale and wallpaper arrive with Plan 5.
/// </summary>
public sealed class SettingsWindow : Window
{
    private const double ColW = 320, CardGap = 16;
    private static SettingsWindow? s_open;
    private static Action? s_reopen;
    private readonly Func<ShellSettings> _settings;
    private readonly Action<bool> _setStart, _setKeep;
    private readonly Action<WeatherPlace> _saveWeather;
    private readonly WeatherService? _weather;
    private readonly TextBox _city;
    private readonly TextBlock _cityStatus;
    private readonly Border _startToggle = new(), _keepToggle = new(), _previewToggle = new(), _filesToggle = new();
    private DockEffects? _effects;
    private readonly GoogleCalendarService? _calendar;
    private readonly StackPanel _calendarHost = new();
    private readonly TextBox _clientId = SettingsFields.Text();
    private readonly PasswordBox _clientSecret = SettingsFields.Secret();

    /// <summary>Plan 5 widget settings: widget size (S/M/L), entering widget edit mode, and (Plan 13) the theme.</summary>
    /// <param name="IsDark">True while Windows is in dark mode; with <paramref name="SetDark"/>, the Theme row.</param>
    /// <summary>Plan 7 switch: window previews in the dock.</summary>
    public sealed record DockEffects(Action<bool> SetPreviews, Action<bool>? SetFiles = null, PartOptions? Parts = null);

    /// <summary>NotWin's own parts in place of Windows' (2026-12-23), each with its switch.</summary>
    /// <param name="ChooseDefault">Opens Windows' page where the user makes a program the usual one; null when they are not installed.</param>
    public sealed record PartOptions(IReadOnlyList<PartSwitch> Rows, Action<string>? ChooseDefault)
    {
        /// <summary>Opens Windows' page with the switch for its own bar of layouts, which comes in the same place.</summary>
        public Action? WindowsSnapBar { get; init; }
    }
    public sealed record PartSwitch(string Label, Func<bool> Get, Action<bool> Set);

    /// <summary>Plan 9 sync: the folder (null = off), the status line, and choosing / clearing the folder.</summary>
    public sealed record SyncOptions(Func<string?> Folder, Func<string> Status, Action<string?> SetFolder);

    /// <summary>Plan 15: the custom wallpaper — whether one is set, choosing an image, and clearing back to default.</summary>
    public sealed record WallpaperOptions(Func<bool> HasCustom, Action<string> SetImage, Action Clear);

    public sealed record WidgetOptions(Action<string> SetScale, Action EditWidgets, Func<bool>? IsDark = null, Func<bool, Task>? SetDark = null)
    {
        public Func<string?>? Accent { get; init; }
        public Action<string>? SetAccent { get; init; }
        public LayoutOptions? Layouts { get; init; }
    }

    /// <summary>Saved looks: use one, go back to what was before, keep the present one.</summary>
    public sealed record LayoutOptions(LayoutShelf Shelf, Action<SharedLayout> Use, Action Back);

    /// <summary>
    /// Update checker (2026-12-04): the current version string, a manual "Check now" that returns a status line, and
    /// <see cref="ShowWhatsNew"/> — opens the what's-new window for the available update (no-op when none is).
    /// </summary>
    public sealed record UpdateOptions(Func<string> CurrentVersion, Func<Task<string>> CheckNow, Action ShowWhatsNew);

    private SettingsWindow(Func<ShellSettings> settings, Action<bool> setStart, Action<bool> setKeep, WeatherService? weather,
        Action<WeatherPlace> saveWeather, Action quit, WidgetOptions? widgets, DockEffects? effects = null,
        GoogleCalendarService? calendar = null, SyncOptions? sync = null, WallpaperOptions? wallpaper = null, UpdateOptions? update = null)
    {
        NotWin.Theme.Motion.Smooth(this); // quick pop in, quicker fade out (Plan 13 follow-up)
        _effects = effects;
        _calendar = calendar;
        _settings = settings;
        _setStart = setStart;
        _setKeep = setKeep;
        _weather = weather;
        _saveWeather = saveWeather;
        Title = "NotWin Settings";
        Theme.Plate.SetKeys(this, true); // Tab reaches every button, Enter or Space presses it
        Width = 2 * ColW + CardGap + 2 * 20; // two columns plus the card gap and the border padding
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        // Not topmost (user 2026-12-05): Settings behaves like a normal window, so clicking the active app sends it behind
        // instead of hovering over everything.
        Topmost = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = DashChrome.Font;
        Foreground = DashChrome.Text;

        var cards = new List<Border>();
        var head = new DockPanel { Margin = new Thickness(2, 0, 0, 18) };
        DockPanel.SetDock(head, System.Windows.Controls.Dock.Top);
        head.Children.Add(CloseChip());
        head.Children.Add(TitleRow());

        // Weather city (spec §6.5: a city the user types in Settings).
        _city = new TextBox
        {
            Background = Brushes.Transparent, Foreground = DashChrome.Text, CaretBrush = DashChrome.Text, // the rounded Border paints the field
            BorderThickness = new Thickness(0), FontFamily = DashChrome.Font, FontSize = 13, Padding = new Thickness(10, 8, 10, 8),
            Text = settings().Weather?.Name ?? "",
        };
        System.Windows.Automation.AutomationProperties.SetName(_city, "City for the weather");
        _city.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = SetCityAsync(); } };
        var set = Pill("Set");
        set.MouseLeftButtonUp += (_, _) => _ = SetCityAsync();
        var cityRow = new DockPanel();
        set.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(set, System.Windows.Controls.Dock.Right);
        cityRow.Children.Add(set);
        cityRow.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = DashChrome.Chip, Child = _city, ClipToBounds = true });
        _cityStatus = DashChrome.Label(PlaceText(settings().Weather) ?? "Type a city and press Enter");
        _cityStatus.Margin = new Thickness(2, 10, 0, 0);
        cards.Add(Card("WEATHER", cityRow, _cityStatus));

        // Google Calendar (Plan 6): the guided setup, sign-in and status.
        if (calendar is not null)
        {
            _clientId.Text = calendar.SavedClientId ?? "";
            System.Windows.Automation.AutomationProperties.SetName(_clientId, "Client ID");
            System.Windows.Automation.AutomationProperties.SetName(_clientSecret, "Client secret");
            PaintCalendar();
            calendar.Changed += PaintCalendar;
            Closed += (_, _) => calendar.Changed -= PaintCalendar;
            cards.Add(Card("GOOGLE CALENDAR", _calendarHost));
        }

        if (widgets is not null) AddWidgetSections(cards, widgets);

        // Sync (Plan 9): settings, notes and alarms kept in a folder you pick, for your other PCs.
        if (sync is not null)
        {
            var host = new StackPanel();
            void PaintSync()
            {
                host.Children.Clear();
                var folder = sync.Folder();
                var about = DashChrome.Body(folder is null
                    ? "Keep settings, pins, widgets, notes and alarms in a folder (e.g. OneDrive) so your other PCs get them. The Google sign-in and photos stay on each PC."
                    : folder, 12, FontWeights.Normal, DashChrome.Dim);
                about.TextWrapping = TextWrapping.Wrap;
                host.Children.Add(about);
                var row = new FilledRow { Margin = new Thickness(0, 10, 0, 0) };
                var choose = Pill(folder is null ? "Choose folder…" : "Change…");
                choose.MouseLeftButtonUp += (_, _) =>
                {
                    var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder to sync NotWin through" };
                    if (dialog.ShowDialog(this) == true) { sync.SetFolder(dialog.FolderName); PaintSync(); }
                };
                row.Children.Add(choose);
                if (folder is not null)
                {
                    var off = Pill("Turn off");
                    off.MouseLeftButtonUp += (_, _) => { sync.SetFolder(null); PaintSync(); };
                    row.Children.Add(off);
                }
                host.Children.Add(row);
                var status = DashChrome.Label(sync.Status());
                status.Margin = new Thickness(2, 8, 0, 0);
                host.Children.Add(status);
            }
            PaintSync();
            cards.Add(Card("SYNC", host));
        }

        // Wallpaper (Plan 15): pick a picture; NotWin blurs it and lays the dot grid over it, in light and dark.
        if (wallpaper is not null)
        {
            var host = new StackPanel();
            void PaintWallpaper()
            {
                host.Children.Clear();
                var has = wallpaper.HasCustom();
                var about = DashChrome.Body(
                    "Pick any picture here or in Windows. NotWin blurs it and lays the dot grid over it, matched to light and dark.",
                    12, FontWeights.Normal, DashChrome.Dim);
                about.TextWrapping = TextWrapping.Wrap;
                host.Children.Add(about);
                var row = new FilledRow { Margin = new Thickness(0, 10, 0, 0) };
                var choose = Pill(has ? "Change…" : "Choose image…");
                choose.MouseLeftButtonUp += (_, _) =>
                {
                    var dialog = new Microsoft.Win32.OpenFileDialog
                    {
                        Title = "Choose a wallpaper", CheckFileExists = true,
                        Filter = "Images (*.jpg;*.jpeg;*.png;*.bmp;*.webp)|*.jpg;*.jpeg;*.png;*.bmp;*.webp|All files (*.*)|*.*",
                    };
                    if (dialog.ShowDialog(this) == true) { wallpaper.SetImage(dialog.FileName); PaintWallpaper(); }
                };
                row.Children.Add(choose);
                if (has)
                {
                    var def = Pill("Use default");
                    def.MouseLeftButtonUp += (_, _) => { wallpaper.Clear(); PaintWallpaper(); };
                    row.Children.Add(def);
                }
                host.Children.Add(row);
            }
            PaintWallpaper();
            cards.Add(Card("WALLPAPER", host));
        }

        // About / updates (update checker, 2026-12-04): current version + a manual check against GitHub releases.
        if (update is not null)
        {
            var host = new StackPanel();
            host.Children.Add(DashChrome.Body($"Version {update.CurrentVersion()}", 13, FontWeights.Normal, DashChrome.Text));
            var status = DashChrome.Label("Check GitHub for a newer version.");
            status.Margin = new Thickness(2, 10, 0, 0);

            // The "What's new…" pill opens the same update window as the panel row; hidden until a check finds an
            // update (ShowWhatsNew is a no-op when none is). It keys off the "is available" status text, the one
            // signal the manual check hands back (App.ShowSettings builds both strings together).
            var whatsNew = Pill("What's new…");
            whatsNew.Margin = new Thickness(0, 10, 0, 0);
            whatsNew.Visibility = Visibility.Collapsed;
            whatsNew.MouseLeftButtonUp += (_, _) => update.ShowWhatsNew();

            var check = Pill("Check now");
            check.Margin = new Thickness(0, 10, 0, 0);
            check.MouseLeftButtonUp += async (_, _) =>
            {
                status.Text = "Checking…";
                whatsNew.Visibility = Visibility.Collapsed;
                try
                {
                    var line = await update.CheckNow();
                    status.Text = line;
                    if (line.Contains("is available", StringComparison.Ordinal)) whatsNew.Visibility = Visibility.Visible;
                }
                catch { status.Text = "Couldn't check for updates right now."; }
            };
            host.Children.Add(check);
            host.Children.Add(whatsNew);
            host.Children.Add(status);
            cards.Add(Card("ABOUT", host));
        }

        var shell = new StackPanel();
        shell.Children.Add(ToggleRow("Start with Windows", _startToggle, () => _settings().StartWithWindows, _setStart));
        shell.Children.Add(ToggleRow("Keep dock visible", _keepToggle, () => _settings().KeepDockVisible, _setKeep));
        if (_effects is { } fx)
            shell.Children.Add(ToggleRow("Window previews in the dock", _previewToggle, () => _settings().WindowPreviews, fx.SetPreviews));
        if (_effects?.SetFiles is { } setFiles)
            shell.Children.Add(ToggleRow("Win+E opens NotWin Files", _filesToggle, () => _settings().FilesExplorer, setFiles));
        if (shell.Children.Count > 0) ((Border)shell.Children[^1]).Margin = new Thickness(0); // the card pads the bottom
        cards.Add(Card("SHELL", shell));

        if (_effects?.Parts is { } parts)
        {
            var host = new StackPanel();
            foreach (var p in parts.Rows) host.Children.Add(ToggleRow(p.Label, new Border(), p.Get, p.Set));
            var pills = new FilledRow { Margin = new Thickness(0, 4, 0, 0) };
            void Link(string text, Action open)
            {
                var pill = Pill(text);
                pill.Padding = new Thickness(10, 8, 10, 8); // two of them fit side by side
                ((TextBlock)pill.Child).FontSize = 12;
                pill.MouseLeftButtonUp += (_, _) => open();
                pills.Children.Add(pill);
            }
            if (parts.ChooseDefault is { } choose)
                foreach (var name in new[] { "Photos", "Notepad" }) Link($"{name} by default…", () => choose(name));
            if (parts.WindowsSnapBar is { } bar) Link("Windows' own layouts bar…", bar);
            if (pills.Children.Count > 0) host.Children.Add(pills);
            else ((Border)host.Children[^1]).Margin = new Thickness(0);
            cards.Add(Card("INSTEAD OF WINDOWS", host));
        }

        var quitText = DashChrome.Body("Quit NotWin", 13, FontWeights.SemiBold, DashChrome.Red);
        quitText.HorizontalAlignment = HorizontalAlignment.Center;
        var quitRow = new Border
        {
            Background = Brushes.Transparent, BorderBrush = DashChrome.FrozenArgb(0x55, 0xE0, 0x1F, 0x25), BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(16), Cursor = Cursors.Hand, Padding = new Thickness(0, 12, 0, 12), Margin = new Thickness(0, 4, 0, 0), Child = quitText,
        };
        quitRow.MouseEnter += (_, _) => quitRow.Background = DashChrome.FrozenArgb(0x1F, 0xE0, 0x1F, 0x25);
        quitRow.MouseLeave += (_, _) => quitRow.Background = Brushes.Transparent;
        quitRow.MouseLeftButtonUp += (_, _) => { Close(); quit(); };
        DockPanel.SetDock(quitRow, System.Windows.Controls.Dock.Bottom);
        quitRow.Margin = new Thickness(0, CardGap, 0, 0);

        // Two columns (user 2026-11-27: the single tall column ran behind the dock). They end on
        // the same line, so the window is about half as tall and has no empty corner.
        var columns = BuildColumns(cards);

        Content = new Border
        {
            Background = (Brush)Application.Current.FindResource("Shell.Glass"),
            BorderBrush = (Brush)Application.Current.FindResource("Shell.Line"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(32), Padding = new Thickness(20),
            // The header (with ✕) and Quit stay put; the cards scroll only if they ever outgrow the screen.
            Child = new DockPanel
            {
                LastChildFill = true,
                Children =
                {
                    head,
                    quitRow,
                    new ScrollViewer
                    {
                        Content = columns, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, PanningMode = PanningMode.VerticalOnly,
                    },
                },
            },
        };
        SizeChanged += (_, _) => Fit();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        Closed += (_, _) => { s_open = null; ShellTheme.Changed -= OnThemeChanged; };
        ShellTheme.Changed += OnThemeChanged;
        Loaded += (_, _) =>
        {
            Fit();
            ForegroundNative.Activate(new WindowInteropHelper(this).Handle);
            Activate();
        };
    }

    // The theme changed while open (Theme row, the tile, or Windows): built again in the new colours.
    private void OnThemeChanged() => Dispatcher.BeginInvoke(() =>
    {
        if (s_open != this || s_reopen is not { } reopen) return;
        Motion.CloseNow(this); // at once: a fading window would still count as open and be "activated" instead
        reopen();
    });

    // Never taller than the work area, kept inside it, and clear of the floating dock (user 2026-11-27: Quit was hidden).
    private void Fit()
    {
        var (top, maxHeight) = SettingsLayout.Fit(ActualHeight, SystemParameters.WorkArea, Dock.DockAppBar.ReservedDip);
        if (Math.Abs(MaxHeight - maxHeight) > 0.5) MaxHeight = maxHeight;
        if (Math.Abs(Top - top) > 0.5) Top = top;
    }

    // Deals the section cards into two columns of the same height (so the window is shorter and more square).
    private static UIElement BuildColumns(List<Border> cards)
    {
        var columns = new CardColumns { ColumnWidth = ColW, Gap = CardGap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        foreach (var c in cards)
        {
            c.Margin = new Thickness(0);
            columns.Children.Add(c);
        }
        return columns;
    }

    /// <summary>Shows the settings window, or brings the open one to the front.</summary>
    public static void ShowOrActivate(Func<ShellSettings> settings, Action<bool> setStart, Action<bool> setKeep,
        WeatherService? weather, Action<WeatherPlace> saveWeather, Action quit, WidgetOptions? widgets = null, DockEffects? effects = null,
        GoogleCalendarService? calendar = null, SyncOptions? sync = null, WallpaperOptions? wallpaper = null, UpdateOptions? update = null)
    {
        if (s_open is not null)
        {
            s_open.Activate();
            ForegroundNative.Activate(new WindowInteropHelper(s_open).Handle);
            return;
        }
        s_reopen = () => ShowOrActivate(settings, setStart, setKeep, weather, saveWeather, quit, widgets, effects, calendar, sync, wallpaper, update);
        s_open = new SettingsWindow(settings, setStart, setKeep, weather, saveWeather, quit, widgets, effects, calendar, sync, wallpaper, update);
        s_open.Show();
    }

    // Widgets: size S / M / L (applies live) and "Edit widgets"; Theme: light / dark (Plan 13). The Wallpaper section was
    // removed (user 2026-11-26): the Lucent wallpaper now follows the theme and the photo frame.
    private void AddWidgetSections(List<Border> cards, WidgetOptions w)
    {
        var sizes = new FilledRow { Margin = new Thickness(0, 0, 0, 12) };
        void PaintSizes()
        {
            sizes.Children.Clear();
            foreach (var (key, label) in new[] { ("S", "Small"), ("M", "Medium"), ("L", "Large") })
            {
                var k = key;
                sizes.Children.Add(Choice(label, (_settings().WidgetScale ?? "M") == key, () => { w.SetScale(k); PaintSizes(); }));
            }
        }
        PaintSizes();
        var editLine = new DockPanel();
        var edit = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = editLine };
        var editArrow = DashChrome.Label("›");
        editArrow.FontSize = 14;
        DockPanel.SetDock(editArrow, System.Windows.Controls.Dock.Right);
        editLine.Children.Add(editArrow);
        editLine.Children.Add(DashChrome.Body("Edit widgets", 13, FontWeights.Normal));
        edit.MouseLeftButtonUp += (_, _) => { Close(); w.EditWidgets(); };
        cards.Add(Card("WIDGETS", sizes, edit));

        // Theme (user 2026-11-26): light or dark, the same as the Dark mode tile (Windows' theme and the Lucent wallpaper).
        if (w.SetDark is { } setDark && w.IsDark is { } isDark)
        {
            var themes = new FilledRow();
            void PaintThemes()
            {
                themes.Children.Clear();
                foreach (var (dark, label) in new[] { (false, "Light"), (true, "Dark") })
                {
                    var want = dark;
                    themes.Children.Add(Choice(label, isDark() == dark, async () =>
                    {
                        try { await setDark(want); }
                        catch (Exception e) { Log.Error("changing the theme failed", e); }
                    }));
                }
            }
            PaintThemes();
            if (w.SetAccent is { } setAccent)
            {
                themes.Margin = new Thickness(0, 0, 0, 14);
                cards.Add(Card("THEME", themes, AccentRow(w.Accent?.Invoke(), setAccent)));
            }
            else cards.Add(Card("THEME", themes));
        }
        if (w.Layouts is { } layouts) cards.Add(Card("LAYOUTS", LayoutRows(layouts, _settings, this)));
    }

    // The window is built again after a pick (the theme signal), so the ring moves by itself.
    internal static FrameworkElement AccentRow(string? now, Action<string> set)
    {
        var row = new FilledRow { Spread = true, Gap = 2, Margin = new Thickness(-3, 0, -3, 0) };
        foreach (var a in AccentColours.All)
        {
            var on = a.Id == AccentColours.Of(now).Id;
            var fill = new SolidColorBrush(Accent.Rgb(a.Fill));
            fill.Freeze();
            var ring = new Border
            {
                Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Cursor = Cursors.Hand, ToolTip = a.Name, Background = Brushes.Transparent,
                BorderThickness = new Thickness(2), BorderBrush = on ? DashChrome.Text : Brushes.Transparent,
                Child = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = fill },
            };
            System.Windows.Automation.AutomationProperties.SetName(ring, a.Name);
            ring.MouseLeftButtonUp += (_, _) => set(a.Id);
            row.Children.Add(ring);
        }
        return row;
    }

    internal static FrameworkElement LayoutRows(LayoutOptions o, Func<ShellSettings> settings, Window? owner)
    {
        var host = new StackPanel();
        var status = DashChrome.Label("");
        status.Style = new Style(typeof(TextBlock)) // no empty line while there is nothing to say
        {
            Triggers = { new Trigger { Property = TextBlock.TextProperty, Value = "", Setters = { new Setter(VisibilityProperty, Visibility.Collapsed) } } },
        };
        var name = new TextBox
        {
            Background = Brushes.Transparent, Foreground = DashChrome.Text, CaretBrush = DashChrome.Text, BorderThickness = new Thickness(0), MaxLength = SharedLayout.LongestName,
            FontFamily = DashChrome.Font, FontSize = 13, Padding = new Thickness(10, 8, 10, 8), Text = "My layout",
        };
        System.Windows.Automation.AutomationProperties.SetName(name, "Name of the layout");
        string? asked = null; // the one whose "Delete" was pressed once
        void Try(Action act)
        {
            try { act(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Info($"layouts: {e.GetType().Name}"); status.Text = "Windows didn't allow that"; }
        }
        Border Small(string text, Action act, bool strong = false)
        {
            var p = new Border
            {
                Background = strong ? DashChrome.Text : DashChrome.Chip, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 5, 12, 5), Cursor = Cursors.Hand,
                Child = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, Text = text, FontFamily = DashChrome.Font, FontSize = 12, FontWeight = FontWeights.Medium, Foreground = text == "Delete?" ? DashChrome.RedText : strong ? DashChrome.Dark : DashChrome.Text },
            };
            System.Windows.Automation.AutomationProperties.SetName(p, text);
            p.MouseLeftButtonUp += (_, _) => act();
            return p;
        }
        void Paint()
        {
            host.Children.Clear();
            var about = DashChrome.Body("Where your widgets and notch tiles are, their size and the accent colour. Your photos, apps, links and files are never in the file.", 12, FontWeights.Normal, DashChrome.Dim);
            about.TextWrapping = TextWrapping.Wrap;
            about.Margin = new Thickness(0, 0, 0, 10);
            host.Children.Add(about);
            foreach (var n in o.Shelf.Names())
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
                var pills = new FilledRow { Gap = 6, Margin = new Thickness(6, 0, 0, 0) };
                pills.Children.Add(Small("Use", () => { if (o.Shelf.Get(n) is { } l) o.Use(l); else status.Text = "That file can't be read"; }, true));
                pills.Children.Add(Small("Share\u2026", () =>
                {
                    var d = new Microsoft.Win32.SaveFileDialog { FileName = n + LayoutShelf.Kind, DefaultExt = LayoutShelf.Kind, Filter = "NotWin layout|*" + LayoutShelf.Kind };
                    if (o.Shelf.Get(n) is { } l && d.ShowDialog(owner) == true) Try(() => { File.WriteAllText(d.FileName, l.Text()); status.Text = "Saved. Send that file to anyone with NotWin."; });
                }));
                pills.Children.Add(Small(asked == n ? "Delete?" : "Delete", () =>
                {
                    if (asked != n) { asked = n; Paint(); return; }
                    asked = null;
                    Try(() => o.Shelf.Delete(n));
                    Paint();
                }));
                DockPanel.SetDock(pills, System.Windows.Controls.Dock.Right);
                row.Children.Add(pills);
                var label = DashChrome.Body(n, 13, FontWeights.Normal);
                (label.VerticalAlignment, label.TextTrimming) = (VerticalAlignment.Center, TextTrimming.CharacterEllipsis);
                row.Children.Add(label);
                host.Children.Add(row);
            }
            var keep = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var save = Pill("Save this one");
            System.Windows.Automation.AutomationProperties.SetName(save, "Save this one");
            save.Margin = new Thickness(8, 0, 0, 0);
            save.MouseLeftButtonUp += (_, _) => { Try(() => status.Text = $"Saved as {o.Shelf.Add(SharedLayout.From(settings(), name.Text))}"); Paint(); };
            DockPanel.SetDock(save, System.Windows.Controls.Dock.Right);
            keep.Children.Add(save);
            if (name.Parent is Border old) old.Child = null;
            keep.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = DashChrome.Chip, Child = name, ClipToBounds = true });
            host.Children.Add(keep);
            var more = new FilledRow { Gap = 6, Margin = new Thickness(0, 10, 0, 0) };
            more.Children.Add(Small("Open a file\u2026", () =>
            {
                var d = new Microsoft.Win32.OpenFileDialog { Filter = "NotWin layout|*" + LayoutShelf.Kind };
                if (d.ShowDialog(owner) != true) return;
                if (LayoutShelf.ReadFile(d.FileName) is not { } l) { status.Text = "That isn't a NotWin layout"; return; }
                Try(() => status.Text = $"Added {o.Shelf.Add(l)}. Press Use to see it.");
                Paint();
            }));
            if (settings().LayoutBefore is not null) more.Children.Add(Small("Go back to the one before", o.Back));
            host.Children.Add(more);
            status.Margin = new Thickness(2, 10, 0, 0);
            host.Children.Add(status);
        }
        Paint();
        return host;
    }

    // The Google Calendar section: signed in, the status and Refresh / Disconnect; otherwise the setup steps with
    // their links, the client ID and secret, and Connect (Cancel while the browser is open). The ID and secret boxes
    // are kept across repaints so typing is never lost; they are never logged.
    private void PaintCalendar()
    {
        if (_calendar is not { } c) return;
        _calendarHost.Children.Clear();
        if (c.Status == CalendarStatus.SignedIn)
        {
            _calendarHost.Children.Add(DashChrome.Label(c.StatusText.Length > 0 ? c.StatusText : "CONNECTED"));
            var row = new FilledRow { Margin = new Thickness(0, 10, 0, 0) };
            var refresh = Pill("Refresh");
            refresh.MouseLeftButtonUp += (_, _) => _ = c.RefreshAsync();
            var disconnect = Pill("Disconnect");
            disconnect.MouseLeftButtonUp += (_, _) => _ = c.DisconnectAsync();
            row.Children.Add(refresh);
            row.Children.Add(disconnect);
            _calendarHost.Children.Add(row);
            return;
        }
        foreach (var (step, name, url) in SettingsFields.GuideSteps)
        {
            var t = DashChrome.Body(step, 12, FontWeights.Normal, DashChrome.Dim);
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, 0, 0, 6);
            _calendarHost.Children.Add(t);
            if (name is null || url is null) continue;
            var link = DashChrome.Body(name + " ›", 13, FontWeights.SemiBold);
            link.Cursor = Cursors.Hand;
            link.Margin = new Thickness(0, 0, 0, 12);
            link.MouseLeftButtonUp += (_, _) => UnelevatedShell.Open(url, null, (m, _) => Log.Info("settings: " + m));
            _calendarHost.Children.Add(link);
        }
        _calendarHost.Children.Add(SettingsFields.Caption("CLIENT ID"));
        _calendarHost.Children.Add(SettingsFields.Frame(_clientId));
        _calendarHost.Children.Add(SettingsFields.Caption(c.HasSavedSecret ? "CLIENT SECRET (EMPTY: THE SAVED ONE IS USED)" : "CLIENT SECRET"));
        _calendarHost.Children.Add(SettingsFields.Frame(_clientSecret));
        var connect = Pill(c.Connecting ? "Cancel" : "Connect");
        connect.Margin = new Thickness(0, 12, 0, 0);
        connect.MouseLeftButtonUp += (_, _) =>
        {
            if (c.Connecting) { c.CancelConnect(); return; }
            _ = ConnectAsync(c);
        };
        _calendarHost.Children.Add(connect);
        var status = DashChrome.Label(c.StatusText.Length > 0 ? c.StatusText
            : "USE THE SAME GOOGLE ACCOUNT FROM START TO FINISH");
        status.TextWrapping = TextWrapping.Wrap;
        status.Margin = new Thickness(2, 8, 0, 0);
        _calendarHost.Children.Add(status);
    }

    private async Task ConnectAsync(GoogleCalendarService c)
    {
        try
        {
            if (await c.ConnectAsync(_clientId.Text, _clientSecret.Password)) _clientSecret.Clear();
        }
        finally
        {
            // Bring Settings back to the foreground after the browser sign-in, but without pinning it on top.
            if (IsLoaded) ForegroundNative.Activate(new WindowInteropHelper(this).Handle);
        }
    }

    private static string? PlaceText(WeatherPlace? p) =>
        p is null ? null : string.IsNullOrEmpty(p.Country) ? p.Name : $"{p.Name}, {p.Country}";

    private async Task SetCityAsync()
    {
        if (_weather is null) return;
        var city = _city.Text.Trim();
        if (city.Length == 0) return;
        _cityStatus.Text = "SEARCHING…";
        var (place, offline) = await _weather.FindAsync(city);
        if (place is null)
        {
            _cityStatus.Text = offline ? "OFFLINE" : "CITY NOT FOUND";
            return;
        }
        _saveWeather(place);
        _city.Text = place.Name;
        _cityStatus.Text = PlaceText(place)!.ToUpperInvariant();
    }

    // A section is its own rounded card (Plan 14, user 2026-11-27: a Nothing restyle): a mono label over its controls.
    internal static Border Card(string title, params UIElement[] body)
    {
        var inner = new StackPanel();
        inner.Children.Add(CardLabel(title));
        foreach (var e in body) inner.Children.Add(e);
        return new Border
        {
            Background = DashChrome.TileBrush, BorderBrush = DashChrome.Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20), Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 0, 0, 12), Child = inner,
        };
    }

    private static TextBlock CardLabel(string text)
    {
        var t = DashChrome.Label(text);
        t.FontFamily = DashChrome.Mono;
        t.FontSize = 10;
        t.Margin = new Thickness(0, 0, 0, 12);
        return t;
    }

    // The header: a red dot and "SETTINGS" in the mono face, with the red dot that closes.
    private static UIElement TitleRow()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = DashChrome.Accent, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = "SETTINGS", FontFamily = DashChrome.Mono, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = DashChrome.Text, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private Chip CloseChip()
    {
        var chip = Look.CloseDot(Close, 30);
        chip.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(chip, System.Windows.Controls.Dock.Right);
        return chip;
    }

    // A pill in a choice group (widget size, theme): filled when chosen.
    private static Border Choice(string label, bool on, Action pick)
    {
        var pill = new Border
        {
            Background = on ? DashChrome.Text : DashChrome.Chip, CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 6, 16, 6), Cursor = Cursors.Hand,
            Child = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, Text = label, FontFamily = DashChrome.Font, FontSize = 12, FontWeight = FontWeights.Medium, Foreground = on ? DashChrome.Dark : DashChrome.Text },
        };
        pill.MouseLeftButtonUp += (_, _) => pick();
        System.Windows.Automation.AutomationProperties.SetItemStatus(pill, on ? "Chosen" : "");
        return pill;
    }

    private static Border Pill(string text) => new()
    {
        Background = DashChrome.Text, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 8, 16, 8), Cursor = Cursors.Hand,
        Child = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, Text = text, FontFamily = DashChrome.Font, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = DashChrome.Dark },
    };

    private static Border ToggleRow(string label, Border host, Func<bool> get, Action<bool> set)
    {
        var line = new DockPanel();
        var row = new Border { Margin = new Thickness(0, 0, 0, 12), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = line };
        void Paint(bool moved = false)
        {
            host.Child = DashChrome.Toggle(get(), moved);
            System.Windows.Automation.AutomationProperties.SetName(row, $"{label} {(get() ? "on" : "off")}");
        }
        Paint();
        DockPanel.SetDock(host, System.Windows.Controls.Dock.Right);
        line.Children.Add(host);
        var text = DashChrome.Body(label, 13, FontWeights.Normal);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.TextWrapping = TextWrapping.Wrap; // a long one goes on a second line instead of ending in dots
        text.Margin = new Thickness(0, 0, 10, 0);
        line.Children.Add(text);
        row.MouseLeftButtonUp += (_, _) =>
        {
            var was = get();
            set(!was);
            if (get() != was) Clicks.Play(!was);
            Paint(get() != was);
        };
        return row;
    }
}

/// <summary>Where the settings window sits: never taller than the work area minus a margin, kept inside it and above the dock.</summary>
public static class SettingsLayout
{
    public const double Margin = 24;

    /// <param name="bottomReserve">Space to leave free at the bottom for the floating dock (user 2026-11-27: Quit was hidden behind it).</param>
    public static (double Top, double MaxHeight) Fit(double actualHeight, Rect workArea, double bottomReserve = 0)
    {
        var available = Math.Max(200, workArea.Height - 2 * Margin - bottomReserve);
        var height = Math.Min(actualHeight, available);
        var top = workArea.Top + Margin + (available - height) / 2; // centred in the band above the dock
        return (Math.Max(workArea.Top + Margin, top), available);
    }

    /// <summary>A split this close to the best one is as good: the panel shares the rest out between the cards.</summary>
    private const double Near = 24;

    /// <summary>
    /// Deals cards into two columns that end as close together as they can. Of the splits that are about as good, the one most like
    /// simply filling the shorter column wins, so the cards stay near their order.
    /// </summary>
    public static IReadOnlyList<int> Balance(IReadOnlyList<double> heights)
    {
        var simple = new int[heights.Count];
        double left = 0, right = 0;
        for (var i = 0; i < simple.Length; i++)
            if (right < left) { simple[i] = 1; right += heights[i]; }
            else left += heights[i];
        if (simple.Length is < 3 or > 16) return simple;

        IReadOnlyList<int> best = simple;
        var (bestOff, bestMoved) = (Math.Max(Near, Uneven(heights, simple)), 0);
        for (var bits = 0; bits < 1 << (simple.Length - 1); bits++) // the first card always stays at the top left
        {
            var split = new int[simple.Length];
            for (var i = 1; i < split.Length; i++) split[i] = bits >> (i - 1) & 1;
            var off = Math.Max(Near, Uneven(heights, split));
            var moved = split.Zip(simple).Count(p => p.First != p.Second);
            if (off < bestOff || (off == bestOff && moved < bestMoved)) (best, bestOff, bestMoved) = (split, off, moved);
        }
        return best;
    }

    /// <summary>How far apart the two columns end.</summary>
    public static double Uneven(IReadOnlyList<double> heights, IReadOnlyList<int> split)
    {
        var d = 0.0;
        for (var i = 0; i < heights.Count; i++) d += split[i] == 0 ? heights[i] : -heights[i];
        return Math.Abs(d);
    }
}

/// <summary>The Google Calendar section's text boxes and the guided setup text (Plan 6).</summary>
public static class SettingsFields
{
    /// <summary>
    /// The way in through Google's Personal mode (2026-12-28), numbered like the guide on the website: step, and the page
    /// it needs. <see cref="GoogleCalendarService"/> names step 3 when the Calendar API is off.
    /// </summary>
    public static readonly (string Step, string? Link, string? Url)[] GuideSteps =
    [
        ("1. Open Google's Personal mode page. Choose Desktop app, agree to the terms and press Continue.",
            "Open Personal mode", "https://console.cloud.google.com/auth/overview/personal"),
        ("2. Copy the client ID and secret into the boxes below. Google shows the secret only once.", null, null),
        ("3. Enable the Google Calendar API in that same project (personal-mode-app).",
            "Open the Calendar API", "https://console.cloud.google.com/apis/library/calendar-json.googleapis.com"),
        ("4. Press Connect and pick the same Google account.", "See the guide with pictures", "https://imsky1812.github.io/NotWin/calendar.html"),
    ];

    public static TextBox Text() => new()
    {
        Background = Brushes.Transparent, Foreground = DashChrome.Text, CaretBrush = DashChrome.Text, BorderThickness = new Thickness(0),
        FontFamily = DashChrome.Font, FontSize = 13, Padding = new Thickness(10, 8, 10, 8),
    };

    public static PasswordBox Secret() => new()
    {
        Background = Brushes.Transparent, Foreground = DashChrome.Text, CaretBrush = DashChrome.Text, BorderThickness = new Thickness(0),
        FontFamily = DashChrome.Font, FontSize = 13, Padding = new Thickness(10, 8, 10, 8),
    };

    /// <summary>The rounded #222 frame the weather city box uses; detaches the box from an earlier frame first.</summary>
    public static Border Frame(Control box)
    {
        if (box.Parent is Border old) old.Child = null;
        return new Border { CornerRadius = new CornerRadius(12), Background = DashChrome.Chip, Child = box, ClipToBounds = true };
    }

    public static TextBlock Caption(string text)
    {
        var t = DashChrome.Label(text);
        t.FontSize = 11;
        t.Margin = new Thickness(2, 6, 0, 6);
        return t;
    }
}
