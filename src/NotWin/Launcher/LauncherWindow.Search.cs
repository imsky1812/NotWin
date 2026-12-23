using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core.Launcher;
using NotWin.Panel;
using NotWin.Theme;

namespace NotWin.Launcher;

/// <summary>Search (approved 2026-12-23, "Tiles"): the chosen result large, a tile for each thing it can do, and every match below.</summary>
public partial class LauncherWindow
{
    /// <summary>One thing that can be done with a result: a tile in Search, a row in the right-click menu.</summary>
    internal sealed record ItemAction(string Text, string Icon, Action Do, bool Closes = true, bool Danger = false, int Group = 0);

    private readonly DispatcherTimer _rest = new() { Interval = TimeSpan.FromMilliseconds(130) };
    private LaunchItem? _restItem, _chosen;
    private List<ItemAction> _actions = [];
    private string? _sure; // restart or shut down was pressed once
    private int _action; // the tile Enter presses

    /// <summary>Tab on an answer: the sum goes on in the calculator.</summary>
    public event Action<string>? CalculatorRequested;

    /// <summary>"Switch to it" / "Close" on an app that is open.</summary>
    public event Action<LaunchItem>? SwitchRequested;
    public event Action<LaunchItem>? CloseWindowsRequested;

    private void BuildSearch()
    {
        _rest.Tick += (_, _) =>
        {
            _rest.Stop();
            if (_restItem is { } item) _vm.HoverSelect(item);
        };
        SearchBox.SelectionChanged += (_, _) => ShowRest();
    }

    // ---- what is typed

    // The best match, when it begins with what is typed, shows its other letters after the caret.
    private void ShowRest()
    {
        Rest.Inlines.Clear();
        var typed = SearchBox.Text;
        if (_vm.View != LauncherView.Results || _vm.Results.Count == 0 || _vm.Results[0].Kind == LaunchKind.Answer || typed.Length > 30 || SearchBox.CaretIndex != typed.Length) return;
        var rest = Typing.Rest(typed, _vm.Results[0].Name);
        if (rest.Length == 0) return;
        Rest.Inlines.Add(new Run(typed) { Foreground = Brushes.Transparent });
        var tail = new Run(rest);
        tail.SetResourceReference(TextElement.ForegroundProperty, "Shell.Placeholder");
        Rest.Inlines.Add(tail);
    }

    /// <summary>Right or End at the end of the text: the shown letters are typed.</summary>
    private bool TakeRest()
    {
        if (Rest.Inlines.LastInline is not Run tail) return false;
        SearchBox.Text += tail.Text;
        SearchBox.CaretIndex = SearchBox.Text.Length;
        return true;
    }

    private static readonly string[] ScopeNames = ["All", "Apps", "Settings", "Files"];

    private void DrawScopes()
    {
        Scopes.Visibility = _surface == LauncherSurface.Search && _vm.Answer is null ? Visibility.Visible : Visibility.Collapsed;
        Scopes.Children.Clear();
        for (var i = 0; i < ScopeNames.Length; i++)
        {
            var scope = (SearchScope)i;
            var on = _vm.Scope == scope;
            var pill = new Border { CornerRadius = new(15), Height = 30, Padding = new(14, 0, 14, 0), Margin = new(0, 0, 6, 0), Child = PanelParts.Words(ScopeNames[i], 12.5, on ? "Shell.Glass" : "Shell.Soft", strong: true) };
            pill.Themed(Border.BackgroundProperty, on ? "Shell.Text" : "Shell.Card").Press(ScopeNames[i], () => _vm.Scope = scope);
            pill.ToolTip = $"Ctrl+{i + 1}";
            pill.Focusable = false;
            Scopes.Children.Add(pill);
        }
    }

    // The letters that were typed stand out in a name.
    private TextBlock Marked(string name, double size)
    {
        var (at, length) = Typing.Match(_vm.Query, name);
        var text = PanelParts.Words(length == 0 ? name : "", size, length == 0 ? "Shell.Text" : "Shell.Dim", strong: true);
        if (length == 0) return text;
        var hit = new Run(name.Substring(at, length));
        hit.SetResourceReference(TextElement.ForegroundProperty, "Shell.Text");
        text.Inlines.Add(new Run(name[..at]));
        text.Inlines.Add(hit);
        text.Inlines.Add(new Run(name[(at + length)..]));
        return text;
    }

