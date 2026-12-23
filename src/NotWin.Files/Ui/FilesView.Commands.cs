using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Files;
using NotWin.Files.Shell;
using NotWin.Native;

namespace NotWin.Files.Ui;

/// <summary>What the buttons, menus and keys do.</summary>
internal sealed partial class FilesView
{
    private static readonly HashSet<string> s_cut = new(StringComparer.OrdinalIgnoreCase);
    private string _typed = "";
    private long _typedAt;

    private List<FileEntry> Chosen => Pane.Selection.Of(Pane.Entries);

    // ---- opening

    public void OpenEntry(FileEntry e)
    {
        if (InBin) { Look_(); return; }
        if (e.IsFolder) { OpenPlace(e.Path); return; }
        if (e.Type == "LNK" && ShellLinkNative.Read(e.Path)?.Target is { Length: > 0 } target && Directory.Exists(target)) { OpenPlace(target); return; }
        OpenFile(e.Path);
    }

    public void OpenFile(string path)
    {
        if (Places.IsPhone(path)) { _ = OpenCopy(path); return; }
        if (!_env.OpenOwn(path) && ShellMenu.Open(path) is { } problem) { Say(problem); return; }
        _env.Save(_env.State with { LastFile = path, LastOpened = _env.Now() });
    }

    // Programs can't open a file on a phone: they get a copy, as from Explorer.
    private async Task OpenCopy(string path)
    {
        if (await Shell.Com.Sta(() => Phones.Entry(path)) is not { } e) { Say("That isn't there any more."); return; }
        var copy = await Work($"Fetching {e.Name}", async job => await Phones.Fetch(e, job) ?? "", true);
        if (copy is null) return;
        if (copy.Length == 0) { Say("The phone didn't hand that file over."); return; }
        if (!_env.OpenOwn(copy) && ShellMenu.Open(copy) is { } problem) Say(problem);
        else Say("This is a copy. To keep changes, save it on this PC.");
    }

    private void OpenPicked()
    {
        var picked = Chosen;
        if (picked.Count == 1) { OpenEntry(picked[0]); return; }
        foreach (var f in picked.Where(e => e.IsFolder).Take(10)) NewTab(f.Path, false);
        foreach (var f in picked.Where(e => !e.IsFolder).Take(15)) OpenFile(f.Path); // as Explorer: never a hundred windows
    }

    private void Look_()
    {
        var picked = Chosen;
        var all = Pane.Entries;
        if (all.Count == 0) return;
        // One selected: the arrows go through the folder. Several: only through them.
        var files = picked.Count > 1 ? picked : [.. all];
        var at = picked.Count == 1 ? FileSelection.IndexOf(files, picked[0].Path) : 0;
        Cover(new QuickLook(this, files, Math.Max(0, at), () => Cover(null)));
    }

    // ---- changing files

