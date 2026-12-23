using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using NotWin.Core.Files;
using NotWin.Files.Shell;
using NotWin.Notch;

namespace NotWin.Files.Ui;

/// <summary>One tab: where it is and has been, and what was selected and scrolled there.</summary>
internal sealed class Tab(string location)
{
    public FileHistory History { get; } = new(location);
    public FileSelection Selection { get; set; } = new();
    public Dictionary<string, double> Scrolled { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Everything inside the explorer's window. Commands are in FilesView.Commands.cs.</summary>
internal sealed partial class FilesView : Grid
{
    private readonly FilesEnv _env;
    private readonly List<Tab> _tabs;
    private int _tab;

    private readonly SideRail _rail;
    private readonly Grid _strip = new() { Height = 54 };
    private readonly Grid _header = new() { Margin = new(24, 22, 24, 20 - FilePane.Rim) };
    private readonly Grid _body = new() { Margin = new(24 - FilePane.Rim, 0, 10, 0) };
    private readonly Preview _preview = new() { Width = Preview.Wide, Margin = new(22, FilePane.Rim, 14, 0) };
    private readonly StackPanel _notice = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 80), Visibility = Visibility.Collapsed };
    private readonly ContentControl _dock = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 26), Focusable = false };
    private readonly Grid _over = new();
    private readonly Border _sheet;
    private DotMatrix? _count;
    private TextBox? _search;

    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer _settle = new() { Interval = TimeSpan.FromMilliseconds(300) }; // changes come in bursts
    private readonly DispatcherTimer _searchWait = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _saidFor = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly DispatcherTimer _devices = new() { Interval = TimeSpan.FromMilliseconds(600) }; // one device makes many announcements
    private readonly DispatcherTimer _waitForPhone = new() { Interval = TimeSpan.FromSeconds(2.5) }; // unlocking it announces nothing
    private FileSystemWatcher? _watcher;
    private CancellationTokenSource? _searching;
    private IReadOnlyList<DriveCard> _drives = [];
    private List<FileEntry> _all = [];
    private FolderLook _look = new(FileView.List, FileSort.Name, false);
    private bool _galleryPreview;
    private int _load, _binned;
    private string? _said;
    private string _query = "";

    public FilePane Pane { get; }
    public string Current => _tabs[_tab].History.Current;
    public bool InBin => Current == Places.Bin;
    public IReadOnlyList<Tab> Tabs => _tabs;
    public int TabIndex_ => _tab;

    /// <summary>The window's buttons and its handle; null in tests.</summary>
    public FilesWindow? Host { get; init; }
    private nint Handle => Host?.Handle ?? 0;

    /// <summary>The folder new files go to; null in the bin, on Home and in results.</summary>
    private string? Here => Places.IsPhone(Current) ? Places.IsWholePhone(Current) || _query.Length > 0 ? null : Current : Places.IsPlace(Current) || _query.Length > 0 || !Current.StartsWith(@"\\", StringComparison.Ordinal) && !Path.IsPathRooted(Current) ? null : Current;

    public FilesView(FilesEnv env, IReadOnlyList<Tab> tabs, int tab = 0)
    {
        _env = env;
        _tabs = [.. tabs];
        _tab = tab;
        Background = Look.Window;
        UseLayoutRounding = true;
        _rail = new(env, this);
        Pane = new()
        {
            Here = () => Here, CanDrag = () => !InBin,
            IsCut = p => s_cut.Contains(p),
        };
        Pane.SelectionChanged += () => { Forget(); PaintDock(); PaintPreview(); };
        Pane.Opened += OpenEntry;
        Pane.OpenedInTab += e => NewTab(e.Path);
        Pane.MenuWanted += p => FileMenu(Pane.TranslatePoint(p, this));
        Pane.Dropped += (paths, folder, move) => _ = Bring(paths, folder, move);

        ColumnDefinitions.Add(new() { Width = new(214) });
        ColumnDefinitions.Add(new());
        Children.Add(_rail);
        var page = new Grid();
        page.RowDefinitions.Add(new() { Height = GridLength.Auto });
        page.RowDefinitions.Add(new());
        page.Children.Add(_header);
        page.Children.Add(_body.At(0, 1));
        page.Children.Add(_dock.At(0, 0, 1, 2));
        _sheet = new Border { Background = Look.Sheet, CornerRadius = new(22), Child = page, ClipToBounds = true, Margin = new(0, 0, 10, 10) };
        var right = new Grid();
        right.RowDefinitions.Add(new() { Height = GridLength.Auto });
        right.RowDefinitions.Add(new());
        right.Children.Add(_strip);
        right.Children.Add(_sheet.At(0, 1));
        Children.Add(right.At(1));
        Children.Add(_over.At(0, 0, 2));

        _body.ColumnDefinitions.Add(new());
        _body.ColumnDefinitions.Add(new() { Width = GridLength.Auto });

        _tick.Tick += (_, _) => PaintDock();
        _settle.Tick += (_, _) => { _settle.Stop(); if (_query.Length == 0) Load(); };
        _searchWait.Tick += (_, _) => { _searchWait.Stop(); Search(); };
        _saidFor.Tick += (_, _) => { Forget(); PaintDock(); };
        _devices.Tick += (_, _) => { _devices.Stop(); if (Pane.Renaming) return; if (Current == Places.Home || Places.IsPhone(Current) || !Directory.Exists(Current) && !Places.IsPlace(Current)) Load(); else _ = Around(_load); };
        _waitForPhone.Tick += (_, _) => { if (Host?.WindowState == WindowState.Minimized || _query.Length > 0) return; _waitForPhone.Stop(); Load(); };
        SizeChanged += (_, e) => { if (e.WidthChanged) { PlacePreview(); if (e.PreviousSize.Width > 0) Header(); } };
        Loaded += (_, _) => { _env.JobsChanged += Jobs; _env.StateChanged += PaintRail; _env.Leaving += Leave; FilesEnv.PhonesRead += PhonesRead; Jobs(); Watch(Current); }; // a watcher that was ready before the window is gone
        Unloaded += (_, _) =>
        {
            _env.JobsChanged -= Jobs;
            _env.StateChanged -= PaintRail;
            _env.Leaving -= Leave;
            FilesEnv.PhonesRead -= PhonesRead;
            foreach (var t in new[] { _tick, _settle, _searchWait, _saidFor, _devices, _waitForPhone }) t.Stop();
            _watcher?.Dispose();
            _watcher = null;
            _searching?.Cancel();
            _load++;
        };
        Load();
    }

    // ---- going places

    private void Remember()
    {
        var t = _tabs[_tab];
        t.Scrolled[Current] = Pane.Scroll.VerticalOffset;
        t.Selection = Pane.Selection;
    }

    public void OpenPlace(string location) => Go(t => t.Go(location));

    private void Go(Action<FileHistory> how, IReadOnlyList<string>? select = null)
    {
        Remember();
        var t = _tabs[_tab];
        var was = Current;
        how(t.History);
        if (_query.Length > 0) EndSearch();
        else if (Places.Same(was, Current) && select is null) { Load(); return; }
        t.Selection = new();
        // Coming back out of a folder leaves it selected, as in Explorer.
        select ??= !Places.IsPlace(was) && Places.Up(was) is { } up && Places.Same(up, Current) ? [was] : null;
        Load(select, true);
    }

    private void Back() { if (_tabs[_tab].History.CanBack) Go(h => h.Back()); }
    private void Forward() { if (_tabs[_tab].History.CanForward) Go(h => h.Forward()); }
    private void Up() { if (Places.Up(Current) is { } up) OpenPlace(up); }

    /// <summary>Opens the file's folder with it selected.</summary>
    public void Reveal(string path)
    {
        if (Path.GetDirectoryName(path) is { } dir) Go(h => h.Go(dir), [path]);
    }

    public void NewTab(string location, bool show = true)
    {
        Remember();
        _tabs.Insert(_tab + 1, new Tab(location));
        if (show) { _tab++; EndSearch(); Load(fresh: true); }
        else Strip();
    }

    private void ShowTab(int i)
    {
        if (i == _tab || i < 0 || i >= _tabs.Count) return;
        Remember();
        _tab = i;
        EndSearch();
        Load(fresh: true);
    }

    private void CloseTab(int i)
    {
        if (_tabs.Count == 1) { Host?.Close(); return; }
        if (i == _tab) Remember();
        _tabs.RemoveAt(i);
        if (i > _tab) { Strip(); return; }
        if (i < _tab) { _tab--; Strip(); return; }
        _tab = Math.Min(_tab, _tabs.Count - 1);
        EndSearch();
        Load(fresh: true);
    }

    /// <summary>A path or address as typed. A file opens its folder with it selected.</summary>
    private void OpenTyped(string text)
    {
        text = Environment.ExpandEnvironmentVariables(text.Trim().Trim('"'));
        if (text.Length == 0) return;
        if (text.Length == 2 && text[1] == ':') text += "\\";
        var match = _env.Folders.FirstOrDefault(f => string.Equals(f.Name, text, StringComparison.OrdinalIgnoreCase));
        if (match is not null) { OpenPlace(match.Path); return; }
        if (_drives.FirstOrDefault(d => d.Kind == DriveKind.Phone && Places.Within(Places.Phone + "\\" + text, d.Root)) is not null) { OpenPlace(Places.Phone + "\\" + text.TrimEnd('\\')); return; }
        if (string.Equals(text, "home", StringComparison.OrdinalIgnoreCase)) { OpenPlace(Places.Home); return; }
        _ = Task.Run(() => (File: File.Exists(text), Folder: Directory.Exists(text) || text.StartsWith(@"\\", StringComparison.Ordinal) && text.Trim('\\') is { Length: > 0 } s && !s.Contains('\\')))
            .ContinueWith(t => Dispatcher.BeginInvoke(() =>
            {
                if (t.Result.File) Reveal(Path.GetFullPath(text));
                else if (t.Result.Folder && Path.IsPathRooted(text)) OpenPlace(text.StartsWith(@"\\", StringComparison.Ordinal) ? text.TrimEnd('\\') : Path.GetFullPath(text));
                else { Say("There's nothing at that address."); Header(); }
            }), TaskScheduler.Default);
    }

    // ---- reading and showing

    private async void Load(IReadOnlyList<string>? select = null, bool fresh = false)
    {
        var mine = ++_load;
        var at = Current;
        if (_drives.Count == 0 && _env.Around is { } known) (_drives, _binned) = known;
        if (fresh) { Strip(); PaintRail(); }
        Watch(at);
        _waitForPhone.Stop();
        var hidden = _env.State.ShowHidden;
        // The folder is shown as soon as it is read; the drives and the bin's count come when they come.
        var around = Around(mine);
        if (at == Places.Home && _drives.Count == 0) await around;
        var listed = at == Places.Home ? new Listed([]) : await Task.Run(() => _env.Read(at, hidden));
        if (mine != _load) return;
        if (listed.Problem is not null && Places.IsPhone(at)) _waitForPhone.Start();
        _all = listed.Entries;
        Pane.Selection = _tabs[_tab].Selection;
        _look = at == Places.Bin ? new(FileView.List, FileSort.Date, true) : at == Places.Network ? new(FileView.List, FileSort.Name, false) : _env.State.LookOf(at, _all, _env.Downloads);
        if (fresh || _count is null) Header();
        Strip();
        PaintRail();
        _body.Children.Clear();
        if (at == Places.Home) ShowHome();
        else
        {
            _body.Children.Add(Pane);
            _body.Children.Add(_notice);
            _body.Children.Add(_preview.At(1));
            PlacePreview();
            Arrange(fresh ? _tabs[_tab].Scrolled.GetValueOrDefault(at) : null);
            Notice(listed.Problem);
            if (select is not null) Pane.Select(select);
        }
        if (fresh) Motion.Arrive(_body, fromY: 6);
        PaintDock();
        PaintPreview();
        if (fresh && !_over.HasItems() && Keyboard.FocusedElement is not TextBox) Pane.Focus();
    }

    private void ShowHome()
    {
        _body.Children.Clear();
        _body.Children.Add(new HomePage(_env, this, _drives).Gap(FilePane.Rim, FilePane.Rim).At(0, 0, 2));
    }

    /// <summary>Reads the drives, the phones and the bin's count, and shows what changed.</summary>
    private async Task Around(int mine)
    {
        var (drives, binned) = await Task.Run(() => (_env.Drives(), _env.BinCount()));
        if (mine != _load) return;
        _env.Around = (drives, binned);
        if (binned == _binned && drives.SequenceEqual(_drives)) return;
        var title = TitleOf(Current);
        (_drives, _binned) = (drives, binned);
        PaintRail();
        if (TitleOf(Current) != title) { Strip(); if (_count is not null) Header(); }
        if (Current == Places.Home && _query.Length == 0 && _body.Children.OfType<HomePage>().FirstOrDefault() is { } home && !home.Shows(drives)) ShowHome();
    }

    private void Arrange(double? scrollTo = null)
    {
        var results = _query.Length > 0;
        var look = results ? new FolderLook(FileView.List, FileSort.Name, false) : _look;
        Pane.Show(FileOrder.Sort(_all, look.Sort, look.Descending), look, _env.State.FullNames, results, _env.Now(), scrollTo);
        if (_count is not null) _count.Text = Look.Count(_all.Count);
    }

    private void Notice(string? problem)
    {
        _notice.Children.Clear();
        _notice.Visibility = _all.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_all.Count > 0) return;
        var (icon, title, line) = problem is not null ? ("info", "Nothing to show", problem)
            : _query.Length > 0 ? ("search", _searching is null ? "Nothing found" : "Searching", _searching is null ? "No name here has that in it." : "")
            : InBin ? ("bin", "The bin is empty", "Things you delete wait here.") : ("folder", "Empty folder", "Drop files here, or make something new.");
        var head = Look.Words(title, 21, strong: true);
        var words = Look.Words(line, ink: Look.Dim);
        words.TextWrapping = TextWrapping.Wrap;
        words.TextAlignment = TextAlignment.Center;
        head.HorizontalAlignment = words.HorizontalAlignment = HorizontalAlignment.Center;
        _notice.Children.Add(Look.Icon(icon, 44, Look.Dim));
        _notice.Children.Add(head.Gap(top: 16, bottom: 6));
        _notice.Children.Add(words);
        if (problem is null && Here is not null)
        {
            var row = Look.Row(Look.Pill("plus", "New folder", () => _ = New(true), false).Gap(right: 8), Look.Pill("paste", "Paste", () => _ = Paste(), false));
            row.HorizontalAlignment = HorizontalAlignment.Center;
            _notice.Children.Add(row.Gap(top: 18));
        }
    }

    private void Watch(string at)
    {
        if (_watcher is not null && Places.Same(_watcher.Path, at)) return;
        _watcher?.Dispose();
        _watcher = null;
        if (Places.IsPlace(at) || Places.IsPhone(at)) return;
        _ = Task.Run(() =>
        {
            try
            {
                var w = new FileSystemWatcher(at) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size, InternalBufferSize = 32768 };
                void Soon() => Dispatcher.BeginInvoke(() => { if (!Pane.Renaming) { if (!_settle.IsEnabled) _settle.Start(); } });
                w.Changed += (_, _) => Soon(); w.Created += (_, _) => Soon(); w.Deleted += (_, _) => Soon(); w.Renamed += (_, _) => Soon(); w.Error += (_, _) => Soon();
                w.EnableRaisingEvents = true;
                Dispatcher.BeginInvoke(() => { if (Places.Same(Current, at) && _watcher is null && IsLoaded) _watcher = w; else w.Dispose(); });
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { } // F5 still works
        });
    }

    private void PhonesRead() => Dispatcher.BeginInvoke(() => _ = Around(_load));

    public void DrivesChanged() { _env.DevicesChanged(); _devices.Stop(); _devices.Start(); }

    /// <summary>Goes to a device that was just connected: its own tab, once.</summary>
    public void ShowDevice(string location)
    {
        var at = _tabs.FindIndex(t => Places.Same(t.History.Current, location));
        if (at < 0) NewTab(location);
        else if (at != _tab) ShowTab(at);
        else Load(fresh: true);
    }

    private void Leave(string root)
    {
        for (var i = 0; i < _tabs.Count; i++)
            if (Places.Within(_tabs[i].History.Current, root)) { if (i == _tab) OpenPlace(Places.Home); else _tabs[i].History.Go(Places.Home); }
        Strip();
    }

    public async void Eject(DriveCard drive)
    {
        if (_env.Jobs.Any(j => j.Title.Length > 0)) { Say("Files are still on their way. Eject it when they are done."); return; }
        _env.Leave(drive.Root); // a window that watches a folder on it would keep it in use
        await Task.Delay(200);
        ShellMenu.Eject(Handle, drive.Root);
        bool Out() { try { return !new DriveInfo(drive.Root).IsReady; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; } }
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(250);
            if (await Task.Run(Out)) { Say($"You can take out {drive.Name}"); DrivesChanged(); return; }
        }
        Say($"{drive.Name} is still in use by a program");
    }

    // ---- search

    private void Search()
    {
        var text = _search?.Text.Trim() ?? "";
        if (text == _query) return;
        _searching?.Cancel();
        if (text.Length == 0) { EndSearch(); Load(); return; }
        if (_query.Length == 0) Remember();
        _query = text;
        _load++;
        var stop = _searching = new();
        _all = [];
        Pane.Selection = new();
        var folder = Places.IsPlace(Current) ? null : Current;
        var hidden = _env.State.ShowHidden;
        if (!_body.Children.Contains(Pane))
        {
            _body.Children.Clear();
            _body.Children.Add(Pane); _body.Children.Add(_notice); _body.Children.Add(_preview.At(1));
        }
        PlacePreview();
        Arrange(0);
        Notice(null);
        PaintDock();
        PaintPreview();
        if (InBin) // its files have made-up names on disk
        {
            _all = [.. _env.Read(Places.Bin, true).Entries.Where(e => e.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))];
            _searching = null;
            Arrange();
            Notice(null);
            return;
        }
        _ = Task.Run(() => Listing.Search(folder, text, hidden, batch => Dispatcher.BeginInvoke(() =>
        {
            if (stop.IsCancellationRequested) return;
            _all.AddRange(batch);
            Arrange();
            Notice(null);
        }), stop.Token)).ContinueWith(_ => Dispatcher.BeginInvoke(() =>
        {
            if (stop.IsCancellationRequested) return;
            _searching = null;
            Notice(null);
        }), TaskScheduler.Default);
    }

    private void EndSearch()
    {
        _searching?.Cancel();
        _searching = null;
        _query = "";
        _searchWait.Stop();
        if (_search is { Text.Length: > 0 }) _search.Clear();
        _searchWait.Stop();
    }

    // ---- the parts around the files

    private string TitleOf(string location) => _drives.FirstOrDefault(d => Places.Same(d.Root, location))?.Name ?? Places.Title(location);

    private void Strip()
    {
        _strip.Children.Clear();
        var h = _tabs[_tab].History;
        var left = Look.Row(Off(Look.Round("back", "Back (Alt Left)", Back), !h.CanBack), Off(Look.Round("fwd", "Forward (Alt Right)", Forward), !h.CanForward).Gap(4, 0, 12, 0));
        var room = Math.Max(300, ActualWidth - 214 - 260);
        var each = Math.Clamp(room / _tabs.Count, 60, 200);
        for (var i = 0; i < _tabs.Count; i++)
        {
            var n = i;
            var on = i == _tab;
            var words = Look.Words(TitleOf(_tabs[i].History.Current), ink: on ? Look.Text : Look.Dim);
            words.MaxWidth = each - (on ? 50 : 28);
            var tab = new Chip { Height = 32, Radius = new(16), Padding = new(14, 0, on ? 6 : 14, 0), Margin = new(0, 0, 4, 0), Rest = on ? Look.Picked : Look.Clear };
            tab.Content = on ? Look.Row(words, Look.Round("x", "Close tab (Ctrl W)", () => CloseTab(n), 24, 11, ink: Look.Dim).Gap(left: 6)) : words;
            System.Windows.Automation.AutomationProperties.SetName(tab, words.Text);
            tab.Click += (_, e) => { if (e.OriginalSource == tab) ShowTab(n); };
            tab.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; CloseTab(n); } };
            var location = _tabs[i].History.Current;
            if (!Places.IsPlace(location) && !Places.IsWholePhone(location)) TakesDrops(tab, () => location);
            left.Children.Add(tab);
        }
        left.Children.Add(Look.Round("plus", "New tab (Ctrl T)", () => NewTab(Places.Home), 34, 15));
        left.HorizontalAlignment = HorizontalAlignment.Left;
        _strip.Children.Add(left);
        if (Host is null && _env.Folders.Count == 0) return;
        var full = Host?.WindowState == WindowState.Maximized;
        var right = Look.Row(
            Look.Round("min", "Minimise", () => Host?.Shrink(), 34, 15, ink: Look.Dim),
            Look.Round(full ? "restore" : "max", full ? "Restore" : "Maximise", () => Host?.Grow(), 34, full ? 15 : 13, ink: Look.Dim).Gap(4, 0, 4, 0),
            Look.Round("x", "Close", () => Host?.Close(), 34, 15, ink: Look.Dim));
        right.HorizontalAlignment = HorizontalAlignment.Right;
        _strip.Children.Add(right.Gap(right: 10));
    }

    public void WindowStateChanged() => Strip();

    private void Header()
    {
        var typed = _search is { IsKeyboardFocused: true };
        _header.Children.Clear();
        var at = Current;
        var home = at == Places.Home;
        var width = _sheet.ActualWidth;
        var crumbs = Crumbs(at);
        var title = Look.Words(TitleOf(at), 38, strong: true);
        title.LineHeight = 40;
        title.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        title.ToolTip = title.Text.Length > 24 ? title.Text : null;
        _count = Look.Dots(home ? "" : Look.Count(_all.Count), 3.6, 1.2, Look.Dim);
        _count.VerticalAlignment = VerticalAlignment.Top;
        var head = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        head.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Auto) });
        head.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        title.MaxWidth = Math.Max(120, width - 48 - (home ? 340 : 500) - 110);
        head.Children.Add(title);
        head.Children.Add(_count.Gap(14, 4, 0, 0).At(1));

        _search = Look.Field();
        _search.Text = _query;
        var hint = Look.Words(home ? "Search this PC" : "Search", ink: Look.Dim);
        hint.IsHitTestVisible = false;
        var keys = Look.Mono("Ctrl F", 10);
        void Hint() { hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; keys.Visibility = hint.Visibility; }
        Hint();
        _search.TextChanged += (_, _) => { Hint(); _searchWait.Stop(); _searchWait.Start(); };
        _search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; EndSearch(); Load(); Pane.Focus(); }
            else if (e.Key is Key.Down or Key.Enter) { e.Handled = true; if (e.Key == Key.Enter) { _searchWait.Stop(); Search(); } Pane.Focus(); if (Pane.Entries.Count > 0) Pane.Go(0); }
        };
        System.Windows.Automation.AutomationProperties.SetName(_search, "Search");
        var field = new Border
        {
            Height = 36, Width = home ? Math.Clamp(width - 400, 180, 320) : Math.Clamp(width - 620, 130, 210), CornerRadius = new(18), Background = Look.Card, Padding = new(14, 0, 14, 0), Cursor = Cursors.IBeam,
            Child = Look.Columns("16 10 * Auto", Look.Icon("search", 16, Look.Dim), new Border(), new Grid { Children = { hint, _search } }, keys),
        };
        field.MouseLeftButtonDown += (_, e) => { e.Handled = true; _search.Focus(); };
        var tools = Look.Row(field);
        if (!home)
        {
            var fixedView = Places.IsPlace(at);
            var preview = PreviewWanted;
            var seg = new Border { Height = 36, CornerRadius = new(18), Background = Look.Card, Padding = new(3), Margin = new(8, 0, 0, 0), Child = Look.Row(
                Seg("list", "List (Ctrl 1)", _look.View == FileView.List, () => SetView(FileView.List)),
                Off(Seg("grid", "Gallery (Ctrl 2)", _look.View == FileView.Gallery, () => SetView(FileView.Gallery)), fixedView),
                Seg("pane", "Preview (Ctrl P)", preview, TogglePreview)) };
            tools.Children.Add(seg);
            Chip? sort = null;
            sort = Look.Round("sort", "Sort and view", () => SortMenu(sort!.TranslatePoint(new(-220, 44), this)), 36, 17, Look.Card);
            tools.Children.Add(sort.Gap(left: 8));
            Chip? more = null;
            more = Look.Round("more", "More", () => { Pane.SelectNone(); FileMenu(more!.TranslatePoint(new(-220, 44), this)); }, 36, 17, Look.Card);
            tools.Children.Add(more.Gap(left: 8));
        }
        tools.HorizontalAlignment = HorizontalAlignment.Right;
        tools.VerticalAlignment = VerticalAlignment.Bottom;
        _header.Children.Add(new StackPanel { Children = { crumbs, head } });
        _header.Children.Add(tools);
        if (typed) { _search.Focus(); _search.CaretIndex = _search.Text.Length; }
    }

    private static Chip Seg(string icon, string says, bool on, Action act)
    {
        var b = new Chip { Width = 36, Height = 30, Radius = new(15), Rest = on ? Look.FolderFront : Look.Clear, Content = Look.Icon(icon, 16), ToolTip = says };
        System.Windows.Automation.AutomationProperties.SetName(b, says);
        b.Click += (_, _) => act();
        return b;
    }

    private FrameworkElement Crumbs(string at)
    {
        var row = new Grid { Height = 14, Margin = new(0, 0, 0, 7), Background = Look.Clear, Cursor = Cursors.IBeam, ToolTip = "Click to type an address (Ctrl L)" };
        var line = Look.Row();
        line.HorizontalAlignment = HorizontalAlignment.Left;
        row.Children.Add(line);
        if (at == Places.Home)
        {
            line.Children.Add(Look.Mono(_env.Now().ToString("dddd d MMMM", System.Globalization.CultureInfo.InvariantCulture), ink: Look.Text));
        }
        else
        {
            var steps = Places.Crumbs(at);
            var from = Math.Max(0, steps.Count - 5);
            for (var i = from; i < steps.Count; i++)
            {
                if (i > from) line.Children.Add(Look.Mono("/", ink: Look.Unlit).Gap(7, 0, 7, 0));
                var (name, location) = steps[i];
                var last = i == steps.Count - 1;
                var step = Look.Mono((i == from && from > 0 ? "… " : "") + TitleOf(location), ink: last ? Look.Text : Look.Dim);
                step.MaxWidth = 160;
                step.Background = Look.Clear;
                if (!last)
                {
                    step.Cursor = Cursors.Hand;
                    step.MouseEnter += (_, _) => step.Foreground = Look.Text;
                    step.MouseLeave += (_, _) => step.Foreground = Look.Dim;
                    step.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenPlace(location); };
                    if (!Places.IsPlace(location) && !Places.IsWholePhone(location)) TakesDrops(step, () => location);
                }
                line.Children.Add(step);
            }
        }
        row.MouseLeftButtonUp += (_, _) => TypeAddress();
        return row;
    }

    private void TypeAddress()
    {
        var row = (Grid)((StackPanel)_header.Children[0]).Children[0];
        var box = Look.Field(12);
        box.FontFamily = NotWin.Notch.Dashboard.TileChrome.Mono;
        box.Text = Places.IsPlace(Current) ? "" : Places.Shown(Current);
        box.Width = Math.Max(300, _sheet.ActualWidth - 560);
        box.HorizontalAlignment = HorizontalAlignment.Left;
        box.Margin = new(0, -3, 0, -3);
        System.Windows.Automation.AutomationProperties.SetName(box, "Address");
        row.Children.Clear();
        row.Children.Add(box);
        row.ToolTip = null;
        var open = true;
        void Done(bool go)
        {
            if (!open) return;
            open = false;
            Header();
            Pane.Focus();
            if (go) OpenTyped(box.Text);
        }
        box.PreviewKeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Escape) { e.Handled = true; Done(e.Key == Key.Enter); } };
        box.LostKeyboardFocus += (_, _) => Done(false);
        box.Focus();
        box.SelectAll();
    }

    private void PaintRail() => _rail.Show(Current, _drives, _binned);

    private bool PreviewWanted => _look.View == FileView.Gallery ? _galleryPreview : _env.State.Preview;

    private void PlacePreview()
    {
        var there = PreviewWanted && Current != Places.Home | _query.Length > 0 && ActualWidth - 214 > 820;
        _preview.Visibility = there ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PaintPreview()
    {
        if (_preview.Visibility != Visibility.Visible) return;
        var picked = Pane.Selection.Of(Pane.Entries);
        _preview.Show(picked.Count == 1 ? picked[0] : null, picked.Count, picked.Sum(e => e.Size), _env.Now(), Look_);
    }

    private void SetView(FileView view)
    {
        if (Places.IsPlace(Current)) return;
        KeepLook(_look with { View = view });
    }

    private void KeepLook(FolderLook look)
    {
        _look = look;
        if (!Places.IsPlace(Current)) _env.Save(_env.State.WithLook(Current, look));
        Header();
        PlacePreview();
        UpdateLayout();
        Arrange(0);
        PaintPreview();
    }

    private void TogglePreview()
    {
        if (_look.View == FileView.Gallery) _galleryPreview = !_galleryPreview;
        else _env.Save(_env.State with { Preview = !_env.State.Preview });
        Header();
        PlacePreview();
        PaintPreview();
    }

    // ---- the floating dock

    private void Jobs()
    {
        if (_env.Jobs.Count > 0) _tick.Start(); else _tick.Stop();
        PaintDock();
    }

    private FileJob? _shownJob;
    private long _jobSince;
    private (DotMatrix Percent, TextBlock Pace, DotField Bar, Chip Pause)? _jobParts;

    private void PaintDock()
    {
        var job = _env.Jobs.FirstOrDefault(j => j.Title.Length > 0);
        if (job != _shownJob) { _shownJob = job; _jobParts = null; _jobSince = Environment.TickCount64; }
        if (job is not null && (Environment.TickCount64 - _jobSince > 350 || job.Paused)) // quick ones come and go unseen
        {
            if (_jobParts is not { } p) _jobParts = p = Copying(job);
            p.Percent.Text = (int)(job.Share * 100) + "%";
            p.Pace.Text = _env.Jobs.Count > 1 ? $"{job.Pace}, {_env.Jobs.Count - 1} waiting".TrimStart(',', ' ') : job.Pace;
            p.Bar.Share = job.Share;
            return;
        }
        if (_said is not null) return;
        var picked = Pane.Selection.Of(Pane.Entries);
        var home = Current == Places.Home && _query.Length == 0;
        if (InBin && !home)
        {
            _dock.Content = picked.Count > 0
                ? Look.Floating(Look.Row(Picked(picked), Look.Bar(), Look.Pill("undo", "Restore", () => _ = Restore(picked), true).Gap(right: 5), Look.Round("bin", "Delete for good", () => _ = Delete(picked, true), 38, ink: Look.Danger)))
                : _all.Count > 0 && _query.Length == 0 ? Look.Floating(Look.Row(Look.Pill("bin", "Empty the bin", () => _ = EmptyBin(), true))) : null;
            return;
        }
        if (picked.Count == 0 || home || Current == Places.Network) { _dock.Content = null; return; }
        _dock.Content = Look.Floating(Look.Row(
            Picked(picked), Look.Bar(), Look.Pill("open", "Open", OpenPicked, true).Gap(right: 5),
            Look.Round("cut", "Cut (Ctrl X)", () => Copy(true), 38), Look.Round("copy", "Copy (Ctrl C)", () => Copy(false), 38), Off(Look.Round("paste", "Paste (Ctrl V)", () => _ = Paste(), 38), Here is null || !FileClipboard.Has),
            Off(Look.Round("pencil", "Rename (F2)", Rename, 38), picked.Count != 1),
            picked[0].OnPhone ? Look.Round("dl", "Copy to Downloads", () => _ = Bring([.. picked.Select(e => e.Path)], _env.Downloads, false), 38) : Look.Round("shelf", "Send to notch Shelf", () => ToShelf(picked), 38),
            Off(Look.Round("share", "Share", () => Share(picked), 38), picked[0].OnPhone),
            Look.Bar(), Look.Round("bin", "Delete (Del)", () => _ = Delete(picked, false), 38, ink: Look.Danger), More()));
    }

    private Chip More()
    {
        Chip? b = null;
        return b = Look.Round("more", "More", () => FileMenu(b!.TranslatePoint(new(-110, -400), this)), 38);
    }

    private static StackPanel Picked(List<FileEntry> picked)
    {
        var row = Look.Row(Look.Dots(Look.Count(picked.Count), 2.6, 0.9), Look.Words("selected").Gap(left: 10));
        var bytes = picked.Sum(e => e.Size);
        if (picked.Count > 1 && bytes > 0) row.Children.Add(Look.Mono(FileText.Size(bytes)).Gap(left: 10));
        return row.Gap(14, 0, 4, 0);
    }

    private (DotMatrix, TextBlock, DotField, Chip) Copying(FileJob job)
    {
        var percent = Look.Dots("0%", 4.4, 1.4);
        var pace = Look.Mono("");
        var bar = new DotField(62, 3, 6.6, 3.6, true);
        Chip? pause = null;
        pause = Look.Round("pause", "Pause", () =>
        {
            job.Pause(!job.Paused);
            pause!.Content = Look.Icon(job.Paused ? "play" : "pause", 17);
            pause.ToolTip = job.Paused ? "Go on" : "Pause";
        }, 38, 17, Look.Card);
        var middle = new StackPanel { Width = 409, VerticalAlignment = VerticalAlignment.Center, Children = { Look.Columns("* Auto", Look.Words(job.Title, 14, strong: true).Gap(right: 10), pace).Gap(bottom: 11), bar } };
        var card = Look.Floating(Look.Row(new Border { Width = 128, Child = percent }.Gap(14, 0, 8, 0), middle, pause.Gap(16, 0, 4, 0), Look.Round("x", "Stop", job.Cancel, 38, 15, Look.Card)), 84);
        card.Padding = new(10, 0, 18, 0);
        _dock.Content = card;
        return (percent, pace, bar, pause);
    }

    /// <summary>A line in the dock for a few seconds, with Undo when there is something to undo.</summary>
    public void Say(string text, bool undo = false)
    {
        _said = text;
        _saidFor.Stop();
        _saidFor.Start();
        var row = Look.Row(Look.Words(text).Gap(14, 0, undo ? 14 : 14, 0));
        if (undo) row.Children.Add(Look.Pill("undo", "Undo", () => _ = Undo(), true));
        _dock.Content = Look.Floating(row);
    }

    private void Forget() { _said = null; _saidFor.Stop(); }

    // ---- things over the window

    public void Cover(UIElement? what)
    {
        _over.Children.Clear();
        if (what is not null) _over.Children.Add(what);
        else Pane.Focus();
    }

    private void Menu(IReadOnlyList<MenuRow> rows, Point at) => Cover(new FilesMenu(rows, at, new(ActualWidth, ActualHeight), () => Cover(null)));

    private Task<(int Choice, bool All)> Question(string title, string body, IReadOnlyList<string> choices, string? all = null, bool danger = false)
    {
        var answer = new TaskCompletionSource<(int, bool)>();
        Cover(new Ask(title, body, choices, all, (i, a) => { Cover(null); answer.SetResult((i, a)); }, danger));
        return answer.Task;
    }

    // ---- shared by the rail, Home and the crumbs

    public void Opens(FrameworkElement e, string location)
    {
        e.MouseLeftButtonUp += (_, _) => OpenPlace(location);
        MiddleOpens(e, location);
        e.MouseRightButtonUp += (_, a) => { a.Handled = true; PlaceMenu(location, a.GetPosition(this)); };
    }

    public void MiddleOpens(FrameworkElement e, string location) =>
        e.MouseDown += (_, a) => { if (a.ChangedButton == MouseButton.Middle) { a.Handled = true; NewTab(location); } };

    public void TakesDrops(FrameworkElement e, Func<string> folder)
    {
        e.AllowDrop = true;
        var full = e.Opacity;
        void Over(object _, DragEventArgs a)
        {
            a.Effects = folder() == Places.Bin ? FileClipboard.Paths(a.Data) is not null ? DragDropEffects.Move : DragDropEffects.None : FileClipboard.Effect(a, folder());
            if (a.Effects != DragDropEffects.None) e.Opacity = 0.6;
            a.Handled = true;
        }
        e.DragEnter += Over;
        e.DragOver += Over;
        e.DragLeave += (_, _) => e.Opacity = full;
        e.Drop += (_, a) =>
        {
            e.Opacity = full;
            a.Handled = true;
            if (FileClipboard.Paths(a.Data) is not { Count: > 0 } paths) return;
            var effect = folder() == Places.Bin ? DragDropEffects.Move : FileClipboard.Effect(a, folder());
            a.Effects = effect == DragDropEffects.Move ? DragDropEffects.None : effect;
            if (folder() == Places.Bin) _ = Delete([.. paths.Select(Listing.One).OfType<FileEntry>()], false);
            else if (effect != DragDropEffects.None) _ = Bring(paths, folder(), effect == DragDropEffects.Move);
        };
    }

    private static Chip Off(Chip b, bool off) { b.IsEnabled = !off; return b; }
}

internal static class GridExtensions
{
    public static bool HasItems(this Grid g) => g.Children.Count > 0;
}
