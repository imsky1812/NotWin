using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using NotWin.Core.Tasks;
using NotWin.Dock;
using NotWin.Native;
using NotWin.Notch;

namespace NotWin.Apps.Tasks;

internal enum TasksPage { Apps, Hardware, Startup, Services, Everything, History }

/// <summary>What the view does to the PC; tests put their own in.</summary>
internal class TasksHands
{
    public virtual int? End(ProcessLine p) => MachineNative.End(p.Id, p.Started);
    public virtual bool EndElevated(IReadOnlyList<int> ids) => Elevated.Run("taskkill.exe", ["/F", .. ids.SelectMany(i => new[] { "/PID", i.ToString(CultureInfo.InvariantCulture) })]);
    public virtual bool IsCritical(int id) => MachineNative.IsCritical(id);
    public virtual List<StartupItem> Startup() => Tasks.Startup.Read();
    public virtual bool Set(StartupItem i, bool on) => Tasks.Startup.Set(i, on);
    public virtual List<ServiceRow> Services() => MachineNative.Services();
    public virtual Task<Dictionary<string, (double Down, double Up)>> Traffic(TimeSpan back, bool everyNetwork) => Tasks.Traffic.Read(back, everyNetwork);
    public virtual AppUseFile? Use() => AppUseStore.Load(Remembered.Folder);
    public virtual void ForgetUse() => AppUseStore.Forget(Remembered.Folder);
    public virtual bool Service(string name, string what) => Elevated.Run("sc.exe", [what, name]);
}

/// <summary>Tasks (approved mockup 2026-12-23): what runs, what it uses, and a way to end it. Names and paths are never logged.</summary>
internal sealed partial class TasksView : AppView
{
    private sealed class Kept
    {
        public TasksPage Page { get; set; }
        public double Every { get; set; } = 1;
        public string Sort { get; set; } = "Memory";
        public bool Up { get; set; }
        public bool OnTop { get; set; }
        public int Days { get; set; } = 7;
    }

    private const int Long = 58;
    private readonly Func<MachineNow> _look;
    private readonly Func<MachineFacts> _whatFacts;
    private MachineFacts _facts => _whatFacts();
    private readonly TasksHands _hands;
    private readonly Kept _kept;
    private readonly DispatcherTimer _tick;
    private readonly List<double> _cpu, _memory, _graphics, _disk, _net;
    private readonly StackPanel _rail = new() { Margin = new(14, 0, 0, 0) };
    private readonly Grid _sheet = new();
    private readonly ContentControl _grow = new() { Focusable = false };
    private readonly TextBox _filter = Look.Field(14);
    private readonly DotMatrix _up = Look.Dots("0:00", 3.6, 1.2);
    private MachineNow _now;
    private List<StartupItem>? _startup;
    private List<ServiceRow>? _services;
    private Action _show = () => { };
    private object? _picked;
    private Action<int>? _step;
    private bool _busy;

    public override string Title => "Tasks";
    public override Size Start => new(1300, 820);
    public override Size Least => new(960, 520);
    public TasksPage Page => _kept.Page;

    // Windows' counters take some 0.4 s to open: that goes on while the window is made.
    private static Task<Reader>? s_reader;
    public static Task<Reader> Warm() => s_reader ??= Task.Run(() => new Reader());

    public TasksView() : this(Warm()) { }
    private TasksView(Task<Reader> r) : this(() => r.Result.Look(), () => r.Result.Facts, new(), Remembered.Load<Kept>("tasks"), new(), [], [], [], [], []) { }
    internal TasksView(Func<MachineNow> look, MachineFacts facts, TasksHands hands) : this(look, () => facts, hands, new(), new(), [], [], [], [], []) { }