    /// <summary>An item's own icon, or a line icon for what has none.</summary>
    private static FrameworkElement Picture(LaunchItem item, double size, int px)
    {
        var line = item.Kind == LaunchKind.Address ? "globe" : item.Kind != LaunchKind.Command ? null : item.Target switch
        {
            "lock" => "lock", "sleep" => "moon", "restart" => "rot", "shutdown" => "power", "dark" => "half", "shot" => "crop", "clips" => "paste", _ => "grid",
        };
        return line is null ? new Image { Width = size, Height = size, Source = LauncherIcons.For(item, px) } : PanelParts.Icon(line, size);
    }

    // The pointer chooses what it rests on. In the results it must be able to cross other rows on its way up to the tiles.
    private void RestOn(LaunchItem item)
    {
        _rest.Stop();
        if (_vm.View != LauncherView.Results) { _vm.HoverSelect(item); return; }
        _restItem = item;
        _rest.Start();
    }

    internal List<ItemAction> ActionsFor(LaunchItem item)
    {
        if (item.Kind == LaunchKind.Command)
        {
            if (!Commands.Asks(item.Target)) return [new("Do it", "arrow", () => _vm.Activate(item))];
            return _sure == item.Id ? [new($"Press again to {item.Name.ToLowerInvariant()}", "power", () => _vm.Activate(item), Danger: true)] : [new(item.Name, "power", () => _sure = item.Id, false)];
        }
        var open = _vm.Windows(item);
        var all = new List<ItemAction>();
        if (open > 0) all.Add(new("Switch to it", "swap", () => SwitchRequested?.Invoke(item)));
        all.Add(new(open > 0 ? "Open new" : "Open", open > 0 ? "plus" : "arrow", () => _vm.Activate(item)));
        if (item.Kind == LaunchKind.App || item.Kind == LaunchKind.File && CanElevate(item.Target)) all.Add(new("Run as administrator", "shield", () => RunAsAdminRequested?.Invoke(item)));
        if (HasFileLocation(item)) all.Add(new("Open file location", "folder", () => RevealRequested?.Invoke(item)));
        if (item.Kind != LaunchKind.App) return all;
        // Pinning keeps the launcher open, to go on with.
        all.Add(_vm.IsPinned(item) ? new("Unpin from Start", "pin", () => UnpinRequested?.Invoke(item), false, Group: 1) : new("Pin to Start", "pin", () => PinRequested?.Invoke(item), false, Group: 1));
        all.Add(_vm.IsPinnedToTaskbar(item) ? new("Unpin from taskbar", "desk", () => TaskbarUnpinRequested?.Invoke(item), false, Group: 1) : new("Pin to taskbar", "desk", () => TaskbarPinRequested?.Invoke(item), false, Group: 1));
        if (open > 0) all.Add(new(open == 1 ? "Close window" : "Close all windows", "x", () => CloseWindowsRequested?.Invoke(item), Group: 2));
        all.Add(new("Uninstall", "bin", () => UninstallRequested?.Invoke(item), Danger: true, Group: 2));
        return all;
    }

    private void RenderSuggested()
    {
        SuggestTiles.Children.Clear();
        foreach (var app in _vm.MostUsed)
        {
            var name = PanelParts.Words(app.Name, 14, strong: true);
            var mark = RunMark(app);
            mark.HorizontalAlignment = HorizontalAlignment.Right;
            mark.VerticalAlignment = VerticalAlignment.Top;
            mark.Margin = new();
            var tile = Interactive(new Border
            {
                Name = "Tile", CornerRadius = new(20), Padding = new(16, 15, 16, 14), Margin = new(4),
                Child = new Grid { Children = { new StackPanel { Children = { new Image { Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, Source = LauncherIcons.For(app, 48) }, name.Gap(top: 16) } }, mark } },
            }, app);
            Motion.Hover(tile);
            if (_arriving) Motion.PopIn(tile, delay: Motion.Stagger(SuggestTiles.Children.Count));
            SuggestTiles.Children.Add(tile);
        }
        SearchRecentView.Visibility = _vm.Recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        SearchRecent.Children.Clear();
        foreach (var file in _vm.Recent) SearchRecent.Children.Add(RecentRow(file));
    }

