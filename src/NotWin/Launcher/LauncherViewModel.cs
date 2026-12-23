using System.ComponentModel;
using System.Runtime.CompilerServices;
using NotWin.Core.Launcher;

namespace NotWin.Launcher;

public enum LauncherView { Home, Results, AllApps }

/// <summary>Where the launcher's lists come from (the app wires these to <see cref="AppIndex"/> and <see cref="FileSearchService"/>).</summary>
public sealed record LauncherSources(
    Func<IReadOnlyList<LaunchItem>> Searchable,
    Func<IReadOnlyList<LaunchItem>> MostUsed,
    Func<IReadOnlyList<LaunchItem>> AllApps,
    Func<IReadOnlyDictionary<string, LaunchUsage>> Usage,
    Func<string, CancellationToken, Task<IReadOnlyList<LaunchItem>>> FileSearch,
    Func<IReadOnlyList<LaunchItem>> Pinned,
    Func<string, bool> IsPinned,
    Func<string, bool> IsPinnedToTaskbar = null!,
    Func<Task<IReadOnlyList<LaunchItem>>>? Recent = null,
    Func<string, int>? Windows = null);

/// <summary>
/// The launcher's state. Apps and settings rank synchronously on every keystroke; file rows arrive later
/// (debounced, cancelled on the next keystroke) and are dropped if the query changed meanwhile. File rows are
/// last in the ranking, so they never push apps or settings around; the selection stays on the same item.
/// </summary>
public sealed class LauncherViewModel : INotifyPropertyChanged
{
    private readonly LauncherSources _src;
    private readonly TimeSpan _fileDebounce;
    private string _query = "";
    private LauncherView _view = LauncherView.Home;
    private IReadOnlyList<LaunchItem> _results = [];
    private IReadOnlyList<LaunchItem> _mostUsed = [];
    private IReadOnlyList<LaunchItem> _pinned = [];
    private IReadOnlyList<LaunchItem> _allApps = [];
    private IReadOnlyList<LaunchItem> _files = [];
    private IReadOnlyList<LaunchItem> _recent = [];
    private bool _homeIsSearch; // Start home shows (and selects within) Pinned, then Recent; Search home shows MostUsed
    private int _selected = -1;
    private int _version;
    private bool _pointerMoved;
    private CancellationTokenSource? _fileCts;