    private TasksView(Func<MachineNow> look, Func<MachineFacts> facts, TasksHands hands, Kept kept, MachineNow now, List<double> cpu, List<double> memory, List<double> graphics, List<double> disk, List<double> net)
    {
        (_look, _whatFacts, _hands, _kept, _now, _cpu, _memory, _graphics, _disk, _net) = (look, facts, hands, kept, now, cpu, memory, graphics, disk, net);
        Background = Look.Window;
        var brand = Look.Row(Look.Mark(19), Look.Words("Tasks", 17, strong: true).Gap(left: 11));
        brand.Margin = new(12, 22, 0, 20);
        var up = new Border
        {
            CornerRadius = new(20), Background = Look.Sheet, Padding = new(14, 14, 14, 12), Margin = new(14, 0, 0, 12),
            Child = new StackPanel { Children = { Look.Words("Running for", 13.5, strong: true).Gap(bottom: 10), _up, Look.Mono("hours since restart").Gap(top: 11) } },
        };
        var left = new Grid { Width = 204, RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } } };
        left.RowDefinitions.Insert(2, new());
        left.Children.Add(brand.Gap(26, 22, 0, 20));
        left.Children.Add(_rail.At(row: 1));
        left.Children.Add(up.At(row: 3));

        AutomationProperties.SetName(_filter, "Search");
        _filter.TextChanged += (_, _) => _show();
        var search = new Border { Width = 250, Height = 34, CornerRadius = new(17), Background = Look.Sheet, Padding = new(13, 0, 13, 0), Cursor = Cursors.IBeam, Child = Look.Columns("15 9 *", Look.Icon("search", 15, Look.Dim), new Border(), Look.Hinted(_filter, "Search")), ToolTip = "Ctrl+F" };
        search.MouseLeftButtonDown += (_, e) => { e.Handled = true; _filter.Focus(); };
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(search, true);
        _grow.Content = WindowButtons();
        Chip more = null!;
        more = Look.Round("more", "Menu", () => MenuUnder(more, Options()), 34, 17);
        var top = Look.Columns("Auto Auto * Auto", search, Look.Pill("plus", "Run", RunSomething, false, 34).Gap(left: 8), new Border(), Look.Row(more, _grow));
        top.Margin = new(12, 0, 10, 0);

        var right = new Grid { RowDefinitions = { new() { Height = new(54) }, new() } };
        right.Children.Add(top);
        right.Children.Add(new Border { CornerRadius = new(24), Background = Look.Sheet, Margin = new(10, 0, 10, 10), Padding = new(24, 22, 24, 12), Child = _sheet }.At(row: 1));
        Children.Add(Look.Columns("Auto *", left, right));

        PreviewKeyDown += OnKey;
        _tick = new(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => Look_(), Dispatcher);
        _tick.Stop();
        Loaded += (_, _) => { if (Host is { } h) h.Topmost = _kept.OnTop; Pace(); if (_now.Processes.Count == 0) Look_(); };
        Turn(_kept.Page, false);
    }

    public override AppView Again() { _tick.Stop(); return new TasksView(_look, _whatFacts, _hands, _kept, _now, _cpu, _memory, _graphics, _disk, _net); }
    public override void Closed() => _tick.Stop();
    public override void WindowStateChanged() { _grow.Content = WindowButtons(); Pace(); }

    // Out of sight it rests; so does it when the user paused it.
    private void Pace()
    {
        _tick.Interval = TimeSpan.FromSeconds(Math.Max(0.5, _kept.Every));
        if (_kept.Every > 0 && Host?.WindowState != WindowState.Minimized) _tick.Start(); else _tick.Stop();
    }

    /// <summary>Reads on another thread: some answers take longer than a frame.</summary>
    private async void Look_()
    {
        if (_busy) return;
        _busy = true;
        if (Environment.TickCount64 - _trafficAt > 10_000) { _trafficAt = Environment.TickCount64; _ = LookAtTraffic(); }
        try { Take(await Task.Run(_look)); }
        catch (Exception e) { Log.Error("tasks: a reading failed", e); }
        finally { _busy = false; }
    }

    internal void Take(MachineNow now)
    {
        _now = now;
        void Add(List<double> l, double v) { l.Add(v); if (l.Count > Long) l.RemoveAt(0); }
        Add(_cpu, now.Cpu / 100);
        Add(_memory, now.Used);
        Add(_graphics, now.Graphics / 100);
        Add(_disk, now.Disk / 100);
        Add(_net, now.Nets.Sum(n => n.Down + n.Up));
        _up.Text = $"{(int)now.Up.TotalHours}:{now.Up.Minutes:00}";
        Rail();
        _show();
        Pictures([.. now.Apps.Select(a => a.File)]);
    }

    // ---- pages

    private void Rail()
    {
        _rail.Children.Clear();
        foreach (var (icon, page, count) in new[] { ("app", TasksPage.Apps, _now.Apps.Count), ("chip", TasksPage.Hardware, 0), ("bolt", TasksPage.Startup, _startup?.Count ?? 0), ("gear", TasksPage.Services, _services?.Count(s => s.State == 4) ?? 0), ("list", TasksPage.Everything, _now.Processes.Count), ("timer", TasksPage.History, 0) })
        {
            var on = page == _kept.Page;
            var ink = on ? Look.Ink : Look.Text;
            var c = new Chip
            {
                Height = 36, Radius = new(18), Rest = on ? Look.Text : Look.Clear, Over = on ? Look.Text : null, Padding = new(14, 0, 13, 0), Margin = new(0, 0, 0, 2), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = Look.Columns("17 11 * Auto", Look.Icon(icon, 17, ink), new Border(), Look.Words(page.ToString(), 13.5, ink, on), Look.Mono(count == 0 ? "" : count.ToString(CultureInfo.InvariantCulture))),
            };
            AutomationProperties.SetName(c, page.ToString());
            c.Click += (_, _) => Turn(page);
            _rail.Children.Add(c);
        }
    }

    public void Turn(TasksPage page, bool remember = true)
    {
        _kept.Page = page;
        if (remember) Remembered.Save("tasks", _kept);
        (_picked, _step) = (null, null);
        // The columns of the history are its own.
        if (page == TasksPage.History ? _kept.Sort is not ("Name" or "Processor" or "Received" or "Sent") : _kept.Sort is "Received" or "Sent") (_kept.Sort, _kept.Up) = (page == TasksPage.History ? "Processor" : "Memory", false);
        if (_filter.Text.Length > 0) _filter.Text = "";
        // What is known is shown at once and read again meanwhile; the other pages only show how many there are.
        if (page == TasksPage.Startup) { _startup ??= _hands.Startup(); _use = _hands.Use(); }
        if (page == TasksPage.Services) _services ??= _hands.Services();
        _ = Lists();
        _sheet.Children.Clear();
        _sheet.RowDefinitions.Clear();
        _sheet.Children.Add(page switch { TasksPage.Hardware => Hardware(), TasksPage.Startup => StartupPage(), TasksPage.Services => ServicesPage(), TasksPage.Everything => Everything(), TasksPage.History => HistoryPage(), _ => AppsPage() });
        Rail();
        _show();
        Motion.Arrive(_sheet, fromY: 6);
        Keyboard.Focus(this);
    }

    private async Task Lists()
    {
        try
        {
            var (startup, services) = await Task.Run(() => (_hands.Startup(), _hands.Services()));
            (_startup, _services) = (startup, services);
            Rail();
            if (_kept.Page is TasksPage.Startup or TasksPage.Services) { _show(); Pictures([.. startup.Select(i => i.File)]); }
        }
        catch (Exception e) { Log.Error("tasks: the lists could not be read", e); }
    }

    // Each program's picture, read off the window's thread; a row shows its gear until it is there.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Windows.Media.ImageSource?> Drawn = new(StringComparer.OrdinalIgnoreCase);
    private static System.Windows.Media.ImageSource? PictureOf(string file) => Drawn.GetValueOrDefault(file);

    private async void Pictures(IReadOnlyList<string> files)
    {
        var missing = files.Where(f => f.Length > 0 && !Drawn.ContainsKey(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count == 0) return;
        await Task.Run(() => { foreach (var f in missing) Drawn[f] = AppIconCache.Load(f, 32); });
        _show();
    }

    private bool Fits(params string[] words) => _filter.Text.Trim() is not { Length: > 0 } f || words.Any(w => w.Contains(f, StringComparison.CurrentCultureIgnoreCase));

    private static string Percent(double v) => $"{v:0}%";
    private static string Gb(double bytes) => (bytes / (1L << 30)).ToString("0.0", CultureInfo.InvariantCulture);
    private static string Rate(double v) => v < 1024 ? "0" : ProcessTable.Size(v) + "/s";

    private static Border Card(UIElement content, double radius = 26) => new() { CornerRadius = new(radius), Background = Look.Card, Child = content };

    private static Grid Heads(string title, TextBlock says) => Look.Columns("* Auto", Look.Words(title, 15.5, strong: true), says);

    private static Grid Rows(params (GridLength H, UIElement E)[] rows)
    {
        var g = new Grid();
        for (var i = 0; i < rows.Length; i++) { g.RowDefinitions.Add(new() { Height = rows[i].H }); g.Children.Add(rows[i].E.At(row: i)); }
        return g;
    }

    private Grid AppsPage()
    {
        var (cpu, ghz) = (Look.Dots("0%", 9, 2.9), Look.Mono(""));
        var wave = new DotWave(Long, 9, 7.7, 4.2);
        var (memory, of) = (Look.Dots("0", 6.6, 2.1), Look.Mono(""));
        var field = new DotField(29, 5, 11, 6);
        var (gRing, dRing) = (new DotRing(96, 30, 4, 0), new DotRing(96, 30, 4, 0));
        var (gText, dText) = (Look.Dots("0", 3.2, 1), Look.Dots("0", 3.2, 1));
        gText.HorizontalAlignment = dText.HorizontalAlignment = HorizontalAlignment.Center;
        wave.HorizontalAlignment = field.HorizontalAlignment = HorizontalAlignment.Left;
        Border Ring(DotRing r, DotMatrix t, string name)
        {
            var words = Look.Words(name, 13.5, strong: true);
            words.HorizontalAlignment = HorizontalAlignment.Center;
            return Card(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new Grid { Width = 96, Height = 96, Children = { r, t } }, words.Gap(top: 8) } });
        }
        Border Big(string title, TextBlock says, UIElement number, FrameworkElement dots) => new()
        {
            CornerRadius = new(26), Background = Look.Card, Padding = new(22, 20, 22, 24),
            Child = Rows((GridLength.Auto, Heads(title, says)), (new(1, GridUnitType.Star), number), (GridLength.Auto, new Viewbox { Child = dots, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left })),
        };
        var rings = Rows((new(1, GridUnitType.Star), Ring(gRing, gText, "Graphics")), (new(12), new Border()), (new(1, GridUnitType.Star), Ring(dRing, dText, "Disk")));
        var cards = Look.Columns("486* 12 366* 12 150", Big("Processor", ghz, cpu, wave), new Border(), Big("Memory", of, Look.Row(memory, Look.Words("GB", 20, strong: true).Gap(18, 30)), field), new Border(), rings);
        cards.Height = 296;
        ToPage(cards.Children[0], TasksPage.Hardware);
        ToPage(cards.Children[2], TasksPage.Hardware);

        var list = new RowList<AppLine>(49, AppRowOf);
        var head = Look.Columns("8 * 196 178 100 104 8", new Border(), Sorter("Apps", 17), Sorter("Processor"), Sorter("Memory"), Sorter("Network"));
        ((Chip)head.Children[4]).ToolTip = "What each app sent and received in the last 5 minutes. Windows counts it in batches, so the newest part can be missing. Click to sort by it.";
        var none = Look.Words("Nothing here", 14, Look.Dim);
        none.HorizontalAlignment = HorizontalAlignment.Center;
        _show = () =>
        {
            cpu.Text = Percent(_now.Cpu);
            ghz.Text = _now.Ghz > 0 ? _now.Ghz.ToString("0.0", CultureInfo.InvariantCulture) + " GHz" : "";
            wave.Show(_cpu);
            memory.Text = Gb(_now.Memory.Total - _now.Memory.Free);
            of.Text = $"of {_now.Memory.Total / (double)(1L << 30):0} GB";
            field.Share = _now.Used;
            (gRing.Share, dRing.Share) = (_now.Graphics / 100, _now.Disk / 100);
            (gText.Text, dText.Text) = ($"{_now.Graphics:0}", $"{_now.Disk:0}");
            var apps = _now.Apps.Where(a => Fits(a.Row.Name, Path.GetFileName(a.File)));
            var items = Sorted(apps, a => a.Row.Name, a => a.Row.Cpu, a => a.Row.Memory, a => 0, a => 0, a => 0, a => TrafficOf(a.Row)).ToList();
            if (_now.Processes.Count > 0 && Fits(_now.Rest.Name)) items.Add(new(_now.Rest, "", 0, false));
            list.Items = items;
            none.Visibility = items.Count == 0 && _now.Processes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        };
        _step = by => Step(list, by, a => a.Row.Key.Length == 0 ? "rest" : a.Row.Key);
        return Rows((GridLength.Auto, cards), (new(56), head), (new(1, GridUnitType.Star), new Grid { Children = { list, none } }));
    }

    private void ToPage(UIElement e, TasksPage page)
    {
        if (e is not FrameworkElement f) return;
        f.Cursor = Cursors.Hand;
        f.MouseLeftButtonUp += (_, _) => Turn(page);
    }

    private void Step<T>(RowList<T> list, int by, Func<T, object> key)
    {
        if (list.Items.Count == 0) return;
        var at = list.Items.Select(key).ToList().FindIndex(k => k.Equals(_picked));
        at = Math.Clamp(at < 0 ? 0 : at + by, 0, list.Items.Count - 1);
        _picked = key(list.Items[at]);
        list.Reveal(at);
        list.Fill();
    }

    private FrameworkElement Sorter(string by, double big = 11)
    {
        var t = big > 11 ? Look.Words(by, big, strong: true) : Look.Mono(by);
        var key = big > 11 ? "Name" : by;
        var c = new Chip { Padding = new(4, 5, 8, 5), Margin = new(-4, 0, 0, 0), Radius = new(12), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, ToolTip = "Sort by " + key.ToLowerInvariant() };
        AutomationProperties.SetName(c, "Sort by " + key.ToLowerInvariant());
        void Face() => c.Content = _kept.Sort == key ? Look.Row(t, Look.Icon(_kept.Up ? "up" : "down", 10, Look.Dim).Gap(left: 6)) : t;
        Face();
        c.Click += (_, _) =>
        {
            (_kept.Up, _kept.Sort) = (_kept.Sort == key ? !_kept.Up : key == "Name", key);
            Remembered.Save("tasks", _kept);
            Turn(_kept.Page);
        };
        return c;
    }

    private IEnumerable<T> Sorted<T>(IEnumerable<T> all, Func<T, string> name, Func<T, double> cpu, Func<T, double> memory, Func<T, double> disk, Func<T, double> graphics, Func<T, double> id, Func<T, double>? network = null)
    {
        if (_kept.Sort == "Name") return _kept.Up ? all.OrderBy(name, StringComparer.CurrentCultureIgnoreCase) : all.OrderByDescending(name, StringComparer.CurrentCultureIgnoreCase);
        var by = _kept.Sort switch { "Processor" => cpu, "Disk" => disk, "Graphics" => graphics, "Number" => id, "Network" when network is not null => network, _ => memory };
        return (_kept.Up ? all.OrderBy(by) : all.OrderByDescending(by)).ThenBy(name, StringComparer.CurrentCultureIgnoreCase);
    }

    private (FrameworkElement, Action<AppLine>) AppRowOf()
    {
        AppLine? mine = null;
        var picture = new Image { Width = 26, Height = 26, Stretch = System.Windows.Media.Stretch.Uniform };
        var gear = Look.Icon("gear", 15);
        var icon = new Border { Width = 30, Height = 30, CornerRadius = new(9), Child = new Grid { Children = { gear, picture } }, HorizontalAlignment = HorizontalAlignment.Left };
        var (name, says) = (Look.Words("", 14.5, strong: true), Look.Mono(""));
        var (cBar, cText, mBar, mText) = (new DotField(20, 1, 6, 3.4), Look.Words("", 13, Look.Dim), new DotField(12, 1, 6, 3.4) { Head = null }, Look.Words("", 13, Look.Dim));
        cBar.VerticalAlignment = mBar.VerticalAlignment = VerticalAlignment.Center;
        cBar.HorizontalAlignment = mBar.HorizontalAlignment = HorizontalAlignment.Left;
        var net = Look.Words("", 13, Look.Dim);
        var end = new Chip { Height = 34, Radius = new(17), Rest = Look.Red, Over = Look.Of(0xFFE8323A), HorizontalContentAlignment = HorizontalAlignment.Center, Content = Look.Words("End task", 13.5, Look.White, true) };
        AutomationProperties.SetName(end, "End task");
        var names = Look.Columns("Auto Auto", name, says.Gap(left: 12));
        names.HorizontalAlignment = HorizontalAlignment.Left;
        var row = new Border { CornerRadius = new(20), Padding = new(8, 0, 8, 0), Background = Look.Clear, Child = Look.Columns("46 * 196 178 100 104", icon, names, Look.Columns("132 *", cBar, cText), Look.Columns("84 *", mBar, mText), net, end) };
        end.Click += (_, _) => { if (mine is { } a) _ = End(a.Row.Name, a.Row.Ids); };
        row.MouseLeftButtonDown += (_, e) =>
        {
            if (mine is not { } a) return;
            _picked = a.Row.Key.Length == 0 ? "rest" : a.Row.Key;
            Keyboard.Focus(this);
            if (e.ClickCount == 2) { if (a.Window != 0) WindowListNative.Activate(a.Window); else Turn(TasksPage.Everything); return; }
            _show();
        };
        row.MouseRightButtonUp += (_, e) =>
        {
            if (mine is not { } a || a.Row.Ids.Count == 0) return;
            e.Handled = true;
            _picked = a.Row.Key;
            _show();
            var first = _now.Processes.FirstOrDefault(p => p.Id == a.Row.Ids[0]);
            Menu([new("open", "Switch to", a.Window != 0 ? () => WindowListNative.Activate(a.Window) : null, "Enter"), new("x", "Close its window", a.Window != 0 ? () => WindowListNative.RequestClose(a.Window) : null),
                .. first is null ? [] : Rows(first, a.Row.Name, a.Row.Ids, e.GetPosition(this))], e.GetPosition(this));
        };
        return (row, a =>
        {
            if (mine?.File != a.File || mine is null || picture.Source is null)
            {
                picture.Source = PictureOf(a.File);
                gear.Visibility = picture.Source is null ? Visibility.Visible : Visibility.Collapsed;
                icon.Background = picture.Source is null ? Look.Page : Look.Clear;
            }
            mine = a;
            var on = _picked is string k && k == (a.Row.Key.Length == 0 ? "rest" : a.Row.Key);
            row.Background = on ? Look.Picked : Look.Clear;
            (name.Text, says.Text) = (a.Row.Name, a.Hung ? "not responding" : a.Row.Says);
            says.Foreground = a.Hung ? Look.Danger : Look.Dim;
            cBar.Head = a.Row.Cpu >= 25 ? Look.Red : null; // red only for one that keeps the PC busy
            (cBar.Share, cText.Text) = (a.Row.Cpu < 0.5 ? 0.01 : a.Row.Cpu / 40, Percent(a.Row.Cpu)); // 40% of the whole processor fills it, as in the design
            var share = _now.Memory.Total == 0 ? 0 : (double)a.Row.Memory / _now.Memory.Total;
            (mBar.Share, mText.Text) = (Math.Max(0.01, share * 4), ProcessTable.Size(a.Row.Memory));
            net.Text = _traffic is null ? "" : Amount(TrafficOf(a.Row));
            end.Visibility = on && a.Row.Ids.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        });
    }

    private Grid Everything()
    {
        const string columns = "* 80 90 100 110 90 90";
        var list = new RowList<ProcessLine>(38, () =>
        {
            ProcessLine? mine = null;
            var name = Look.Words("", 13.5);
            var from = Look.Mono("", 10.5);
            var cells = Enumerable.Range(0, 5).Select(_ => Look.Words("", 13, Look.Dim)).ToArray();
            var end = new Chip { Height = 28, Radius = new(14), Rest = Look.Red, Over = Look.Of(0xFFE8323A), HorizontalContentAlignment = HorizontalAlignment.Center, Content = Look.Words("End task", 12.5, Look.White, true) };
            AutomationProperties.SetName(end, "End task");
            var names = Look.Columns("Auto Auto", name, from.Gap(left: 10));
            names.HorizontalAlignment = HorizontalAlignment.Left;
            var row = new Border { CornerRadius = new(16), Padding = new(12, 0, 6, 0), Background = Look.Clear, Child = Look.Columns(columns, names, cells[0], cells[1], cells[2], cells[3], cells[4], end) };
            end.Click += (_, _) => { if (mine is { } p) _ = End(p.Name, [p.Id]); };
            row.MouseLeftButtonDown += (_, _) => { if (mine is { } p) { _picked = (p.Id, p.Started); Keyboard.Focus(this); _show(); } };
            row.MouseRightButtonUp += (_, e) =>
            {
                if (mine is not { } p) return;
                e.Handled = true;
                _picked = (p.Id, p.Started);
                _show();
                Menu(Rows(p, p.Name, [p.Id], e.GetPosition(this)), e.GetPosition(this));
            };
            return (row, p =>
            {
                mine = p;
                var on = _picked is (int id, long at) && id == p.Id && at == p.Started;
                row.Background = on ? Look.Picked : Look.Clear;
                (name.Text, from.Text) = (p.Name, p.File.Length > 0 ? Path.GetFileName(p.File) : "");
                (cells[0].Text, cells[1].Text, cells[2].Text, cells[3].Text, cells[4].Text) = (p.Id.ToString(CultureInfo.InvariantCulture), p.Cpu < 0.05 ? "0%" : $"{p.Cpu:0.0}%", ProcessTable.Size(p.Memory), Rate(p.Disk), Percent(p.Graphics));
                cells[1].Foreground = p.Cpu >= 10 ? Look.Text : Look.Dim;
                end.Visibility = on ? Visibility.Visible : Visibility.Hidden;
            });
        });
        var head = Look.Columns("12 " + columns + " 6", new Border(), Sorter("Everything", 17), Sorter("Number"), Sorter("Processor"), Sorter("Memory"), Sorter("Disk"), Sorter("Graphics"));
        var facts = Look.Mono("");
        _show = () =>
        {
            list.Items = [.. Sorted(_now.Processes.Where(p => Fits(p.Name, Path.GetFileName(p.File), p.Id.ToString(CultureInfo.InvariantCulture))), p => p.Name, p => p.Cpu, p => p.Memory, p => p.Disk, p => p.Graphics, p => p.Id)];
            facts.Text = $"{_now.Processes.Count} processes, {_now.Memory.Threads:n0} threads, {_now.Memory.Handles:n0} handles";
        };
        _step = by => Step(list, by, p => (p.Id, p.Started));
        return Rows((new(44), head), (new(1, GridUnitType.Star), list), (new(26), facts.Gap(left: 12)));
    }

    private ScrollViewer Hardware()
    {
        var all = new Grid { ColumnDefinitions = { new(), new() { Width = new(12) }, new() } };
        var shows = new List<Action>();
        var n = 0;
        void Section(string title, Func<string> says, Func<string> number, List<double> history, Func<double>? most, Func<IReadOnlyList<(string, string)>> facts, FrameworkElement? extra = null)
        {
            var (s, dots, wave) = (Look.Mono(says()), Look.Dots("0", 6.6, 2.1), new DotWave(Long, 7, 7.7, 4.2));
            s.MaxWidth = 280;
            var grid = new Grid { ColumnDefinitions = { new(), new() } };
            var cells = new List<TextBlock>();
            var i = 0;
            foreach (var (name, _) in facts())
            {
                if (i % 2 == 0) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                var v = Look.Words("", 14, strong: true);
                cells.Add(v);
                grid.Children.Add(new StackPanel { Margin = new(0, 14, 12, 0), Children = { Look.Mono(name), v.Gap(top: 3) } }.At(i % 2, i / 2));
                i++;
            }
            var body = new StackPanel { Children = { Heads(title, s), dots.Gap(top: 18, bottom: 18), new Viewbox { Child = wave, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left } } };
            if (extra is not null) body.Children.Add(extra.Gap(top: 14));
            body.Children.Add(grid);
            if (n % 2 == 0) all.RowDefinitions.Add(new() { Height = GridLength.Auto });
            all.Children.Add(new Border { CornerRadius = new(26), Background = Look.Card, Padding = new(22, 20, 22, 22), Margin = new(0, 0, 0, 12), Child = body }.At(n % 2 * 2, n / 2));
            n++;
            shows.Add(() =>
            {
                (s.Text, dots.Text) = (says(), number());
                var top = most?.Invoke() ?? 1;
                wave.Show(most is null ? history : [.. history.Select(h => h / Math.Max(1, top))]);
                var f = facts();
                for (var k = 0; k < Math.Min(cells.Count, f.Count); k++) cells[k].Text = f[k].Item2;
            });
        }

        var c = _facts.Cores;
        var coreDots = new WrapPanel();
        var each = new List<(DotField Bar, TextBlock Text)>();
        for (var i = 0; i < c.Logical; i++)
        {
            var (bar, text) = (new DotField(10, 1, 6, 3.4), Look.Mono("0%", 10));
            bar.VerticalAlignment = VerticalAlignment.Center;
            each.Add((bar, text));
            coreDots.Children.Add(new Border { Width = 106, Height = 20, Child = Look.Row(bar, text.Gap(left: 6)), ToolTip = "Core " + i });
        }
        shows.Add(() => { for (var i = 0; i < Math.Min(each.Count, _now.EachCore.Count); i++) (each[i].Bar.Share, each[i].Text.Text) = (_now.EachCore[i] / 100, Percent(_now.EachCore[i])); });
        Section("Processor", () => _facts.Processor, () => Percent(_now.Cpu), _cpu, null, () =>
        [
            ("Speed now", $"{_now.Ghz:0.00} GHz"), ("Base speed", $"{_facts.BaseGhz:0.00} GHz"), ("Sockets, cores", $"{c.Sockets}, {c.Cores}"), ("Logical processors", c.Logical.ToString(CultureInfo.InvariantCulture)),
            ("Processes", _now.Memory.Processes.ToString("n0", CultureInfo.CurrentCulture)), ("Threads", _now.Memory.Threads.ToString("n0", CultureInfo.CurrentCulture)), ("Handles", _now.Memory.Handles.ToString("n0", CultureInfo.CurrentCulture)), ("Up time", $"{_now.Up.Days} d {_now.Up:hh\\:mm\\:ss}"),
            ("Virtual machines", c.Virtual ? "On" : "Off"), ("L1, L2, L3 cache", $"{ProcessTable.Size(c.L1)}, {ProcessTable.Size(c.L2)}, {ProcessTable.Size(c.L3)}"),
        ], coreDots);
        var m = _facts.Modules;
        var field = new DotField(38, 5, 11, 6);
        shows.Add(() => field.Share = _now.Used);
        Section("Memory", () => $"{Gb(_now.Memory.Total)} GB", () => Percent(_now.Used * 100), _memory, null, () =>
        [
            ("In use", Gb(_now.Memory.Total - _now.Memory.Free) + " GB"), ("Available", Gb(_now.Memory.Free) + " GB"), ("Committed", $"{Gb(_now.Memory.Committed)} of {Gb(_now.Memory.CommitLimit)} GB"), ("Cached", Gb(_now.Memory.Cached) + " GB"),
            ("Paged pool", ProcessTable.Size(_now.Memory.Paged)), ("Non-paged pool", ProcessTable.Size(_now.Memory.NonPaged)), ("Speed", m is { Speed: > 0 } ? $"{m.Speed} MT/s" : "Not known"), ("Slots used", m is null ? "Not known" : $"{m.Used} of {m.Slots}" + (m.Form.Length > 0 ? ", " + m.Form : "")),
        ], new Viewbox { Child = field, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left });
        Section("Graphics", () => _facts.Graphics.Count > 0 ? string.Join(", ", _facts.Graphics.Select(g => g.Name)) : "", () => Percent(_now.Graphics), _graphics, null, () =>
        [
            ("Own memory", ProcessTable.Size(_now.GraphicsMemory)), ("Shared memory", ProcessTable.Size(_now.SharedMemory)), ("3D", Percent(Engine("3D"))), ("Copying", Percent(Engine("Copy"))), ("Video in", Percent(Engine("VideoDecode"))), ("Video out", Percent(Engine("VideoEncode"))),
            .. _facts.Graphics.Select((g, i) => (_facts.Graphics.Count == 1 ? "Driver" : "Driver " + (i + 1), g.Driver)),
        ]);
        double Engine(string name) => _now.Engines.FirstOrDefault(e => e.Name.Replace(" ", "") == name).Share;
        Section("Disk", () => _now.Disks.Count == 1 ? _now.Disks[0].Name : $"{_now.Disks.Count} disks", () => Percent(_now.Disk), _disk, null, () =>
        [
            ("Reading", Rate(_now.Disks.Sum(d => d.Read))), ("Writing", Rate(_now.Disks.Sum(d => d.Write))),
            .. _now.Disks.Select(d => ("Disk " + d.Name, $"{Percent(d.Busy)}, {Rate(d.Read)} in, {Rate(d.Write)} out")),
            .. Drives().Select(d => ($"Free on {d.Name[..2]}", $"{Gb(d.AvailableFreeSpace)} of {Gb(d.TotalSize)} GB")),
        ]);
        Section("Network", () => string.Join(", ", _now.Nets.Select(x => x.Name)), () => (_net.Count == 0 ? 0 : _net[^1] / 125000).ToString("0.0", CultureInfo.InvariantCulture), _net, () => _net.DefaultIfEmpty(1).Max(), () =>
        [
            ("Receiving", Mbit(_now.Nets.Sum(x => x.Down))), ("Sending", Mbit(_now.Nets.Sum(x => x.Up))),
            .. _now.Nets.SelectMany(x => new[] { (x.Kind + " link", $"{x.Speed / 1e6:0} Mbit/s"), ("IPv4 address", x.Address) }),
        ]);
        static string Mbit(double bytes) => $"{bytes / 125000:0.0} Mbit/s";
        _show = () => { foreach (var s in shows) s(); };
        // The number of disks and networks is only known after the first look, and changes with a cable.
        var shape = (_now.Disks.Count, _now.Nets.Count);
        shows.Add(() => { if ((_now.Disks.Count, _now.Nets.Count) != shape) { shape = (_now.Disks.Count, _now.Nets.Count); Dispatcher.BeginInvoke(() => { if (_kept.Page == TasksPage.Hardware) Turn(TasksPage.Hardware, false); }); } });
        return Look.Scroller(all);
    }

    private static IEnumerable<DriveInfo> Drives()
    {
        foreach (var d in DriveInfo.GetDrives()) if (d.DriveType == DriveType.Fixed && d.IsReady) yield return d;
    }

    private Grid StartupPage()
    {
        var list = new RowList<StartupItem>(52, () =>
        {
            StartupItem? mine = null;
            var picture = new Image { Width = 26, Height = 26, HorizontalAlignment = HorizontalAlignment.Left };
            var gear = Look.Icon("app", 15);
            var icon = new Border { Width = 30, Height = 30, CornerRadius = new(9), Child = new Grid { Children = { gear, picture } }, HorizontalAlignment = HorizontalAlignment.Left };
            var (name, publisher, from) = (Look.Words("", 14.5, strong: true), Look.Mono(""), Look.Words("", 13, Look.Dim));
            var impact = Look.Words("", 13, Look.Dim);
            var toggle = new Chip { Height = 32, Radius = new(16), HorizontalContentAlignment = HorizontalAlignment.Center };
            toggle.Click += (_, _) => { if (mine is { } i) _ = Switch(i); };
            var row = new Border { CornerRadius = new(20), Padding = new(8, 0, 8, 0), Background = Look.Clear, Child = Look.Columns("46 * 130 150 86", icon, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, publisher.Gap(top: 2) } }, impact, from, toggle) };
            row.MouseLeftButtonDown += (_, _) => { if (mine is { } i) { _picked = i.Keep + i.Entry; Keyboard.Focus(this); _show(); } };
            row.MouseRightButtonUp += (_, e) =>
            {
                if (mine is not { } i) return;
                e.Handled = true;
                Menu([new("bolt", i.On ? "Turn off" : "Turn on", i.Locked ? null : () => _ = Switch(i)), new("folder", "Open file location", File.Exists(i.File) ? () => ShellLinkNative.Reveal(i.File) : null), new("globe", "Search the web", () => Web(i.Name))], e.GetPosition(this));
            };
            return (row, i =>
            {
                if (mine != i || picture.Source is null)
                {
                    picture.Source = PictureOf(i.File);
                    gear.Visibility = picture.Source is null ? Visibility.Visible : Visibility.Collapsed;
                    icon.Background = picture.Source is null ? Look.Page : Look.Clear;
                }
                mine = i;
                row.Background = _picked is string k && k == i.Keep + i.Entry ? Look.Picked : Look.Clear;
                (name.Text, publisher.Text, from.Text) = (i.Name, i.Publisher, i.From);
                var use = ImpactOf(i);
                (impact.Text, impact.Foreground) = (use is null ? "" : StartMeter.Says(use), use is not null && StartMeter.Says(use) == "High" ? Look.Text : Look.Dim);
                impact.ToolTip = use is null ? null : $"{use.Cpu:0.0} s of processor time and {ProcessTable.Size(use.Disk)} of disk in the first two minutes after signing in";
                toggle.Rest = i.On ? Look.Text : Look.Page;
                toggle.Content = Look.Words(i.On ? "On" : "Off", 13, i.On ? Look.Ink : Look.Text, true);
                toggle.IsEnabled = !i.Locked;
                toggle.ToolTip = i.Locked ? "Set by whoever looks after this PC" : i.Everyone ? "Needs administrator rights" : null;
                AutomationProperties.SetName(toggle, i.Name + (i.On ? " on" : " off"));
            });
        });
        var (facts, when) = (Look.Mono(""), Look.Mono(""));
        _show = () =>
        {
            list.Items = [.. _startup!.Where(i => Fits(i.Name, i.Publisher))];
            facts.Text = $"{_startup!.Count(i => i.On)} of {_startup!.Count} start with Windows";
            when.Text = _use?.StartAt is { } at ? $"Impact: measured at the sign-in on {at:d MMMM, HH:mm}" : "Impact: NotWin measures it the next time you sign in to Windows";
        };
        _step = by => Step(list, by, i => i.Keep + i.Entry);
        return Rows((new(44), Look.Columns("54 * 130 150 86 8", new Border(), new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(-46, 0, 0, 0), Children = { Look.Words("Startup", 17, strong: true) } }, Look.Mono("Impact"), Look.Mono("For"), new Border(), new Border())), (new(1, GridUnitType.Star), list), (new(26), Look.Columns("8 * Auto 8", new Border(), when, facts)));
    }

    private async Task Switch(StartupItem i)
    {
        var done = await Task.Run(() => _hands.Set(i, !i.On));
        _startup = _hands.Startup();
        _show();
        if (!done) await AskAsync("It stays as it was", "Windows did not allow this change.", ["OK"]);
    }

    private Grid ServicesPage()
    {
        const string columns = "* 220 120 80";
        var list = new RowList<ServiceRow>(38, () =>
        {
            ServiceRow? mine = null;
            var (name, own, state, pid) = (Look.Words("", 13.5), Look.Mono(""), Look.Words("", 13, Look.Dim), Look.Words("", 13, Look.Dim));
            var row = new Border { CornerRadius = new(16), Padding = new(12, 0, 12, 0), Background = Look.Clear, Child = Look.Columns(columns, name.Gap(right: 12), own.Gap(right: 12), state, pid) };
            row.MouseLeftButtonDown += (_, _) => { if (mine is { } s) { _picked = s.Name; Keyboard.Focus(this); _show(); } };
            row.MouseRightButtonUp += (_, e) =>
            {
                if (mine is not { } s) return;
                e.Handled = true;
                _picked = s.Name;
                _show();
                Menu([new("play", "Start", s.State == 1 ? () => _ = Service(s, "start") : null), new("box", "Stop", s.State == 4 ? () => _ = Service(s, "stop") : null), new("rot", "Restart", s.State == 4 ? () => _ = Service(s, "restart") : null), MenuRow.Line,
                    new("list", "Show its process", s.Pid > 0 ? () => { Turn(TasksPage.Everything); _filter.Text = s.Pid.ToString(CultureInfo.InvariantCulture); } : null), new("open", "Windows' services", () => Launch("services.msc", "", false)), new("globe", "Search the web", () => Web(s.Shown + " service"))], e.GetPosition(this));
            };
            return (row, s =>
            {
                mine = s;
                row.Background = _picked is string k && k == s.Name ? Look.Picked : Look.Clear;
                (name.Text, own.Text, state.Text, pid.Text) = (s.Shown, s.Name, s.Says, s.Pid > 0 ? s.Pid.ToString(CultureInfo.InvariantCulture) : "");
                state.Foreground = s.State == 4 ? Look.Text : Look.Dim;
            });
        });
        var facts = Look.Mono("");
        _show = () =>
        {
            list.Items = [.. _services!.Where(s => Fits(s.Shown, s.Name, s.Pid.ToString(CultureInfo.InvariantCulture))).OrderBy(s => s.Shown, StringComparer.CurrentCultureIgnoreCase)];
            facts.Text = $"{_services!.Count(s => s.State == 4)} of {_services!.Count} running";
        };
        _step = by => Step(list, by, s => s.Name);
        return Rows((new(44), Look.Columns("12 " + columns + " 12", new Border(), Look.Words("Services", 17, strong: true), Look.Mono("Name"), Look.Mono("State"), Look.Mono("Number"))), (new(1, GridUnitType.Star), list), (new(26), facts.Gap(left: 12)));
    }

    private async Task Service(ServiceRow s, string what)
    {
        if (what != "start" && await AskAsync(what == "stop" ? "Stop this service?" : "Restart this service?", $"Parts of Windows or of a program may need “{s.Shown}”.", [what == "stop" ? "Stop" : "Restart", "Cancel"]) != 0) return;
        var done = await Task.Run(() =>
        {
            if (what != "restart") return _hands.Service(s.Name, what);
            if (!_hands.Service(s.Name, "stop")) return false;
            for (var i = 0; i < 40 && _hands.Services().FirstOrDefault(x => x.Name == s.Name)?.State != 1; i++) Thread.Sleep(250);
            return _hands.Service(s.Name, "start");
        });
        await Task.Delay(400); // it answers before the service has changed
        _services = _hands.Services();
        if (_kept.Page == TasksPage.Services) _show();
        if (!done) await AskAsync("It stays as it was", "Windows did not allow this change.", ["OK"]);
    }

    // ---- what can be done with a process

    private List<MenuRow> Rows(ProcessLine p, string name, IReadOnlyList<int> ids, Point at) =>
    [
        new("x", "End task", () => _ = End(name, ids), "Del", Danger: true), new("x", "End it and all it started", () => _ = End(name, Tree(ids))), MenuRow.Line,
        new("sort", "Priority", () => Priority(p, at)), new("chip", "Processors it may use", () => Affinity(p, at)), new("bolt", "Efficiency mode", () => Efficient(p, ids), "", MachineNative.StateOf(p.Id)?.Efficient == true), MenuRow.Line,
        new("folder", "Open file location", p.File.Length > 0 ? () => ShellLinkNative.Reveal(p.File) : null), new("globe", "Search the web", () => Web(p.File.Length > 0 ? Path.GetFileName(p.File) + " " + p.Name : p.Name)),
        new("copy", "Copy its facts", () => Copy(p)), new("info", "Properties", p.File.Length > 0 ? () => Launch(p.File, "", false, "properties") : null), new("list", "Show its processes", _kept.Page == TasksPage.Apps ? () => { Turn(TasksPage.Everything); _filter.Text = p.File.Length > 0 ? Path.GetFileName(p.File) : p.Name; } : null),
    ];

    /// <summary>These and every process they started, directly or not.</summary>
    private List<int> Tree(IReadOnlyList<int> ids)
    {
        var all = MachineNative.Processes();
        var list = ids.ToList();
        for (var i = 0; i < list.Count; i++)
        {
            var up = all.FirstOrDefault(p => p.Id == list[i]);
            if (up is not null) list.AddRange(all.Where(p => p.Parent == up.Id && p.Id != 0 && p.Started >= up.Started && !list.Contains(p.Id)).Select(p => p.Id)); // an older one only has the number of a parent long gone
        }
        return list;
    }

    internal async Task End(string name, IReadOnlyList<int> ids)
    {
        var lines = ids.Select(i => _now.Processes.FirstOrDefault(p => p.Id == i) ?? new(i, 0, name, "", 0, 0, 0, 0, 0, false)).ToList();
        if (lines.Any(p => _hands.IsCritical(p.Id)))
        {
            await AskAsync("Windows needs this one", $"The PC would stop at once if “{name}” ended.", ["OK"]);
            return;
        }
        var explorer = lines.Any(p => Path.GetFileName(p.File).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase));
        if (explorer && await AskAsync("Restart Explorer?", "Windows' desktop and taskbar belong to it. It is started again right away.", ["Restart", "Cancel"]) != 0) return;
        var denied = await Task.Run(() => lines.Where(p => _hands.End(p) is not null).Select(p => p.Id).ToList());
        if (explorer) { await Task.Delay(1200); if (Process.GetProcessesByName("explorer").Length == 0) Launch("explorer.exe", "", false); }
        if (denied.Count > 0 && await AskAsync("It needs administrator rights", $"Windows does not let you end “{name}” without them.", ["Ask Windows", "Cancel"]) == 0) await Task.Run(() => _hands.EndElevated(denied));
        Look_();
    }

    private async void Told(int? wrong)
    {
        if (wrong is null) return;
        await AskAsync("It stays as it was", wrong == 5 ? "This one belongs to Windows or runs with administrator rights." : "Windows did not allow this change.", ["OK"]);
    }

    private void Priority(ProcessLine p, Point at)
    {
        var now = MachineNative.StateOf(p.Id)?.Priority;
        Menu([.. new[] { ("Realtime", 0x100), ("High", 0x80), ("Above normal", 0x8000), ("Normal", 0x20), ("Below normal", 0x4000), ("Low", 0x40) }
            .Select(x => new MenuRow("sort", x.Item1, async () =>
            {
                if (x.Item2 is 0x100 or 0x80 && await AskAsync("Change the priority?", "Other programs, and Windows itself, may become slow.", ["Change", "Cancel"]) != 0) return;
                Told(MachineNative.SetPriority(p.Id, x.Item2));
            }, "", now == x.Item2))], at);
    }

    private void Affinity(ProcessLine p, Point at)
    {
        if (MachineNative.StateOf(p.Id) is not { } s) { Told(5); return; }
        void Use(nint cores) { Told(MachineNative.SetAffinity(p.Id, cores)); if (!Busy) Affinity(p, at); }
        Menu([new("chip", "All of them", () => Use(s.AllCores), "", s.Affinity == s.AllCores), MenuRow.Line,
            .. Enumerable.Range(0, Math.Min(64, Environment.ProcessorCount)).Where(i => (s.AllCores >> i & 1) != 0).Select(i =>
            {
                var next = s.Affinity ^ (nint)1 << i;
                return new MenuRow("chip", "Processor " + i, next == 0 ? null : () => Use(next), "", (s.Affinity >> i & 1) != 0);
            })], at);
    }

    private void Efficient(ProcessLine p, IReadOnlyList<int> ids)
    {
        var on = MachineNative.StateOf(p.Id)?.Efficient != true;
        Told(ids.Select(i => MachineNative.SetEfficient(i, on)).ToList().FirstOrDefault(x => x is not null));
    }

    private static void Copy(ProcessLine p)
    {
        try { Clipboard.SetText($"{p.Name}\t{p.Id}\t{p.Cpu:0.0}%\t{ProcessTable.Size(p.Memory)}\t{p.File}"); }
        catch (System.Runtime.InteropServices.COMException) { } // another program holds the clipboard
    }

    private static void Web(string what) => ShellLinkNative.Open("https://www.bing.com/search?q=" + Uri.EscapeDataString(what));

    // ---- run something, options, keys

    private static bool Launch(string file, string args, bool admin, string? verb = null)
    {
        try
        {
            ForegroundNative.AllowAnyForeground();
            using var p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true, Verb = admin ? "runas" : verb ?? "", WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException) { return e is System.ComponentModel.Win32Exception { NativeErrorCode: 1223 }; } // 1223: the user said no
    }

    private void RunSomething()
    {
        var field = Look.Field(16);
        AutomationProperties.SetName(field, "What to run");
        var wrong = Look.Mono("", 11, Look.Danger);
        var admin = false;
        Chip rights = null!;
        rights = Look.Pill("bolt", "As administrator", () => { admin = !admin; rights.Rest = admin ? Look.FolderBack : Look.Card; }, false, 36);
        void Go()
        {
            var typed = Environment.ExpandEnvironmentVariables(field.Text.Trim());
            if (typed.Length == 0) return;
            var (file, args) = RunLine.Split(typed, f => File.Exists(f) || Directory.Exists(f));
            if (Launch(file, args, admin)) Over(null);
            else wrong.Text = "Windows can't find it";
        }
        field.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Go(); } };
        var browse = Look.Pill("folder", "Browse", () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Programs|*.exe;*.bat;*.cmd;*.msc;*.lnk|All files|*.*" };
            if (d.ShowDialog() == true) field.Text = $"\"{d.FileName}\"";
        }, false, 36);
        var card = new Border
        {
            Width = 480, CornerRadius = new(28), Background = Look.Float, BorderBrush = Look.Edge, BorderThickness = new(1), Padding = new(26), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Children =
                {
                    Look.Words("Run", 21, strong: true), Look.Words("A program, folder, document or web address.", 13.5, Look.Dim).Gap(top: 8),
                    new Border { Height = 46, CornerRadius = new(23), Background = Look.Sheet, Padding = new(18, 0, 18, 0), Margin = new(0, 18, 0, 8), Child = field }, wrong.Gap(18, 0, 0, 10),
                    Look.Columns("Auto 8 Auto * Auto", browse, new Border(), rights, new Border(), Look.Pill(null, "Start", Go, true, 36)),
                },
            },
        };
        var veil = new Grid { Background = Look.Veil, Children = { card } };
        veil.MouseDown += (_, e) => { if (!card.IsMouseOver) { e.Handled = true; Over(null); } };
        veil.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Over(null); } };
        Over(veil);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { field.Focus(); });
    }

    private List<MenuRow> Options()
    {
        MenuRow Speed(string says, double every) => new("timer", says, () => { _kept.Every = every; Remembered.Save("tasks", _kept); Pace(); }, "", _kept.Every == every);
        return
        [
            new("plus", "Run something", RunSomething, "Ctrl N"), new("rot", "Look now", Look_, "F5"), MenuRow.Line,
            Speed("Twice a second", 0.5), Speed("Every second", 1), Speed("Every 4 seconds", 4), Speed("Paused", 0), MenuRow.Line,
            new("pin", "Keep on top", () => { _kept.OnTop = !_kept.OnTop; Remembered.Save("tasks", _kept); if (Host is { } h) h.Topmost = _kept.OnTop; }, "", _kept.OnTop),
            new("app", "Windows' Task Manager", () => Launch(Path.Combine(Environment.SystemDirectory, "Taskmgr.exe"), "", false)),
        ];
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Busy) return;
        if (Hot(e.Key, Keyboard.Modifiers, e.OriginalSource is TextBox)) e.Handled = true;
    }

    internal bool Hot(Key key, ModifierKeys with, bool typing)
    {
        switch (with, key)
        {
            case (ModifierKeys.Control, Key.F): _filter.Focus(); _filter.SelectAll(); return true;
            case (ModifierKeys.Control, Key.N): RunSomething(); return true;
            case (ModifierKeys.None, Key.F5): if (_kept.Page is TasksPage.Startup or TasksPage.Services) Turn(_kept.Page); Look_(); return true;
            case (ModifierKeys.None, Key.Escape) when _filter.Text.Length > 0: _filter.Text = ""; return true;
            case (ModifierKeys.None, Key.Down): _step?.Invoke(1); return true;
            case (ModifierKeys.None, Key.Up): _step?.Invoke(-1); return true;
            case (ModifierKeys.Control, >= Key.D1 and <= Key.D6): Turn((TasksPage)(key - Key.D1)); return true;
            case (ModifierKeys.None, Key.Delete) when !typing:
                if (_kept.Page == TasksPage.Apps && _now.Apps.FirstOrDefault(a => a.Row.Key.Equals(_picked)) is { } app) _ = End(app.Row.Name, app.Row.Ids);
                else if (_picked is (int id, long at) && _now.Processes.FirstOrDefault(p => p.Id == id && p.Started == at) is { } one) _ = End(one.Name, [one.Id]);
                return true;
            case (ModifierKeys.None, Key.Enter) when !typing && _kept.Page == TasksPage.Apps && _now.Apps.FirstOrDefault(a => a.Row.Key.Equals(_picked)) is { Window: not 0 } to: WindowListNative.Activate(to.Window); return true;
        }
        return false;
    }
}
