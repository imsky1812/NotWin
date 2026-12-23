using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Texts;
using NotWin.Native;
using NotWin.Notch.Dashboard;

namespace NotWin.Apps.Notes;

/// <summary>
/// Notepad (approved mockup 2026-12-23) with what Windows' own does: tabs that come back, find and replace, go to, encodings
/// and line ends, zoom, wrap, fonts, spelling and printing. Texts and names are never logged.
/// </summary>
internal sealed class NotepadView : AppView
{
    public sealed class Kept
    {
        public bool Wrap { get; set; } = true;
        public bool TitleLine { get; set; } = true;
        public bool Status { get; set; } = true;
        public bool Spelling { get; set; }
        public string Font { get; set; } = "";
        public int Zoom { get; set; } = 100;
        public List<string> Recent { get; set; } = [];
    }

    public sealed record KeptPage(string? Path, string? Text, string Code, string LineEnd, int Caret);
    public sealed class Session { public List<KeptPage> Pages { get; set; } = []; public int At { get; set; } }

    // Every window lives on one thread; a test's thread has its own.
    [ThreadStatic] private static List<NotepadView>? _windows;
    private static List<NotepadView> Open_ => _windows ??= [];
    private readonly List<Page> _pages;
    private readonly Dictionary<Page, Editor> _editors = [];
    private readonly Kept _kept;
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal };
    private readonly Grid _sheet = new(), _paper = new();
    private readonly Grid _status = new() { Height = 86, Margin = new(30, 0, 30, 0) };
    private readonly Notch.DotMatrix _words = Look.Dots("0", 5.4, 1.7);
    private readonly TextBlock _place = Look.Mono(""), _wordsLabel = Look.Mono("words");
    private readonly ContentControl _right = new() { Focusable = false };
    private readonly ContentControl _grow = new() { Focusable = false };
    private readonly StackPanel _find = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 16, 18, 0), Visibility = Visibility.Collapsed };
    private readonly TextBox _what = Look.Field(14), _with = Look.Field(14);
    private readonly TextBlock _found = Look.Mono("");
    private readonly DispatcherTimer _later;
    private bool _case, _whole, _replacing;
    private int _at;

    public override string Title => "Notepad";
    public override Size Start => new(1000, 800);
    public override Size Least => new(520, 360);

    /// <summary>File dialogs; tests answer themselves.</summary>
    public Func<string?> PickOpen { get; init; } = () =>
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = "Text files|*.txt;*.md;*.log;*.csv;*.json;*.xml;*.ini;*.cfg|All files|*.*", FilterIndex = 2 };
        return d.ShowDialog() == true ? d.FileName : null;
    };
    public Func<string, string?> PickSave { get; init; } = name =>
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = "Text file|*.txt|Markdown|*.md|All files|*.*", FileName = name, DefaultExt = ".txt" };
        return d.ShowDialog() == true ? d.FileName : null;
    };

    public Page Now => _pages[_at];
    public IReadOnlyList<Page> Pages => _pages;
    public Editor Editor => _editors[Now];
    protected override IInputElement? Back => _editors.TryGetValue(Now, out var e) ? e.Box : null;

    /// <param name="restore">Brings back the tabs of the last time (the first window only).</param>
    public NotepadView(bool restore = true) : this(restore ? Restored(out var at) : None(out at), at, Remembered.Load<Kept>("notepad")) { }

    private NotepadView(List<Page> pages, int at, Kept kept)
    {
        (_pages, _at, _kept) = (pages, Math.Clamp(at, 0, pages.Count - 1), kept);
        Background = Look.Window;
        AllowDrop = true;
        var plus = Look.Round("plus", "New tab", () => Add(Page.New()), 34, 16);
        Chip more = null!;
        more = Look.Round("more", "Menu", () => MenuUnder(more, Commands()), 34, 17);
        _grow.Content = WindowButtons();
        var strip = new ScrollViewer { Content = _tabs, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        strip.PreviewMouseWheel += (_, e) => strip.ScrollToHorizontalOffset(strip.HorizontalOffset - e.Delta);
        var tabs = new Grid { ColumnDefinitions = { new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto }, new() } };
        tabs.Children.Add(strip);
        tabs.Children.Add(plus.At(1).Gap(6));
        var top = Look.Columns("* Auto", tabs, Look.Row(more, _grow));
        SizeChanged += (_, _) => strip.MaxWidth = Math.Max(120, ActualWidth - 240);
        top.Height = 54;
        top.Margin = new(14, 0, 10, 0);

        _place.Cursor = Cursors.Hand;
        _place.MouseLeftButtonUp += (_, _) => GoTo();
        var words = Look.Row(_words, _wordsLabel.Gap(left: 12));
        words.VerticalAlignment = _right.VerticalAlignment = VerticalAlignment.Bottom;
        _wordsLabel.VerticalAlignment = VerticalAlignment.Bottom;
        words.Margin = _right.Margin = new(0, 0, 0, 24);
        _right.HorizontalAlignment = HorizontalAlignment.Right;
        _status.Children.Add(words);
        _status.Children.Add(_right);

        _sheet.RowDefinitions.Add(new());
        _sheet.RowDefinitions.Add(new() { Height = GridLength.Auto });
        _sheet.Children.Add(_paper);
        _sheet.Children.Add(_find);
        _sheet.Children.Add(_status.At(row: 1));
        var all = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new() } };
        all.Children.Add(top);
        all.Children.Add(new Border { CornerRadius = new(28), Background = Look.Sheet, Margin = new(10, 0, 10, 10), Child = _sheet }.At(row: 1));
        Children.Add(all);

        AutomationProperties.SetName(_what, "Find");
        AutomationProperties.SetName(_with, "Replace with");
        _what.TextChanged += (_, _) => Seek(0, false);
        _later = new(TimeSpan.FromSeconds(1.5), DispatcherPriority.Background, (_, _) => { _later!.Stop(); Keep(); }, Dispatcher);
        _later.Stop();
        PreviewKeyDown += OnKey;
        PreviewMouseWheel += (_, e) => { if (Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Zoom(_kept.Zoom + Math.Sign(e.Delta) * 10); } };
        PreviewDragOver += (_, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { e.Effects = DragDropEffects.Copy; e.Handled = true; } };
        PreviewDrop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) { e.Handled = true; Open(files); } };
        Loaded += (_, _) => { if (Host is { } h) { h.Activated -= Look_; h.Activated += Look_; } };
        Open_.Add(this);
        Turn(_at);
    }

    public override AppView Again()
    {
        Take();
        Open_.Remove(this);
        _later.Stop();
        if (Host is { } h) h.Activated -= Look_;
        return new NotepadView(_pages, _at, _kept) { PickOpen = PickOpen, PickSave = PickSave };
    }

    // ---- tabs

    private void Take() { if (_editors.TryGetValue(Now, out var e)) Now.Caret = e.Start; }

    public void Turn(int at)
    {
        if (_at < _pages.Count) Take();
        _at = Math.Clamp(at, 0, _pages.Count - 1);
        Show();
        Motion.Arrive(_paper);
        if (_find.IsVisible) Seek(0, false);
        Keyboard.Focus(Editor.Box);
    }

    private void Show()
    {
        var page = Now;
        var note = _kept.TitleLine && _kept.Wrap && page.IsNote;
        if (_editors.TryGetValue(page, out var e) && e is NoteEditor != note) { page.Caret = e.Start; _editors.Remove(page); e = null; }
        if (e is null)
        {
            e = note ? new NoteEditor(page.Text) : new PlainEditor(page.Text);
            _editors[page] = e;
            var made = e;
            e.Changed += () => { if (_editors.GetValueOrDefault(page) == made) Changed(page, made); };
            e.Moved += Place;
            Commands(e);
            Dress(e);
            e.Select(Math.Min(page.Caret, page.Text.Length), 0);
        }
        else Dress(e);
        _paper.Children.Clear();
        _paper.Children.Add(e.Box);
        Strip();
        Facts();
    }

    private void Dress(Editor e)
    {
        var font = _kept.Font.Length == 0 ? TileChrome.Font : _kept.Font == "NotWin Mono" ? TileChrome.Mono : new FontFamily(_kept.Font);
        e.Dress(font, _kept.Zoom / 100.0, _kept.Wrap);
        SpellCheck.SetIsEnabled(e.Box, _kept.Spelling);
    }

    private void Changed(Page page, Editor e)
    {
        var was = page.Unsaved;
        var name = page.Name;
        page.Text = e.Text;
        page.History.Note(page.Text, DateTime.UtcNow);
        if (was != page.Unsaved || name != page.Name) Strip();
        Facts();
        if (_find.IsVisible) Count();
        _later.Stop();
        _later.Start();
    }

    private void Strip()
    {
        _tabs.Children.Clear();
        for (var i = 0; i < _pages.Count; i++)
        {
            var at = i;
            var page = _pages[i];
            var on = i == _at;
            var name = Look.Words(page.Name, 13.5, on ? Look.Text : Look.Dim);
            name.MaxWidth = 190;
            var content = Look.Row();
            if (page.Unsaved) content.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new(3.5), Background = Look.Accent }.Gap(right: 9));
            content.Children.Add(name);
            if (on) content.Children.Add(Look.Round("x", "Close tab", () => _ = Shut(page), 24, 12).Gap(left: 6));
            var tab = new Chip { Height = 32, Radius = new(16), Rest = on ? Look.Picked : Look.Clear, Padding = new(14, 0, on ? 6 : 14, 0), Margin = new(0, 0, 4, 0), Content = content, ToolTip = page.Path, Focusable = false };
            AutomationProperties.SetName(tab, "Tab " + page.Name);
            tab.Click += (_, e) => { if (e.OriginalSource == tab) Turn(at); };
            tab.MouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle) _ = Shut(page); };
            tab.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                Menu([new("x", "Close tab", () => _ = Shut(page), "Ctrl W"), new("x", "Close other tabs", _pages.Count > 1 ? () => _ = ShutOthers(page) : null), MenuRow.Line,
                    new("copy", "Copy path", page.Path is { } p ? () => Copy(p) : null), new("folder", "Show in folder", page.Path is { } f && File.Exists(f) ? () => ShellLinkNative.Reveal(f) : null)], e.GetPosition(this));
            };
            _tabs.Children.Add(tab);
            if (on) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(tab.BringIntoView));
        }
        if (Host is { } h) h.Title = Now.Name + " - Notepad";
    }

    private void Add(Page page)
    {
        // An empty first tab gives its place to what is opened.
        if (_pages.Count == 1 && Now is { Path: null, Text.Length: 0 } empty && page.Path is not null) { _pages[0] = page; _editors.Remove(empty); Turn(0); return; }
        _pages.Add(page);
        Turn(_pages.Count - 1);
        Later();
    }

    private void Later() { _later.Stop(); _later.Start(); }

    /// <summary>False: the user chose to stay.</summary>
    public async Task<bool> Shut(Page page)
    {
        if (page.Unsaved)
        {
            Turn(_pages.IndexOf(page));
            switch (await AskAsync("Save changes?", $"“{page.Name}” has changes that are not saved.", ["Save", "Don't save", "Cancel"]))
            {
                case 0: if (!await Save(page)) return false; break;
                case 2: return false;
            }
        }
        var at = _pages.IndexOf(page);
        if (at < 0) return true;
        _pages.RemoveAt(at);
        _editors.Remove(page);
        if (_pages.Count == 0)
        {
            _pages.Add(Page.New());
            _at = 0;
            if (Host is { } h) { h.CloseNow(); return true; }
        }
        _at = Math.Min(at <= _at ? Math.Max(0, _at - 1) : _at, _pages.Count - 1);
        Show();
        Keyboard.Focus(Editor.Box);
        Later();
        return true;
    }

    private async Task ShutOthers(Page stays) { foreach (var p in _pages.Where(p => p != stays).ToList()) if (!await Shut(p)) return; }

    // ---- files

    /// <summary>Opens files, each in a tab of its own; one that is open already is only shown.</summary>
    public override void Open(IReadOnlyList<string> args)
    {
        foreach (var path in args.Where(a => a.Length > 0 && !a.StartsWith('/')))
        {
            var full = Path.GetFullPath(path);
            var here = _pages.FindIndex(p => string.Equals(p.Path, full, StringComparison.OrdinalIgnoreCase));
            if (here >= 0) { Turn(here); continue; }
            try { Add(Page.Read(full)); }
            catch (FileNotFoundException) { Add(Page.New(full)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _ = AskAsync("It can't be opened", e.Message == "too large" ? "This file is larger than 100 MB." : $"Windows did not let NotWin read “{Path.GetFileName(full)}”.", ["OK"]);
                return;
            }
            Recall(full);
        }
    }

    private void Recall(string path)
    {
        _kept.Recent.RemoveAll(r => r.Equals(path, StringComparison.OrdinalIgnoreCase));
        _kept.Recent.Insert(0, path);
        if (_kept.Recent.Count > 12) _kept.Recent.RemoveRange(12, _kept.Recent.Count - 12);
        Remembered.Save("notepad", _kept);
    }

    public async Task<bool> Save(Page page, bool elsewhere = false)
    {
        var path = elsewhere ? null : page.Path;
        path ??= PickSave(page.Path is { } p ? Path.GetFileName(p) : string.Concat(page.Name.TrimEnd('…').Split(Path.GetInvalidFileNameChars())).Trim() + ".txt");
        if (path is null) return false;
        if (!TextFile.Fits(page.Text, page.Form))
        {
            if (await AskAsync("Some letters would be lost", $"{page.Form.Code} has no place for every letter in this text.", ["Save as UTF-8", "Cancel"]) != 0) return false;
            page.Form = page.Form with { Code = "UTF-8" };
        }
        try { page.Save(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (await AskAsync("It can't be saved here", e is UnauthorizedAccessException ? "The file is read-only, or this folder needs administrator rights." : "The disk is full, or another program holds the file.", ["Save elsewhere", "Cancel"]) != 0) return false;
            return await Save(page, true);
        }
        Recall(path);
        if (page == Now) Show(); else Strip();
        Later();
        return true;
    }

    private async Task SaveAll() { foreach (var p in _pages.Where(p => p.Unsaved).ToList()) if (!await Save(p)) return; }

    // The window came to the front: did another program write one of the files?
    private async void Look_(object? sender, EventArgs e)
    {
        if (Busy || !Now.ChangedOutside()) return;
        var page = Now;
        if (page.Unsaved && await AskAsync("The file changed", "Another program wrote this file. Loading it again loses your changes here.", ["Keep mine", "Load it again"]) != 1) { Strip(); Facts(); return; }
        try { page.Reload(); }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return; }
        _editors.Remove(page);
        Show();
    }

    // ---- what comes back the next time

    private static List<Page> None(out int at) { at = 0; return [Page.New()]; }

    private static List<Page> Restored(out int at)
    {
        var s = Remembered.Load<Session>("notepad-tabs");
        at = s.At;
        var pages = new List<Page>();
        foreach (var k in s.Pages)
        {
            if (k.Text is not null) pages.Add(Page.Again(k.Path, k.Text, new(k.Code, k.LineEnd), k.Caret));
            else if (k.Path is not null)
                try { var p = Page.Read(k.Path); p.Caret = k.Caret; pages.Add(p); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // gone since
        }
        return pages.Count > 0 ? pages : None(out at);
    }

    /// <summary>All windows' tabs; a saved file only by its path.</summary>
    private void Keep()
    {
        foreach (var v in Open_) v.Take();
        Remembered.Save("notepad-tabs", new Session
        {
            At = _at,
            Pages = [.. Open_.OrderBy(v => v == this ? 0 : 1).SelectMany(v => v._pages).Where(p => p.Path is not null || p.Text.Length > 0).Select(p => new KeptPage(p.Path, p.Unsaved ? p.Text : null, p.Form.Code, p.Form.LineEnd, p.Caret))],
        });
    }

    /// <summary>The last window keeps its tabs for the next time, so nothing is asked; one of several asks.</summary>
    public override bool MayClose()
    {
        if (Open_.Count <= 1 || !_pages.Any(p => p.Unsaved)) return true;
        _ = Each();
        return false;

        async Task Each()
        {
            foreach (var p in _pages.Where(p => p.Unsaved).ToList()) if (!await Shut(p)) return;
            Host?.CloseNow();
        }
    }

    public override void Closed()
    {
        _later.Stop();
        if (Open_.Count <= 1) Keep();
        Open_.Remove(this);
        if (Open_.Count > 0) Open_[0].Keep();
    }

    public override void WindowStateChanged() => _grow.Content = WindowButtons();

    // ---- commands

    private void Commands(Editor e)
    {
        void On(RoutedUICommand c, Action act) => e.Box.CommandBindings.Add(new(c, (_, x) => { x.Handled = true; act(); }, (_, x) => { x.CanExecute = true; x.Handled = true; }));
        On(ApplicationCommands.Undo, Undo);
        On(ApplicationCommands.Redo, Redo);
        On(ApplicationCommands.Cut, () => { if (e.Length > 0 && Copy(e.Selected)) e.Insert(""); });
        On(ApplicationCommands.Copy, () => { if (e.Length > 0) Copy(e.Selected); });
        On(ApplicationCommands.Paste, Paste);
        e.Box.PreviewDrop += (_, x) =>
        {
            if (x.Data.GetData(DataFormats.UnicodeText) is not string text) return;
            x.Handled = true; // only the words, never another program's fonts
            e.Insert(text);
        };
        e.Box.ContextMenu = null;
        e.Box.ContextMenuOpening += (_, x) => x.Handled = true;
        e.Box.PreviewMouseRightButtonUp += (_, x) => { x.Handled = true; Menu(Short(e), x.GetPosition(this)); };
    }

    private List<MenuRow> Short(Editor e)
    {
        var has = e.Length > 0;
        var rows = new List<MenuRow>();
        if (_kept.Spelling && e.Misspelt() is { } wrong)
        {
            rows.AddRange(wrong.Suggestions.Take(4).Select(s => new MenuRow("check", s, () => { wrong.Correct(s); })));
            rows.Add(new("x", "Ignore this word", wrong.IgnoreAll));
            rows.Add(MenuRow.Line);
        }
        rows.AddRange([
            new("undo", "Undo", Now.History.CanUndo ? Undo : null, "Ctrl Z"), new("redo", "Redo", Now.History.CanRedo ? Redo : null, "Ctrl Y"), MenuRow.Line,
            new("cut", "Cut", has ? () => ApplicationCommands.Cut.Execute(null, e.Box) : null, "Ctrl X"), new("copy", "Copy", has ? () => Copy(e.Selected) : null, "Ctrl C"), new("paste", "Paste", Paste, "Ctrl V"), new("bin", "Delete", has ? () => e.Insert("") : null, "Del"),
            new("text", "Select all", () => e.Select(0, e.Text.Length), "Ctrl A"), MenuRow.Line, new("globe", "Search the web", has ? Web : null, "Ctrl E")]);
        return rows;
    }

    internal List<MenuRow> Commands() =>
    [
        new("plus", "New tab", () => Add(Page.New()), "Ctrl N"), new("winw", "New window", Another, "Ctrl Shift N"), new("open", "Open", () => { if (PickOpen() is { } p) Open([p]); }, "Ctrl O"),
        new("undo", "Recent files", _kept.Recent.Count > 0 ? Recent : null), new("save", "Save", () => _ = Save(Now), "Ctrl S"), new("save", "Save as", () => _ = Save(Now, true), "Ctrl Shift S"), new("save", "Save all", () => _ = SaveAll(), "Ctrl Alt S"), new("print", "Print", Print, "Ctrl P"), MenuRow.Line,
        new("search", "Find", () => Finder(false), "Ctrl F"), new("sort", "Replace", () => Finder(true), "Ctrl H"), new("arrow", "Go to line", GoTo, "Ctrl G"), new("timer", "Time and date", Stamp, "F5"), MenuRow.Line,
        new("list", "Word wrap", () => Set(k => k.Wrap = !k.Wrap), "", _kept.Wrap), new("text", "First line as title", () => Set(k => k.TitleLine = !k.TitleLine), "", _kept.TitleLine), new("pane", "Status bar", () => Set(k => k.Status = !k.Status), "", _kept.Status),
        new("check", "Check spelling", () => Set(k => k.Spelling = !k.Spelling), "", _kept.Spelling), new("text", "Font", Fonts), new("zoomin", "Zoom in", () => Zoom(_kept.Zoom + 10), "Ctrl +"), new("zoomout", "Zoom out", () => Zoom(_kept.Zoom - 10), "Ctrl -"),
    ];

    private void Set(Action<Kept> change)
    {
        change(_kept);
        Remembered.Save("notepad", _kept);
        Take();
        Show();
    }

    private void Zoom(int percent) => Set(k => k.Zoom = Math.Clamp(percent, 10, 500));

    private void Another()
    {
        var w = new AppWindow(new NotepadView(false));
        w.Show();
        w.Front();
    }

    private void Recent() => Menu([.. _kept.Recent.Select(r => new MenuRow("doc", Path.GetFileName(r), () => Open([r]))), MenuRow.Line, new("bin", "Clear this list", () => { _kept.Recent.Clear(); Remembered.Save("notepad", _kept); })], new(ActualWidth - 300, 60));

    private void Fonts() => Menu([new("text", "NotWin", () => Set(k => k.Font = ""), "", _kept.Font.Length == 0), new("text", "NotWin Mono", () => Set(k => k.Font = "NotWin Mono"), "", _kept.Font == "NotWin Mono"), MenuRow.Line,
        .. System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).Order(StringComparer.CurrentCultureIgnoreCase).Select(f => new MenuRow("text", f, () => Set(k => k.Font = f), "", _kept.Font == f))], new(ActualWidth - 300, 60));

    public void Undo() => Step(Now.History.Undo());
    public void Redo() => Step(Now.History.Redo());

    private void Step(TextEdit? s)
    {
        if (s is null) return;
        Editor.Replace(s.At, s.Length, s.Put); // the history knows this text already
        Editor.Select(s.Caret, 0);
    }

    private static bool Copy(string text)
    {
        for (var i = 0; ; i++)
        {
            try { Clipboard.SetText(text); return true; }
            catch (System.Runtime.InteropServices.COMException) when (i < 5) { Thread.Sleep(30); }
            catch (System.Runtime.InteropServices.COMException) { return false; }
        }
    }

    private void Paste()
    {
        try { if (Clipboard.GetText() is { Length: > 0 } t) Editor.Insert(Lines(t)); }
        catch (System.Runtime.InteropServices.COMException) { } // another program holds it
    }

    private static string Lines(string t) => t.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");

    private void Stamp() => Editor.Insert(DateTime.Now.ToString("t", CultureInfo.CurrentCulture) + " " + DateTime.Now.ToString("d", CultureInfo.CurrentCulture));

    private void Web()
    {
        var q = Editor.Selected.Trim();
        if (q.Length > 0) ShellLinkNative.Open("https://www.bing.com/search?q=" + Uri.EscapeDataString(q.Length > 500 ? q[..500] : q));
    }

    private void Print()
    {
        var d = new PrintDialog();
        if (d.ShowDialog() != true) return;
        var doc = new FlowDocument { FontFamily = Editor.Box is RichTextBox r ? r.Document.FontFamily : Editor.Box.FontFamily, FontSize = 14, PagePadding = new(72), ColumnWidth = double.MaxValue, PageWidth = d.PrintableAreaWidth, PageHeight = d.PrintableAreaHeight, Foreground = Look.Black, TextAlignment = TextAlignment.Left };
        foreach (var l in Now.Text.Split("\r\n")) doc.Blocks.Add(new Paragraph(new Run(l)) { Margin = new(0) });
        try { d.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, Now.Name); }
        catch (Exception e) { Log.Info("notepad: printing failed: " + e.GetType().Name); _ = AskAsync("It was not printed", "The printer did not take it.", ["OK"]); }
    }

    // ---- the foot of the page

    private void Place()
    {
        var (line, column) = TextFacts.At(Now.Text, Editor.Start);
        _place.Text = $"Line {line}, column {column}" + (Editor.Length > 0 ? $", {Editor.Length} selected" : "");
    }

    private void Facts()
    {
        _status.Visibility = _kept.Status ? Visibility.Visible : Visibility.Collapsed;
        var n = TextFacts.Words(Now.Text);
        _words.Text = n.ToString(CultureInfo.InvariantCulture);
        _wordsLabel.Text = n == 1 ? "word" : "words";
        Place();
        TextBlock Part(string text, string says, Action<FrameworkElement> act)
        {
            var t = Look.Mono(text);
            t.Cursor = Cursors.Hand;
            t.ToolTip = says;
            t.MouseLeftButtonUp += (_, _) => act(t);
            return t;
        }
        void Form(FrameworkElement at) => Menu([
            .. TextForm.Codes.Select(c => new MenuRow("text", c, () => { Now.Form = Now.Form with { Code = c }; Strip(); Facts(); Later(); }, "", c == Now.Form.Code)), MenuRow.Line,
            .. new[] { "\r\n", "\n", "\r" }.Select(l => new MenuRow("list", new TextForm("", l).Ends, () => { Now.Form = Now.Form with { LineEnd = l }; Strip(); Facts(); Later(); }, "", l == Now.Form.LineEnd))],
            at.TranslatePoint(new(-60, -360), this));
        void Sizes(FrameworkElement at) => Menu([.. new[] { 50, 75, 100, 125, 150, 200, 300 }.Select(z => new MenuRow("zoomin", z + "%", () => Zoom(z), z == 100 ? "Ctrl 0" : "", z == _kept.Zoom))], at.TranslatePoint(new(-60, -290), this));
        var saved = Now.Unsaved
            ? Look.Row(new Border { Width = 7, Height = 7, CornerRadius = new(3.5), Background = Look.Accent }, Look.Mono("Not saved", 11, Look.Text).Gap(left: 9))
            : Look.Row(Look.Icon("check", 13), Look.Mono(Now.Path is null ? "Empty" : "Saved", 11, Look.Text).Gap(left: 7));
        var save = new Border { Child = saved, Background = Look.Clear, Cursor = Cursors.Hand, ToolTip = "Save" };
        save.MouseLeftButtonUp += (_, _) => { if (Now.Unsaved) _ = Save(Now); };
        if (_place.Parent is System.Windows.Controls.Panel p) p.Children.Remove(_place);
        _right.Content = Look.Row(_place, Part(Now.Form.Code, Now.Form.Ends, Form).Gap(left: 26), Part(_kept.Zoom + "%", "Zoom", Sizes).Gap(left: 26), save.Gap(left: 26));
    }

    // ---- find, replace, go to

    public void Finder(bool replace)
    {
        _replacing = replace;
        if (Editor.Length is > 0 and < 200 && !Editor.Selected.Contains('\n')) _what.Text = Editor.Selected;
        _find.Children.Clear();
        foreach (var f in new[] { _what, _with }) if (f.Parent is System.Windows.Controls.Panel old) old.Children.Remove(f);
        if (_found.Parent is System.Windows.Controls.Panel was) was.Children.Remove(_found);
        Chip Option(string icon, string says, Func<bool> on, Action flip)
        {
            Chip c = null!;
            c = Look.Round(icon, says, () => { flip(); c.Rest = on() ? Look.FolderFront : Look.Clear; Seek(0, false); }, 32, 15);
            c.Rest = on() ? Look.FolderFront : Look.Clear;
            return c;
        }
        var first = Look.Columns("16 10 150 Auto Auto Auto Auto Auto Auto", Look.Icon("search", 16, Look.Dim), new Border(), Look.Hinted(_what, "Find"), _found.Gap(8, 0, 6),
            Option("text", "Match case", () => _case, () => _case = !_case), Option("mark", "Whole words", () => _whole, () => _whole = !_whole),
            Look.Round("up", "Find previous", () => Seek(-1), 32, 14), Look.Round("down", "Find next", () => Seek(1), 32, 14), Look.Round("x", "Close find", Unfind, 32, 13));
        _find.Children.Add(new Border { Height = 44, CornerRadius = new(22), Background = Look.Card, Padding = new(16, 0, 7, 0), Child = first });
        if (replace)
            _find.Children.Add(new Border
            {
                Height = 44, CornerRadius = new(22), Background = Look.Card, Padding = new(16, 0, 7, 0), Margin = new(0, 8, 0, 0),
                Child = Look.Columns("16 10 * Auto Auto", Look.Icon("pencil", 15, Look.Dim), new Border(), Look.Hinted(_with, "Replace with"), Look.Pill(null, "Replace", ReplaceOne, false, 32), Look.Pill(null, "Replace all", () => ReplaceAll(), false, 32)),
            });
        _find.Visibility = Visibility.Visible;
        Seek(0, false);
        _what.Focus();
        _what.SelectAll();
    }

    private void Unfind() { _find.Visibility = Visibility.Collapsed; Keyboard.Focus(Editor.Box); }

    private IReadOnlyList<int> Hits() => TextFacts.Find(Now.Text, _what.Text, _case, _whole);

    private void Count()
    {
        var hits = Hits();
        var at = Editor.Length == _what.Text.Length ? hits.ToList().BinarySearch(Editor.Start) : -1;
        _found.Text = _what.Text.Length == 0 ? "" : hits.Count == 0 ? "None" : at >= 0 ? $"{at + 1} of {hits.Count}" : $"{hits.Count}";
    }

    /// <summary>To the next (1) or the one before (-1), round the end; 0: the first from the caret on.</summary>
    public void Seek(int way, bool open = true)
    {
        if (open && !_find.IsVisible && _what.Text.Length == 0) { Finder(false); return; }
        var hits = Hits();
        if (hits.Count > 0)
        {
            var from = Editor.Start;
            var i = way < 0 ? hits.Count(h => h < from) - 1 : hits.Count(h => way > 0 && Editor.Length > 0 ? h <= from : h < from);
            Editor.Select(hits[(i + hits.Count) % hits.Count], _what.Text.Length);
        }
        Count();
    }

    public void ReplaceOne()
    {
        if (Hits().Contains(Editor.Start) && Editor.Length == _what.Text.Length && _what.Text.Length > 0) Editor.Insert(_with.Text);
        Seek(0);
    }

    public void ReplaceAll()
    {
        var n = Hits().Count;
        if (n == 0) return;
        var caret = Editor.Start;
        Editor.Replace(0, Now.Text.Length, TextFacts.Replace(Now.Text, _what.Text, _with.Text, _case, _whole));
        Editor.Select(Math.Min(caret, Now.Text.Length), 0);
        _found.Text = $"{n} done";
    }

    private void GoTo()
    {
        var most = Now.Text.Count(c => c == '\n') + 1;
        var field = Look.Field(15);
        field.Text = TextFacts.At(Now.Text, Editor.Start).Line.ToString(CultureInfo.InvariantCulture);
        AutomationProperties.SetName(field, "Line");
        void Go()
        {
            if (!int.TryParse(field.Text, out var line)) return;
            ToLine(Math.Clamp(line, 1, most));
            Unfind();
        }
        field.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Go(); } };
        _find.Children.Clear();
        _find.Children.Add(new Border { Height = 44, CornerRadius = new(22), Background = Look.Card, Padding = new(18, 0, 7, 0), Child = Look.Columns("Auto 90 Auto Auto Auto", Look.Mono("Line").Gap(right: 12), field, Look.Mono("of " + most).Gap(right: 8), Look.Pill(null, "Go", Go, true, 32), Look.Round("x", "Close find", Unfind, 32, 13)) });
        _find.Visibility = Visibility.Visible;
        field.Focus();
        field.SelectAll();
    }

    public void ToLine(int line)
    {
        var at = 0;
        for (var i = 1; i < line; i++) at = Now.Text.IndexOf('\n', at) + 1;
        Editor.Select(at, 0);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Busy) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Hot(key, Keyboard.Modifiers)) { e.Handled = true; return; }
        if (e.OriginalSource == _what && key == Key.Enter) { e.Handled = true; Seek(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1); }
        else if (e.OriginalSource == _with && key == Key.Enter) { e.Handled = true; ReplaceOne(); }
    }

    internal bool Hot(Key key, ModifierKeys with)
    {
        switch (with, key)
        {
            case (ModifierKeys.Control, Key.N or Key.T): Add(Page.New()); return true;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.N): Another(); return true;
            case (ModifierKeys.Control, Key.O): if (PickOpen() is { } p) Open([p]); return true;
            case (ModifierKeys.Control, Key.S): _ = Save(Now); return true;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.S): _ = Save(Now, true); return true;
            case (ModifierKeys.Control | ModifierKeys.Alt, Key.S): _ = SaveAll(); return true;
            case (ModifierKeys.Control, Key.W): _ = Shut(Now); return true;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.W): Host?.Close(); return true;
            case (ModifierKeys.Control, Key.P): Print(); return true;
            case (ModifierKeys.Control, Key.F): Finder(false); return true;
            case (ModifierKeys.Control, Key.H): Finder(true); return true;
            case (ModifierKeys.Control, Key.G): GoTo(); return true;
            case (ModifierKeys.Control, Key.E): Web(); return true;
            case (ModifierKeys.Control, Key.Tab): Turn((_at + 1) % _pages.Count); return true;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.Tab): Turn((_at + _pages.Count - 1) % _pages.Count); return true;
            case (ModifierKeys.Control, >= Key.D1 and <= Key.D9): if (key - Key.D1 < _pages.Count) Turn(key == Key.D9 ? _pages.Count - 1 : key - Key.D1); return true;
            case (ModifierKeys.Control or ModifierKeys.Control | ModifierKeys.Shift, Key.OemPlus or Key.Add): Zoom(_kept.Zoom + 10); return true;
            case (ModifierKeys.Control, Key.OemMinus or Key.Subtract): Zoom(_kept.Zoom - 10); return true;
            case (ModifierKeys.Control, Key.D0 or Key.NumPad0): Zoom(100); return true;
            case (ModifierKeys.None, Key.F3): Seek(1); return true;
            case (ModifierKeys.Shift, Key.F3): Seek(-1); return true;
            case (ModifierKeys.None, Key.F5): Stamp(); return true;
            case (ModifierKeys.None, Key.Escape) when _find.IsVisible: Unfind(); return true;
        }
        return false;
    }
}