    private void RenderResults()
    {
        ClearResults();
        DrawScopes();
        var results = _vm.Results;
        NoResults.Visibility = results.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var sum = results.Count > 0 && results[0].Kind == LaunchKind.Answer;
        if (sum) HeroSlot.Children.Add(AnswerCard(results[0], _vm.Answer!));
        var large = _surface == LauncherSurface.Search; // Start has no room for the large tile: its row says it
        for (var i = sum ? 1 : 0; i < results.Count && (results.Count > 1 || !large); i++) ResultRows.Children.Add(results[i].Kind == LaunchKind.Answer ? AnswerRow(results[i]) : ResultRow(results[i]));
        RowsTile.Margin = new(0, large || sum ? 8 : 0, 0, 0);
        ((TextBlock)NoResults.Child).Text = _vm.Scope == SearchScope.All ? "No matches on this PC" : $"Nothing in {ScopeNames[(int)_vm.Scope]}";
        RowsTile.Visibility = ResultRows.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClearResults()
    {
        _rest.Stop();
        _restItem = null;
        HeroSlot.Children.Clear();
        ActionTiles.Children.Clear();
        ResultRows.Children.Clear();
        _actions = [];
    }

    // The large tile and the action tiles follow the chosen result; a worked-out sum keeps its place on top.
    private void ShowChosen(LaunchItem? item)
    {
        if (item?.Id != _chosen?.Id) (_action, _sure) = (0, null);
        _chosen = item;
        foreach (var row in ResultRows.Children.OfType<Border>()) Paint(row, item is not null && row.Tag is LaunchItem it && it.Id == item.Id);
        var sum = HeroSlot.Children.OfType<Border>().FirstOrDefault(b => b.Tag is LaunchItem { Kind: LaunchKind.Answer });
        if (sum is not null) sum.BorderThickness = new(ReferenceEquals(sum.Tag, item) ? 1.5 : 0);
        else
        {
            HeroSlot.Children.Clear();
            if (item is not null && _surface == LauncherSurface.Search) HeroSlot.Children.Add(Hero(item));
        }
        _actions = item is null or { Kind: LaunchKind.Answer } ? [] : ActionsFor(item);
        _action = Math.Clamp(_action, 0, Math.Max(_actions.Count - 1, 0));
        DrawActions();
    }

    private Border Hero(LaunchItem item)
    {
        var face = Circle(item, 60, 38, 64);
        var about = PanelParts.Mono(About(item), 12).Gap(top: 5);
        if (item.Kind == LaunchKind.File) _ = FillAsync(item, face, about);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Marked(item.Name, 22), about } };
        return Interactive(new Border
        {
            CornerRadius = new(24), Padding = new(16), ToolTip = item.Name,
            Child = Look.Columns("Auto *", face.Gap(right: 18), words),
        }.Themed(Border.BackgroundProperty, "Shell.Card"), item, PressFirst);
    }

    private const int ActionColumns = 3;

    private void DrawActions()
    {
        ActionTiles.Children.Clear();
        ActionTiles.ColumnDefinitions.Clear();
        ActionTiles.RowDefinitions.Clear();
        for (var i = 0; i < ActionColumns; i++) ActionTiles.ColumnDefinitions.Add(new());
        var wide = 1 + (ActionColumns - _actions.Count % ActionColumns) % ActionColumns; // "Open" fills what the last row would leave empty
        for (var i = 0; i < _actions.Count; i++)
        {
            var cell = i == 0 ? 0 : i + wide - 1;
            if (cell % ActionColumns == 0 || i == 0) ActionTiles.RowDefinitions.Add(new() { Height = GridLength.Auto });
            ActionTiles.Children.Add(ActionTile(_actions[i], i == _action).At(cell % ActionColumns, cell / ActionColumns, i == 0 ? wide : 1));
        }
    }

    private Border ActionTile(ItemAction a, bool chosen)
    {
        var ink = chosen ? "Shell.Glass" : a.Danger ? "Shell.Danger" : "Shell.Text"; // the one Enter presses is filled
        var tile = new Border
        {
            CornerRadius = new(16), Padding = new(14, 13, 10, 13), Margin = new(4),
            Child = Look.Columns("Auto *", PanelParts.Icon(a.Icon, 17, ink), PanelParts.Words(a.Text, 13, ink, strong: true).Gap(left: 10)),
        }.Themed(Border.BackgroundProperty, chosen ? "Shell.Text" : "Shell.Card").Press(a.Text, () => Run(a));
        tile.Focusable = false; // the keyboard stays in the field
        Motion.Hover(tile);
        return tile;
    }

    // Windows only knows how to do that with programs and scripts.
    private static bool CanElevate(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant() is ".exe" or ".bat" or ".cmd" or ".msc" or ".com" or ".lnk";

    private void PressFirst()
    {
        if (_actions.Count > 0) Run(_actions[0]);
    }

    private void Run(ItemAction a)
    {
        a.Do();
        if (a.Closes) Dismissed?.Invoke();
        else ShowChosen(_vm.SelectedItem); // Pin becomes Unpin
    }

    /// <summary>Enter on a result presses the filled tile. False: there are no tiles.</summary>
    private bool RunAction()
    {
        if (_vm.View != LauncherView.Results || _action >= _actions.Count) return false;
        Run(_actions[_action]);
        return true;
    }

    private void StepAction(int by)
    {
        if (_vm.View != LauncherView.Results || _actions.Count == 0) return;
        _action = (_action + by + _actions.Count) % _actions.Count;
        DrawActions();
    }

    // The worked-out sum, large in dots (approved mockup 2026-12-23).
    private Border AnswerCard(LaunchItem item, Core.Calc.Answer a)
    {
        Look.Light = Widgets.WidgetTheme.Light;
        var dots = Look.Dots(a.Value, 8.4, 2.6);
        var value = Look.Row(new Viewbox { Child = dots, StretchDirection = StretchDirection.DownOnly, MaxWidth = 470, MaxHeight = 76, HorizontalAlignment = HorizontalAlignment.Left });
        if (a.Unit.Length > 0) value.Children.Add(Look.Words(a.Unit, 24, Look.Dim).Gap(left: 14));
        var hints = Look.Row(Switcher.SwitcherView.Hint("Enter", "copy"));
        if (PartLink.Installed("Calculator")) hints.Children.Add(Switcher.SwitcherView.Hint("Tab", "open Calculator").Gap(left: 22));
        var card = new Border
        {
            CornerRadius = new(24), Padding = new(26, 24, 26, 24),
            Child = new StackPanel { Children = { Look.Mono(a.Asked, 13), value.Gap(top: 18, bottom: 20), hints.Gap(left: -13) } },
        }.Themed(Border.BackgroundProperty, "Shell.Card").Themed(Border.BorderBrushProperty, "Shell.Text");
        AutomationProperties.SetName(card, $"{a.Asked} {a.Value} {a.Unit}");
        return Interactive(card, item);
    }

    private Border AnswerRow(LaunchItem item)
    {
        var value = Look.Words(item.Target, 16, strong: true);
        return Interactive(new Border { CornerRadius = new(14), Padding = new(20, 11, 20, 11), Child = Look.Columns("66 * Auto", Look.Mono(item.Keywords[0]), Look.Words(item.Name, 15, Look.Dim), value) }, item);
    }

    private Border ResultRow(LaunchItem item)
    {
        var where = PanelParts.Mono(Place(item), 11).Gap(left: 14);
        where.MaxWidth = 200;
        return Interactive(new Border
        {
            CornerRadius = new(14), Padding = new(10, 8, 12, 8),
            Child = Look.Columns("Auto * Auto", Picture(item, 24, 32).Gap(right: 13), Marked(item.Name, 14.5), where),
        }, item, () => { _vm.Select(item); PressFirst(); });
    }

    // In a row: a file's folder by name, everything else its kind.
    private string Place(LaunchItem item) =>
        _vm.Windows(item) > 0 ? "Open" : item.Kind == LaunchKind.File && Folder(item) is { } dir && System.IO.Path.GetFileName(dir) is { Length: > 0 } name ? name : KindLabel(item.Kind);

    // Under a name: a file's whole folder, everything else its kind.
    private static string Subtitle(LaunchItem item) => item.Kind == LaunchKind.File && Folder(item) is { } dir ? dir : KindLabel(item.Kind);

    private string About(LaunchItem item) => _vm.Windows(item) switch { 0 => Subtitle(item), 1 => "App, open", var n => $"App, {n} windows open" };

    // A file's size and age, and a picture's own picture, read away from the screen.
    private async Task FillAsync(LaunchItem item, Border face, TextBlock about)
    {
        try
        {
            var (words, picture) = await Task.Run(() => FileFace.Read(item.Target, 64 * 2));
            if (_chosen?.Id != item.Id) return;
            if (words is not null) about.Text = $"{words}   {Subtitle(item)}";
            if (picture is not null) (face.Child, face.Background) = (null, new ImageBrush(picture) { Stretch = Stretch.UniformToFill });
        }
        catch (Exception e) { Log.Error("file details failed", e); }
    }

    private static string? Folder(LaunchItem item)
    {
        try { return System.IO.Path.IsPathRooted(item.Target) && System.IO.Path.GetDirectoryName(item.Target) is { Length: > 0 } dir ? dir : null; }
        catch (ArgumentException) { return null; }
    }
}