    private async Task<T?> Work<T>(string title, Func<FileJob, Task<T>> run, bool queue = false) where T : class?
    {
        var job = new FileJob(title);
        _env.Begin(job);
        if (queue) await _env.Transfers.WaitAsync();
        try { return await run(job); }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException or NotSupportedException or InvalidCastException)
        {
            Log.Error("files: an operation failed", e); // Log leaves the message out: it can hold a name
            Say(Explain(e));
            return null;
        }
        finally
        {
            if (queue) _env.Transfers.Release();
            _env.End(job);
        }
    }

    private static string Explain(Exception e) => (uint)e.HResult switch
    {
        0x80070005 => "You don't have permission to do that.",
        0x80070020 or 0x80070021 => "Another program is using that file.",
        0x80070070 or 0x80070027 => "There isn't enough space.",
        0x80070002 or 0x80070003 => "That isn't there any more.",
        _ => e is InvalidDataException ? "That ZIP is damaged." : "Windows couldn't finish that.",
    };

    private static string Items(int n) => n == 1 ? "1 item" : n + " items";

    private void Copy(bool cut)
    {
        var paths = Chosen.Select(e => e.Path).ToList();
        if (paths.Count == 0 || InBin) return;
        if (!FileClipboard.Put(paths, cut)) { Say("Another program is using the clipboard. Try again."); return; }
        s_cut.Clear();
        if (cut) s_cut.UnionWith(paths);
        Pane.Repaint();
        Say($"{Items(paths.Count)} {(cut ? "ready to move" : "copied")}");
    }

    private async Task Paste()
    {
        if (Here is not { } folder || FileClipboard.Take() is not var (paths, cut)) return;
        if (cut && paths.All(p => Path.GetDirectoryName(p) is { } d && Places.Same(d, folder))) { s_cut.Clear(); Pane.Repaint(); return; }
        if (await Bring(paths, folder, cut) && cut) { FileClipboard.Clear(); s_cut.Clear(); Pane.Repaint(); }
    }

    /// <summary>Copies or moves files into a folder, asking first about every name that is taken.</summary>
    public async Task<bool> Bring(IReadOnlyList<string> paths, string folder, bool move)
    {
        if (Places.IsWholePhone(folder)) { Say("Open the phone's storage first."); return false; }
        var phone = Places.IsPhone(folder) || paths.Any(Places.IsPhone);
        DiskLook look;
        List<Clash> clashes;
        try
        {
            look = phone ? await Shell.Com.Sta(() => Phones.LookAt(folder)) : DiskLook.Own;
            if (await On(phone, () => Transfers.Refusal(paths, folder, move, look.IsFolder)) is { } no) { Say(no); return false; }
            clashes = await On(phone, () => Transfers.Clashes(paths, folder, look));
        }
        catch (Exception e) when (phone && Phones.Gone(e)) { Say(Listing.PhoneIsGone); return false; }
        var choices = new Dictionary<string, ClashChoice>();
        for (var i = 0; i < clashes.Count; i++)
        {
            var c = clashes[i];
            var name = Path.GetFileName(c.Target);
            var left = clashes.Count - i - 1;
            var body = c.IsFolder
                ? c.Inside < 0 ? "The two will become one folder, and files in it with the same name will be replaced." : c.Inside == 0 ? "The two will become one folder. No file in it has the same name." : $"The two will become one folder, and {(c.Inside == 1 ? "1 file" : c.Inside + " files")} in it will be replaced."
                : c.SourceIsNewer ? "The one you're bringing is newer. Replacing can't be undone." : "The one already there is newer or just as old. Replacing can't be undone.";
            var (choice, all) = await Question($"“{name}” is already in {TitleOf(folder)}", body, ["Keep both", c.IsFolder ? "Merge" : "Replace", "Skip"], left > 0 ? $"Do this for the other {left} too" : null);
            // "Keep both" comes first: Enter on a question must not be what overwrites a file.
            var how = choice switch { 0 => ClashChoice.KeepBoth, 1 => ClashChoice.Replace, _ => ClashChoice.Skip };
            choices[c.Source] = how;
            if (!all) continue;
            foreach (var rest in clashes.Skip(i + 1)) choices[rest.Source] = how;
            break;
        }
        var plan = await On(phone, () => Transfers.Plan(paths, folder, choices, look));
        if (plan.Count == 0) return false;
        var to = TitleOf(folder);
        var r = await Work($"{(move ? "Moving" : "Copying")} {Items(plan.Count)} to {to}", job => FileOps.Transfer(job, plan, folder, move, Handle), true);
        if (r is null) return false;
        var undo = move ? _env.Undo.Moved("Move", r) : _env.Undo.Made("Copy", r);
        // A phone does not always say what became of each file.
        var done = phone && !r.Stopped ? plan.Count - r.Failed : r.Items.Count;
        if (Places.Same(Current, folder)) Load([.. plan.Select(p => Path.Combine(folder, p.NewName))]); else Load();
        Say(r.Stopped ? $"Stopped. {Items(done)} {(move ? "moved" : "copied")}." : r.Failed > 0 ? $"{Items(r.Failed)} couldn't be {(move ? "moved" : "copied")}." : $"{Items(done)} {(move ? "moved" : "copied")} to {to}", undo);
        return !r.Stopped && r.Failed == 0;
    }

    // Reading a phone wants a thread of the shell's kind.
    private static Task<T> On<T>(bool phone, Func<T> work) => phone ? Shell.Com.Sta(work) : Task.Run(work);

    private static Task<bool> There(string path) => On(Places.IsPhone(path), () => Places.IsPhone(path) ? Phones.Entry(path) is not null : Path.Exists(path));

    private void Rename()
    {
        if (Chosen is not [var e] || InBin || Places.IsPlace(Current) && _query.Length == 0) return;
        Pane.Rename(e, name => _ = RenameTo(e, name));
    }

    private async Task RenameTo(FileEntry e, string name)
    {
        if (name == e.Name || name.Length == 0) return;
        if (FileNames.Problem(name) is { } no) { Say(no); return; }
        var target = Path.Combine(Path.GetDirectoryName(e.Path)!, name);
        if (await There(target) && !string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) { Say("That name is taken here."); return; }
        var r = await Work("", _ => FileOps.Rename(e.Path, name, Handle));
        if (r is null) return;
        _env.Undo.Moved("Rename", r);
        if (_query.Length == 0) { Load([target]); return; }
        if (FileSelection.IndexOf(_all, e.Path) is >= 0 and var i && Listing.One(target) is { } now) { _all[i] = now; Arrange(); Pane.Select([target]); }
    }

    private async Task New(bool isFolder)
    {
        if (Here is not { } folder) return;
        var phone = Places.IsPhone(folder);
        var name = await On(phone, () => FileNames.Free(isFolder ? "New folder" : "New text.txt", isFolder, n => phone ? Phones.Entry(Path.Combine(folder, n)) is not null : Path.Exists(Path.Combine(folder, n))));
        var r = await Work("", _ => FileOps.Create(folder, name, isFolder, Handle));
        if (phone && r is { Failed: 0 }) { Load([Path.Combine(folder, name)]); return; }
        if (r is not { Items: [var (_, made)] }) return;
        _env.Undo.Made(isFolder ? "New folder" : "New file", r);
        if (!Places.Same(Current, folder) || Listing.One(made) is not { } e) return;
        _load++; // a read already under way knows nothing of it yet
        if (FileSelection.IndexOf(_all, made) < 0) _all.Add(e);
        Notice(null);
        Arrange();
        Pane.Select([made]);
        if (Pane.Entries.FirstOrDefault(x => string.Equals(x.Path, made, StringComparison.OrdinalIgnoreCase)) is { } shown) Pane.Rename(shown, n => _ = RenameTo(shown, n));
    }

    /// <summary>To the bin, or gone for good after a question. True when it was done.</summary>
    public async Task<bool> Delete(IReadOnlyList<FileEntry> files, bool forGood)
    {
        if (files.Count == 0) return false;
        var phone = files[0].OnPhone;
        forGood |= InBin || phone; // a phone has no bin
        if (forGood)
        {
            var before = _over.HasItems() ? _over.Children[0] : null; // Quick look asks too
            var (choice, _) = await Question(files.Count == 1 ? $"Delete “{files[0].Name}” for good?" : $"Delete {Items(files.Count)} for good?", phone ? "A phone has no Recycle Bin: it can't be undone." : "It won't be in the Recycle Bin, and it can't be undone.", ["Delete", "Cancel"], danger: true);
            if (before is not null) Cover(before);
            if (choice != 0) return false;
        }
        var paths = files.Select(f => f.Path).ToList();
        var r = await Work($"Deleting {Items(files.Count)}", job => forGood ? FileOps.DeleteForGood(job, paths, Handle) : FileOps.Recycle(job, paths, Handle));
        if (r is null) return false;
        if (forGood) { if (!phone) foreach (var p in paths) RecycleBin.Forget(p); }
        else _env.Undo.Moved("Delete", r);
        if (phone) await Shell.Com.Sta(() => { try { Phones.LookAt(Path.GetDirectoryName(paths[0])!); } catch (Exception e) when (Phones.Gone(e)) { } return true; });
        var gone = (await On(phone, () => paths.Where(p => phone ? Phones.Entry(p) is null : !Path.Exists(p)).ToList())).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (_query.Length > 0) { _all.RemoveAll(e => gone.Contains(e.Path)); Arrange(); Notice(null); PaintDock(); PaintPreview(); }
        else Load();
        if (r.Failed > 0 || gone.Count < paths.Count) Say($"{Items(paths.Count - gone.Count)} couldn't be deleted.");
        else Say(forGood || r.Replaced ? $"{Items(gone.Count)} deleted for good" : $"{Items(gone.Count)} moved to the Recycle Bin", !forGood && !r.Replaced);
        return gone.Count == paths.Count;
    }

    private async Task Restore(IReadOnlyList<FileEntry> files)
    {
        var r = await Work($"Restoring {Items(files.Count)}", job => FileOps.PutBack(job, [.. files.Where(f => f.From is not null).Select(f => (f.Path, Path.Combine(f.From!, f.Name)))], Handle));
        if (r is null) return;
        Load();
        Say(r.Failed > 0 || r.Stopped ? "Not everything could be restored." : $"{Items(r.Items.Count)} back where {(r.Items.Count == 1 ? "it was" : "they were")}");
    }

    private async Task EmptyBin()
    {
        var count = _env.BinCount();
        if (count == 0) { Say("The Recycle Bin is empty already."); return; }
        var (choice, _) = await Question("Empty the Recycle Bin?", $"{Items(count)} will be gone for good. This can't be undone.", ["Empty the bin", "Cancel"], danger: true);
        if (choice != 0) return;
        await Work("Emptying the Recycle Bin", async _ => { await Shell.Com.Sta(() => { RecycleBin.Empty(Handle); return true; }); return ""; });
        Load();
    }

    private async Task Undo()
    {
        Forget();
        if (!_env.Undo.Any) { Say("Nothing to undo."); return; }
        var what = _env.Undo.Next;
        var r = await Work("Undoing", async _ => await _env.Undo.Undo(Handle) ?? new OpResult([], 0, false, true));
        if (r is null) return;
        Load();
        Say(r.Items.Count == 0 || r.Failed > 0 ? $"{what} couldn't be undone." : $"{what} undone");
    }

    private async Task Zip(IReadOnlyList<FileEntry> files)
    {
        if (Path.GetDirectoryName(files[0].Path) is not { } folder) return;
        var name = FileNames.Free((files.Count == 1 ? files[0].Title : Places.Title(folder)) + ".zip", false, n => Path.Exists(Path.Combine(folder, n)));
        var r = await Work($"Compressing {Items(files.Count)}", job => FileOps.Zip(job, [.. files.Select(f => f.Path)], Path.Combine(folder, name)), true);
        if (r is null) return;
        if (_query.Length == 0) Load([r]);
        Say("Compressed to " + name);
    }

    private async Task Unzip(FileEntry zip)
    {
        if (Path.GetDirectoryName(zip.Path) is not { } folder) return;
        var name = FileNames.Free(zip.Title, true, n => Path.Exists(Path.Combine(folder, n)));
        var r = await Work($"Unpacking {zip.Name}", job => FileOps.Unzip(job, zip.Path, Path.Combine(folder, name)), true);
        if (r is null) return;
        if (_query.Length == 0) Load([r]);
        Say("Unpacked to " + name);
    }

    public void Share(IReadOnlyList<FileEntry> files)
    {
        if (Handle == 0) return;
        if (files[0].OnPhone) { Say("Copy it to this PC first, then share it."); return; }
        try { ShellMenu.Share(Handle, [.. files.Select(f => f.Path)], files.Count == 1 ? files[0].Name : Items(files.Count)); }
        catch (COMException e) { Log.Error("files: share failed", e); Say("Windows' share window didn't open."); }
    }

    public void ToShelf(IReadOnlyList<FileEntry> files)
    {
        if (files[0].OnPhone) { Say("Copy it to this PC first."); return; }
        var n = _env.ToShelf(files.Select(f => f.Path));
        Say(n == 0 ? "Already on the Shelf, or the Shelf is full." : $"{Items(n)} on the notch Shelf");
    }

    public void Properties(IReadOnlyList<FileEntry> files)
    {
        if (!ShellMenu.Properties(Handle, [.. files.Select(f => f.Path)])) Say("Windows couldn't show the properties.");
    }

    private void Pin(string folder, bool on) =>
        _env.Save(_env.State with { Pinned = on ? [.. _env.State.Pinned, folder] : [.. _env.State.Pinned.Where(p => !Places.Same(p, folder))] });

    private bool Pinned(string folder) => _env.State.Pinned.Any(p => Places.Same(p, folder));

    // ---- menus

    private void FileMenu(Point at)
    {
        var picked = Chosen;
        var screen = Handle == 0 ? default : PointToScreen(at);
        if (Current == Places.Network && picked.Count == 0) return;
        var phone = Places.IsPhone(Current);
        if (picked.Count == 0) { FolderMenu(at, screen); return; }
        if (InBin)
        {
            Menu([new("undo", "Restore", () => _ = Restore(picked)), new("eye", "Quick look", Look_, "Space"), MenuRow.Line, new("bin", "Delete for good", () => _ = Delete(picked, true), "Del", Danger: true)], at);
            return;
        }
        var one = picked.Count == 1 ? picked[0] : null;
        var rows = new List<MenuRow> { new("open", "Open", OpenPicked, "Enter") };
        if (one is { IsFolder: true }) rows.Add(new("tab", "Open in new tab", () => NewTab(one.Path)));
        if (one is { IsFolder: false } && !phone) rows.Add(new("pic", "Open with", () => ShellMenu.OpenWith(Handle, one.Path)));
        rows.Add(new("eye", "Quick look", Look_, "Space"));
        if (_query.Length > 0 && one is not null) rows.Add(new("folder", "Show in its folder", () => Reveal(one.Path)));
        if (phone && Here is not null) rows.AddRange([MenuRow.Line, new("dl", "Copy to Downloads", () => _ = Bring([.. picked.Select(p => p.Path)], _env.Downloads, false)), new("copy", "Copy", () => Copy(false), "Ctrl C")]);
        if (Current != Places.Network && !phone)
        {
            rows.AddRange([MenuRow.Line, new("shelf", "Send to notch Shelf", () => ToShelf(picked))]);
            if (one is { IsFolder: true }) rows.Add(Pinned(one.Path) ? new("star", "Unpin from sidebar", () => Pin(one.Path, false)) : new("star", "Pin to sidebar", () => Pin(one.Path, true)));
            if (one is { Type: "ZIP" }) rows.Add(new("zip", "Unpack here", () => _ = Unzip(one)));
            rows.Add(new("zip", "Compress to ZIP", () => _ = Zip(picked)));
            if (one is { IsFolder: true }) rows.Add(new("term", "Open in Terminal", () => ShellMenu.Terminal(one.Path)));
        }
        if (!phone) rows.Add(new("copy", "Copy as path", () => CopyPath(picked), "Ctrl Shift C"));
        rows.AddRange([MenuRow.Line, new("info", "Properties", () => Properties(picked), "Alt Enter"),
            new("more", "More options", () => Windows_([.. picked.Select(p => p.Path)], null, screen))]);
        Menu(rows, at);
    }

    private void FolderMenu(Point at, Point screen)
    {
        if (InBin) { Menu([new("bin", "Empty the bin", _all.Count > 0 ? () => _ = EmptyBin() : null, Danger: true), new("sort", "Refresh", () => Load(), "F5")], at); return; }
        var here = Here;
        var disk = Places.IsPhone(Current) ? null : here;
        Action? If(Action a) => here is null ? null : a;
        Action? OnDisk(Action a) => disk is null ? null : a;
        Menu(
        [
            new("folder", "New folder", If(() => _ = New(true)), "Ctrl Shift N"), new("doc", "New text file", OnDisk(() => _ = New(false))),
            new("paste", "Paste", here is not null && FileClipboard.Has ? () => _ = Paste() : null, "Ctrl V"),
            new("undo", _env.Undo.Next is { } n ? "Undo " + n.ToLowerInvariant() : "Undo", _env.Undo.Any ? () => _ = Undo() : null, "Ctrl Z"), MenuRow.Line,
            new("check", "Select all", _all.Count > 0 ? Pane.SelectAll : null, "Ctrl A"), new("sort", "Sort and view", () => SortMenu(at)), MenuRow.Line,
            new("star", here is not null && Pinned(here) ? "Unpin from sidebar" : "Pin to sidebar", OnDisk(() => Pin(here!, !Pinned(here!)))),
            new("term", "Open in Terminal", OnDisk(() => ShellMenu.Terminal(here!))), new("info", "Properties", If(() => ShellMenu.Properties(Handle, [here!]))),
            new("more", "More options", If(() => Windows_([], here, screen))),
        ], at);
    }

    // Once our own menu is gone from the screen.
    private void Windows_(IReadOnlyList<string> paths, string? folder, Point screen) =>
        Dispatcher.BeginInvoke(() => { if (Host is not null) ShellMenu.Show(Host, paths, folder, screen); }, System.Windows.Threading.DispatcherPriority.Background);

    private void SortMenu(Point at)
    {
        MenuRow By(string text, FileSort s, bool down) => new("sort", text, () => KeepLook(_look with { Sort = s, Descending = _look.Sort == s ? !_look.Descending : down }), _look.Sort == s ? _look.Descending ? "Down" : "Up" : "", false);
        var st = _env.State;
        Menu(
        [
            By("Name", FileSort.Name, false), By("Date", FileSort.Date, true), By("Type", FileSort.Type, false), By("Size", FileSort.Size, true), MenuRow.Line,
            new("doc", "Show full names", () => { _env.Save(st with { FullNames = !st.FullNames }); Arrange(); }, Ticked: st.FullNames),
            new("eye", "Show hidden files", () => { _env.Save(st with { ShowHidden = !st.ShowHidden }); Load(); }, Ticked: st.ShowHidden),
        ], at);
    }

    public void PlaceMenu(string location, Point at, DriveCard? drive = null)
    {
        var rows = new List<MenuRow> { new("open", "Open", () => OpenPlace(location)), new("tab", "Open in new tab", () => NewTab(location)) };
        if (Places.IsPhone(location)) rows.AddRange([MenuRow.Line, new("info", "Properties", () => ShellMenu.Properties(Handle, [location]))]);
        else if (location == Places.Bin) rows.AddRange([MenuRow.Line, new("bin", "Empty the bin", () => _ = EmptyBin(), Danger: true)]);
        else if (!Places.IsPlace(location))
        {
            var screen = Handle == 0 ? default : PointToScreen(at);
            var own = _env.Folders.Any(f => Places.Same(f.Path, location));
            rows.Add(MenuRow.Line);
            if (drive is { Kind: DriveKind.Removable }) rows.Add(new("eject", "Eject", () => Eject(drive)));
            if (!own) rows.Add(Pinned(location) ? new("star", "Unpin from sidebar", () => Pin(location, false)) : new("star", "Pin to sidebar", () => Pin(location, true)));
            rows.AddRange([new("term", "Open in Terminal", () => ShellMenu.Terminal(location)), new("info", "Properties", () => ShellMenu.Properties(Handle, [location])), new("more", "More options", () => Windows_([location], null, screen))]);
        }
        Menu(rows, at);
    }

    private void CopyPath(IReadOnlyList<FileEntry> files)
    {
        if (files[0].OnPhone) return; // it has none
        try { Clipboard.SetText(string.Join(Environment.NewLine, files.Select(f => $"\"{f.Path}\""))); Say("Path copied"); }
        catch (COMException) { Say("Another program is using the clipboard. Try again."); }
    }

    // ---- keys

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled || _over.HasItems()) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        e.Handled = Window_(key, mods) || Keyboard.FocusedElement is not (TextBox or Chip { IsKeyboardFocused: true } and { } ) && Files_(key, mods)
            || Keyboard.FocusedElement is Chip && key is not (Key.Enter or Key.Space or Key.Tab) && Files_(key, mods);
    }

    /// <summary>Keys that work everywhere in the window.</summary>
    private bool Window_(Key key, ModifierKeys mods)
    {
        switch (key, mods)
        {
            case (Key.T, ModifierKeys.Control): NewTab(Places.Home); return true;
            case (Key.W, ModifierKeys.Control): CloseTab(_tab); return true;
            case (Key.N, ModifierKeys.Control): Host?.Another(Current); return true;
            case (Key.Tab, ModifierKeys.Control): ShowTab((_tab + 1) % _tabs.Count); return true;
            case (Key.Tab, ModifierKeys.Control | ModifierKeys.Shift): ShowTab((_tab + _tabs.Count - 1) % _tabs.Count); return true;
            case (Key.L, ModifierKeys.Control) or (Key.D, ModifierKeys.Alt) or (Key.F4, ModifierKeys.None): TypeAddress(); return true;
            case (Key.F or Key.E, ModifierKeys.Control) or (Key.F3, ModifierKeys.None): _search?.Focus(); _search?.SelectAll(); return true;
            case (Key.F5, ModifierKeys.None) or (Key.R, ModifierKeys.Control): if (_query.Length == 0) Load(); return true;
            case (Key.Left, ModifierKeys.Alt) or (Key.BrowserBack, _): Back(); return true;
            case (Key.Right, ModifierKeys.Alt) or (Key.BrowserForward, _): Forward(); return true;
            case (Key.Up, ModifierKeys.Alt): Up(); return true;
            case (Key.D1, ModifierKeys.Control): SetView(FileView.List); return true;
            case (Key.D2, ModifierKeys.Control): SetView(FileView.Gallery); return true;
            case (Key.P, ModifierKeys.Control): TogglePreview(); return true;
            default: return false;
        }
    }

    private bool Files_(Key key, ModifierKeys mods)
    {
        var shift = mods.HasFlag(ModifierKeys.Shift);
        if (key == Key.Z && mods == ModifierKeys.Control) { _ = Undo(); return true; }
        if (Current == Places.Home && _query.Length == 0) return false;
        var picked = Chosen;
        switch (key, mods)
        {
            case (Key.A, ModifierKeys.Control): Pane.SelectAll(); return true;
            case (Key.C, ModifierKeys.Control): Copy(false); return true;
            case (Key.X, ModifierKeys.Control): Copy(true); return true;
            case (Key.V, ModifierKeys.Control): _ = Paste(); return true;
            case (Key.C, ModifierKeys.Control | ModifierKeys.Shift): if (picked.Count > 0) CopyPath(picked); return true;
            case (Key.N, ModifierKeys.Control | ModifierKeys.Shift): _ = New(true); return true;
            case (Key.F2, ModifierKeys.None): Rename(); return true;
            case (Key.Delete, ModifierKeys.None or ModifierKeys.Shift): if (Current != Places.Network) _ = Delete(picked, shift); return true;
            case (Key.Enter, ModifierKeys.None): if (picked.Count > 0) OpenPicked(); return true;
            case (Key.Enter, ModifierKeys.Alt): if (picked.Count > 0) Properties(picked); else if (Here is { } h) ShellMenu.Properties(Handle, [h]); return true;
            case (Key.Space, ModifierKeys.None): if (_typed.Length > 0 && Environment.TickCount64 - _typedAt < 900) return false; Look_(); return true;
            case (Key.Back, ModifierKeys.None): Back(); return true;
            case (Key.Apps, _) or (Key.F10, ModifierKeys.Shift): FileMenu(Pane.TranslatePoint(Pane.MenuPoint(), this)); return true;
            case (Key.Escape, ModifierKeys.None):
                if (picked.Count > 0) Pane.SelectNone();
                else if (_query.Length > 0) { EndSearch(); Load(); }
                else if (s_cut.Count > 0) { s_cut.Clear(); FileClipboard.Clear(); Pane.Repaint(); }
                return true;
            case (Key.Left, ModifierKeys.None or ModifierKeys.Shift): Pane.Go(Step.Left, shift); return true;
            case (Key.Right, ModifierKeys.None or ModifierKeys.Shift): Pane.Go(Step.Right, shift); return true;
            case (Key.Up, ModifierKeys.None or ModifierKeys.Shift): Pane.Go(Step.Up, shift); return true;
            case (Key.Down, ModifierKeys.None or ModifierKeys.Shift): Pane.Go(Step.Down, shift); return true;
            case (Key.Home, ModifierKeys.None or ModifierKeys.Shift): Pane.Go(0, shift); return true;
            case (Key.End, ModifierKeys.None or ModifierKeys.Shift): Pane.Go(int.MaxValue, shift); return true;
            case (Key.PageUp or Key.PageDown, ModifierKeys.None or ModifierKeys.Shift): Pane.Page(key == Key.PageDown, shift); return true;
            default: return false;
        }
    }

    protected override void OnPreviewTextInput(TextCompositionEventArgs e)
    {
        base.OnPreviewTextInput(e);
        if (_over.HasItems() || Keyboard.FocusedElement is TextBox || e.Text.Length == 0 || char.IsControl(e.Text[0]) || Pane.Entries.Count == 0) return;
        var now = Environment.TickCount64;
        // The same letter again goes to the next name; other letters soon after spell one out.
        _typed = now - _typedAt < 900 && _typed != e.Text ? _typed + e.Text : e.Text;
        _typedAt = now;
        Pane.Type(_typed);
        e.Handled = true;
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseDown(e);
        if (_over.HasItems()) return;
        if (e.ChangedButton == MouseButton.XButton1) { Back(); e.Handled = true; }
        else if (e.ChangedButton == MouseButton.XButton2) { Forward(); e.Handled = true; }
    }

    /// <summary>The window is about to close. False while files are still on their way and the user wants to wait.</summary>
    public async Task<bool> MayClose()
    {
        var job = _env.Jobs.FirstOrDefault(j => j.Title.Length > 0);
        if (job is null) return true;
        var (choice, _) = await Question("Files are still on their way", "Closing stops it. What is done stays done.", ["Keep going", "Stop and close"]);
        if (choice == 0) return _env.Jobs.Count == 0;
        foreach (var j in _env.Jobs) j.Cancel();
        return true;
    }
}