    public LauncherViewModel(LauncherSources sources, TimeSpan fileDebounce)
    {
        _src = sources;
        _fileDebounce = fileDebounce;
        _mostUsed = sources.MostUsed();
        _pinned = sources.Pinned();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised by <see cref="ActivateSelected"/> (Enter) or a click on an item.</summary>
    public event Action<LaunchItem>? LaunchRequested;

    /// <summary>The latest file search (completes after its results were merged or dropped). For tests and diagnostics.</summary>
    public Task PendingFileSearch { get; private set; } = Task.CompletedTask;

    public string Query
    {
        get => _query;
        set
        {
            value ??= "";
            if (_query == value) return;
            _query = value;
            OnChanged();
            OnQueryChanged();
        }
    }

    public LauncherView View { get => _view; private set => Set(ref _view, value); }
    public IReadOnlyList<LaunchItem> Results { get => _results; private set => Set(ref _results, value); }
    public IReadOnlyList<LaunchItem> MostUsed { get => _mostUsed; private set => Set(ref _mostUsed, value); }
    public IReadOnlyList<LaunchItem> Pinned { get => _pinned; private set => Set(ref _pinned, value); }
    /// <summary>The files and folders opened last (Start, under the pins). Kept between openings, so Start does not grow under the pointer.</summary>
    public IReadOnlyList<LaunchItem> Recent { get => _recent; private set => Set(ref _recent, value); }

    /// <summary>Reads the recent files again. Never throws.</summary>
    public async Task LoadRecentAsync()
    {
        if (_src.Recent is not { } read) return;
        try
        {
            var now = await read();
            if (!now.Select(i => i.Id).SequenceEqual(_recent.Select(i => i.Id), StringComparer.OrdinalIgnoreCase)) Recent = now;
        }
        catch (Exception e) { Log.Error("recent files failed", e); }
    }

    /// <summary>How many windows the app has open.</summary>
    public int Windows(LaunchItem item) => item.Kind == LaunchKind.App ? _src.Windows?.Invoke(item.Id) ?? 0 : 0;

    private SearchScope _scope;

    /// <summary>Only apps, settings or files. Goes back to all when the field is emptied.</summary>
    public SearchScope Scope
    {
        get => _scope;
        set
        {
            if (_scope == value) return;
            _scope = value;
            if (_view == LauncherView.Results) Rerank(keepSelectionId: null);
            OnChanged();
        }
    }

    public const int PinColumns = 6, RecentColumns = 2, SuggestColumns = 3;

    /// <summary>An arrow key on Home, where things stand in rows.</summary>
    public void MoveHome(HomeMove move) => Selected = _homeIsSearch
        ? HomeGrid.Move(_selected, move, _mostUsed.Count, SuggestColumns, _recent.Count, RecentColumns)
        : HomeGrid.Move(_selected, move, _pinned.Count, PinColumns, _recent.Count, RecentColumns);

    public IReadOnlyList<LaunchItem> AllApps { get => _allApps; private set => Set(ref _allApps, value); }

    /// <summary>True when the item is pinned to Start (drives the right-click menu's Pin/Unpin label).</summary>
    public bool IsPinned(LaunchItem item) => _src.IsPinned(item.Id);

    /// <summary>True when the item is pinned to the taskbar/dock (drives the menu's taskbar Pin/Unpin label). The
    /// source is wired to the dock's pin list; null (unwired, e.g. in tests) reads as not pinned.</summary>
    public bool IsPinnedToTaskbar(LaunchItem item) => _src.IsPinnedToTaskbar?.Invoke(item.Id) ?? false;

    /// <summary>Re-reads the pinned apps after a pin/unpin so the Start grid updates without reopening the launcher.</summary>
    public void RefreshPinned() => Pinned = _src.Pinned();

    public int Selected
    {
        get => _selected;
        private set
        {
            if (Set(ref _selected, value)) OnChanged(nameof(SelectedItem));
        }
    }

    /// <summary>The query is a sum or a measure: its answer comes before all results.</summary>
    public Core.Calc.Answer? Answer { get; private set; }

    public LaunchItem? SelectedItem
    {
        get
        {
            var list = CurrentList;
            return _selected >= 0 && _selected < list.Count ? list[_selected] : null;
        }
    }

    // On Home, selection must target whatever the surface actually displays: Pinned on Start, MostUsed on Search.
    // Otherwise ↑↓ and Enter act on an off-screen list (review finding).
    private IReadOnlyList<LaunchItem> CurrentList => _view switch
    {
        LauncherView.Results => _results,
        LauncherView.AllApps => _allApps,
        _ => [.. _homeIsSearch ? _mostUsed : _pinned, .. _recent],
    };

    /// <summary>Tells the model which Home surface is showing, so keyboard/hover selection targets the list the user
    /// sees (Pinned on Start, MostUsed on Search). The window calls this whenever it applies a surface.</summary>
    public void SetHomeSurface(bool isSearch)
    {
        if (_homeIsSearch == isSearch) return;
        _homeIsSearch = isSearch;
        Selected = -1; // the two surfaces have different lists; drop the stale index
    }

    public void MoveSelection(int delta)
    {
        var count = CurrentList.Count;
        if (count == 0) { Selected = -1; return; }
        var start = _selected < 0 ? (delta > 0 ? -1 : 0) : _selected;
        Selected = Math.Clamp(start + delta, 0, count - 1);
    }

    /// <summary>Selects <paramref name="item"/> in the current list.</summary>
    public void Select(LaunchItem item)
    {
        var i = IndexOf(CurrentList, item.Id);
        if (i >= 0) Selected = i;
    }

    /// <summary>
    /// Mouse hover selection: ignored until the pointer has actually moved since the launcher opened, so a cursor
    /// that happens to rest over a tile does not pick an app the user never chose (Enter would launch it).
    /// </summary>
    public void HoverSelect(LaunchItem item)
    {
        if (_pointerMoved) Select(item);
    }

    /// <summary>The mouse moved since the launcher opened (the window reports it).</summary>
    public void PointerMoved() => _pointerMoved = true;

    public void ActivateSelected()
    {
        if (SelectedItem is { } item) LaunchRequested?.Invoke(item);
    }

    public void Activate(LaunchItem item) => LaunchRequested?.Invoke(item);

    public void ShowAllApps()
    {
        AllApps = _src.AllApps().OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
        View = LauncherView.AllApps;
        Selected = -1; // nothing highlighted until ↑/↓ or hover, like Home
    }

    /// <summary>All apps → Home. False when there is nothing to go back from (Esc then closes the launcher).</summary>
    public bool Back()
    {
        if (_view != LauncherView.AllApps) return false;
        AllApps = [];
        View = LauncherView.Home;
        Selected = -1;
        return true;
    }

    /// <summary>Back to a fresh Home (called when the launcher hides or opens).</summary>
    public void Reset()
    {
        CancelFiles();
        _version++;
        _pointerMoved = false;
        _query = "";
        OnChanged(nameof(Query));
        _scope = SearchScope.All;
        _files = [];
        Results = [];
        AllApps = [];
        MostUsed = _src.MostUsed();
        Pinned = _src.Pinned();
        View = LauncherView.Home;
        Selected = -1;
    }

    private void OnQueryChanged()
    {
        CancelFiles();
        var version = ++_version;
        _files = [];
        if (string.IsNullOrWhiteSpace(_query))
        {
            _scope = SearchScope.All;
            Results = [];
            View = LauncherView.Home;
            Selected = -1;
            PendingFileSearch = Task.CompletedTask;
            return;
        }

        Rerank(keepSelectionId: null);
        View = LauncherView.Results;
        var cts = _fileCts = new CancellationTokenSource();
        PendingFileSearch = FetchFilesAsync(_query, version, cts.Token);
    }

    private async Task FetchFilesAsync(string query, int version, CancellationToken ct)
    {
        try
        {
            if (_fileDebounce > TimeSpan.Zero) await Task.Delay(_fileDebounce, ct);
            var files = await _src.FileSearch(query, ct);
            if (version != _version || ct.IsCancellationRequested) return; // stale: the query changed meanwhile
            _files = files;
            Rerank(keepSelectionId: SelectedItem?.Id);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Log.Error("launcher file results failed", e); }
    }

    private void Rerank(string? keepSelectionId)
    {
        var all = _scope == SearchScope.All;
        Answer = all ? Core.Calc.Answer.For(_query) : null;
        var found = SearchRanker.Rank(_query, _src.Searchable().Concat(_files).Where(i => _scope.Has(i.Kind)), _src.Usage());
        if (all && TypedPlace.For(_query, Find) is { } typed) found = [typed, .. found.Where(i => !string.Equals(i.Id, typed.Id, StringComparison.OrdinalIgnoreCase))];
        Results = Answer is not { } a ? found
            : [new("answer:0", a.Value, LaunchKind.Answer, a.Copied, []), .. a.More.Select((m, i) => new LaunchItem("answer:" + (i + 1), m.Asked, LaunchKind.Answer, m.Value, [m.Label])), .. found];
        var i = keepSelectionId is null ? -1 : IndexOf(Results, keepSelectionId);
        Selected = i >= 0 ? i : (Results.Count > 0 ? 0 : -1);
        OnChanged(nameof(SelectedItem));
    }

    private static LaunchKind? Find(string path) => System.IO.Directory.Exists(path) ? LaunchKind.Folder : System.IO.File.Exists(path) ? LaunchKind.File : null;

    private void CancelFiles()
    {
        _fileCts?.Cancel();
        _fileCts?.Dispose();
        _fileCts = null;
    }

    private static int IndexOf(IReadOnlyList<LaunchItem> list, string id)
    {
        for (var i = 0; i < list.Count; i++)
            if (string.Equals(list[i].Id, id, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnChanged(name);
        return true;
    }

    private void OnChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
