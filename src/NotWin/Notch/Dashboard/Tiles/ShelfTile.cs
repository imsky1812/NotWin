using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Path = System.IO.Path;
using NotWin.Core.Notch;
using NotWin.Core.Shelving;
using NotWin.Core.Widgets;
using NotWin.Widgets;

namespace NotWin.Notch.Dashboard.Tiles;

/// <summary>
/// File shelf tile (redesigned 2026-12-23 like the desktop Files widget, spec §6.4): drop files to hold them (references,
/// not copies); click a file to copy it (then Ctrl+V in WhatsApp, a chat or a folder), or drag it out. 1×1 a stack of
/// pages and the count; 2×1 the files' types; 2×2 with their names and sizes, ✕ under the pointer. Empty: a dotted drop
/// area. Saved to shelf.json; missing files are dropped on load. Names never logged.
/// </summary>
public sealed class ShelfTile : ITileView, IFileDropTarget
{
    private readonly ShelfStore _store;
    private ShelfList _shelf;
    private TileSize _size;
    private Border? _tile;
    private Point _down;
    private bool _dragged;

    private static bool IsWithin(DependencyObject? d, DependencyObject ancestor)
    {
        for (; d is not null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (ReferenceEquals(d, ancestor)) return true;
        return false;
    }

    public ShelfTile(ShelfStore store)
    {
        _store = store;
        _shelf = ShelfList.From(store.Load(), p => File.Exists(p) || Directory.Exists(p));
    }

    public TileKind Kind => TileKind.Shelf;

    public FrameworkElement Build(TileSize size)
    {
        _size = size;
        // Drops arrive through the notch window (WM_DROPFILES, see FileDropNative), not WPF drag-and-drop: OLE drops
        // from Explorer cannot reach this High-integrity process.
        _tile = DashChrome.Card(Draw());
        return _tile;
    }

    private void Fill()
    {
        if (_tile is not null) _tile.Child = Draw();
    }

    private Face Draw()
    {
        var f = Face.Tile(_size);
        var paths = _shelf.Paths;
        var count = Math.Min(paths.Count, 99).ToString(CultureInfo.InvariantCulture);
        if (_size == TileSize.One)
        {
            if (paths.Count == 0) f.Icon("shelf", 27, 17, 30, DashChrome.Dim);
            else
            {
                if (paths.Count > 2) f.Sheet(34, 10, 27, 34, DashChrome.CardFill, DashChrome.Unlit);
                if (paths.Count > 1) f.Sheet(28, 13.5, 27, 34, DashChrome.CardFill, DashChrome.Dim);
                f.Sheet(21, 17, 27, 34, DashChrome.CardFill, DashChrome.Text);
                Describe(paths[0], f.Text(FileFace.Tag(paths[0]), 34.5, 39, 8, FontWeights.SemiBold, DashChrome.Dark, At.Middle, font: DashChrome.Mono), null);
            }
            f.Label("Shelf", 12, 71, size: 9.5);
            f.Label(count, 72, 71, DashChrome.Text, At.End, 9.5);
            return f;
        }
        if (paths.Count == 0)
        {
            if (_size == TileSize.Wide)
            {
                f.Track(8, 8, 162, 68, 14, 64, 2.2);
                f.Icon("down", 22, 30, 24);
                f.Text("Drop files here", 56, 40, 13, FontWeights.Medium);
                f.Label("Click = copy", 56, 55, size: 9);
            }
            else
            {
                f.Track(12, 12, 154, 154, 14, 72, 2.4);
                f.Icon("down", 77, 56, 24);
                f.Text("Drop files here", 89, 103, 13, FontWeights.Medium, at: At.Middle);
                f.Label("Click = copy", 89, 120, null, At.Middle, 9);
            }
            return f;
        }
        var big = _size == TileSize.Big;
        f.Text("Shelf", 14, big ? 29 : 27, big ? 15 : 14, FontWeights.Medium);
        f.Dots(count, 164, big ? 15 : 14, 2.2, 0.8, at: At.End);
        // More files than fit are a scroll away; the count says how many there are.
        System.Windows.Controls.Panel files = big ? new StackPanel() : new WrapPanel();
        for (var i = 0; i < paths.Count; i++) files.Children.Add(Chip(i, paths[i], big));
        f.Put(new ScrollViewer
        {
            Width = big ? 150 : 158, Height = big ? 127 : 40, Content = files, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
        }, 14, big ? 43 : 38);
        return f;
    }

    // Off the UI thread: a path on a sleeping drive or an unreachable share can take seconds to answer.
    private static void Describe(string path, TextBlock tag, TextBlock? size)
    {
        _ = Task.Run(() =>
        {
            try
            {
                if (Directory.Exists(path)) { Set(tag, "DIR"); Set(size, "FOLDER"); }
                else if (new FileInfo(path) is { Exists: true } file) Set(size, FileFace.Size(file.Length));
                else Set(size, "NOT FOUND");
            }
            catch (Exception e) { Log.Info($"shelf file details failed: {e.GetType().Name}"); } // never a path in the log
        });
        static void Set(TextBlock? t, string text) => t?.Dispatcher.BeginInvoke(() => t.Text = text);
    }

    // One file: its type in a chip (the first one filled), and in the 2×2 its name and size; ✕ under the pointer.
    private FrameworkElement Chip(int index, string path, bool big)
    {
        var chip = Face.Strip(big ? 150 : 39, big ? 43 : 42).Clickable();
        chip.ToolTip = Path.GetFileName(path.TrimEnd('\\'));
        chip.Box(0, 0, 32, 32, 9, index == 0 ? DashChrome.Text : DashChrome.Disc);
        var tag = chip.Text(FileFace.Tag(path), 16, 19, 8.5, FontWeights.Medium, index == 0 ? DashChrome.Dark : null, At.Middle, font: DashChrome.Mono);
        var name = big ? chip.Text(FileFace.Name(path), 41, 14, 12.5, FontWeights.Medium, max: 94) : tag;
        Describe(path, tag, big ? chip.Label("", 41, 27, size: 9) : null);
        var x = new Border
        {
            Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = DashChrome.Red, Visibility = Visibility.Hidden, Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "✕", FontSize = 8, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        chip.Put(x, big ? 134 : 20, big ? 8 : 0);
        x.MouseLeftButtonUp += (_, e) => { e.Handled = true; Reload(); _shelf.Remove(_shelf.Paths.ToList().IndexOf(path)); Save(); };
        chip.MouseEnter += (_, _) => x.Visibility = Visibility.Visible;
        chip.MouseLeave += (_, _) => x.Visibility = Visibility.Hidden;
        var pressedHere = false;
        long token = 0;
        chip.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _down = e.GetPosition(chip);
            _dragged = false;
            pressedHere = true;
            token = 0;
            if (IsWithin(e.OriginalSource as DependencyObject, x)) return; // ✕ removes, never drags
            // The helper starts now, on the press, and waits for this press's token: by the time the press becomes a
            // drag it is ready (a quick flick no longer ends before it starts). A click lets it go without doing anything.
            token = ShelfDragHandoff.Prestart([path], chip);
        };
        chip.MouseLeave += (_, e) => { if (e.LeftButton != MouseButtonState.Pressed) pressedHere = false; };
        // A click (no drag) copies the file itself: Ctrl+V then pastes it into WhatsApp, a chat, a mail or a folder.
        chip.MouseLeftButtonUp += (_, e) =>
        {
            var wasHere = pressedHere;
            pressedHere = false;
            if (_dragged || !wasHere) return;
            e.Handled = true;
            if (!ShelfClipboard.Copy([path])) return;
            var was = name.Text;
            if (was is "Copied ✓" or "✓") return; // clicked again before the first one faded
            name.Text = big ? "Copied ✓" : "✓";
            var back = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) };
            back.Tick += (_, _) => { back.Stop(); name.Text = was; };
            back.Start();
        };
        chip.MouseMove += (_, e) =>
        {
            if (_dragged || e.LeftButton != MouseButtonState.Pressed) return; // one drag per press
            if (!pressedHere) return; // a press that began somewhere else, never a drag of this chip
            var d = e.GetPosition(chip) - _down;
            if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _dragged = true;
            // The shell runs raised and Windows refuses its drags into normal apps, so a helper at normal level takes
            // the drag over (drops into WhatsApp, browser upload boxes, Explorer). Only without it (dev build): in-process.
            if (token != 0) { ShelfDragHandoff.Go(chip, token); return; }
            if (ShelfDragHandoff.Start([path], chip)) return;
            // Drag the reference out (Explorer copies on drop); the shelf keeps holding it.
            var data = new DataObject(DataFormats.FileDrop, new[] { path });
            DragDrop.DoDragDrop(chip, data, DragDropEffects.Copy | DragDropEffects.Link);
        };
        return chip;
    }

    public void AddFiles(IEnumerable<string> paths)
    {
        Reload();
        var added = paths.Count(_shelf.Add);
        if (added > 0) Save();
        Log.Info($"shelf: {added} added, {_shelf.Paths.Count} held");
    }

    private void Save()
    {
        try { _store.Save(_shelf.Paths); }
        catch (Exception e) { Log.Error($"saving the shelf failed (count={_shelf.Paths.Count})", e); }
        Fill();
    }

    // NotWin Files puts things on the Shelf too. What was held already isn't looked up again: its drive may be asleep.
    private void Reload()
    {
        var held = _shelf.Paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        _shelf = ShelfList.From(_store.Load(), p => held.Contains(p) || File.Exists(p) || Directory.Exists(p));
    }

    public void Opened() { Reload(); Fill(); }
    public void Closed() { }
    public void Dispose() { }
}

/// <summary>
/// Puts shelf files on the clipboard as files (user, 2026-11-20: paste into WhatsApp and the like), marked as a copy
/// so a paste in a folder never moves the original. Names are never logged.
/// </summary>
public static class ShelfClipboard
{
    public static DataObject Data(IReadOnlyList<string> paths)
    {
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, paths.ToArray());
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(1))); // DROPEFFECT_COPY
        return data;
    }

    /// <summary>Copies; false (logged without names) when the clipboard is busy.</summary>
    public static bool Copy(IReadOnlyList<string> paths)
    {
        try
        {
            Clipboard.SetDataObject(Data(paths), copy: true);
            Log.Info($"shelf: {paths.Count} copied to the clipboard");
            return true;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or System.Runtime.InteropServices.ExternalException)
        {
            Log.Error("shelf: copying to the clipboard failed", e);
            return false;
        }
    }
}

/// <summary>
/// Hands a shelf drag to NotWin.DragHelper (user, 2026-11-20): started through Explorer so it runs at normal
/// level, while the button is still down; it then drags the files from the pointer. Names are never logged.
/// </summary>
public static class ShelfDragHandoff
{
    /// <summary>
    /// Plan 8: starts the helper on the press, told to wait on the notch window for this press's token (see
    /// <see cref="Go"/>). The token, or 0 when there is no helper or it did not start (the drag then starts the helper
    /// as before).
    /// </summary>
    public static long Prestart(IReadOnlyList<string> paths, UIElement from, string? helper = null)
    {
        helper ??= DefaultHelper;
        var hwnd = NotchHandle(from);
        if (!File.Exists(helper) || hwnd == 0) return 0;
        var token = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1, int.MaxValue);
        AllowSetForegroundWindow(-1 /* ASFW_ANY */);
        var ok = NotWin.Native.UnelevatedShell.Open(helper, NotWin.Core.DragArgs.CommandLine(paths, hwnd, token),
            Path.GetDirectoryName(helper), (what, e) => Log.Error(what, e));
        return ok ? token : 0;
    }

    /// <summary>
    /// The press became a drag: this press's token goes on the notch (the waiting helper's signal) and the notch lets
    /// clicks through so the helper's re-sent press reaches its grip.
    /// </summary>
    public static void Go(UIElement from, long token)
    {
        from.ReleaseMouseCapture();
        Mouse.Capture(null);
        AllowSetForegroundWindow(-1 /* ASFW_ANY */); // again: moving the mouse since the press may have used it up
        var window = Window.GetWindow(from);
        var hwnd = NotchHandle(from);
        if (hwnd == 0 || window is null) return;
        SetProp(hwnd, NotWin.Core.DragGate.Property, (nint)token);
        HoldClickThrough(window, hwnd, token);
        Log.Info("shelf: drag handed to the waiting helper");
    }

    private static nint NotchHandle(UIElement from) =>
        Window.GetWindow(from) is { } w ? new System.Windows.Interop.WindowInteropHelper(w).Handle : 0;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    public static string DefaultHelper => Path.Combine(AppContext.BaseDirectory, "NotWin.DragHelper.exe");

    /// <summary>True when the helper was started (the shell must not drag itself); false = do the old in-process drag.</summary>
    public static bool Start(IReadOnlyList<string> paths, UIElement from, string? helper = null)
    {
        helper ??= DefaultHelper;
        if (!File.Exists(helper)) return false;
        from.ReleaseMouseCapture();
        Mouse.Capture(null); // the pointer is the helper's now
        // The helper must become the foreground window to take the mouse; let the next process do so.
        AllowSetForegroundWindow(-1 /* ASFW_ANY */);
        var window = Window.GetWindow(from);
        var hwnd = window is null ? 0 : new System.Windows.Interop.WindowInteropHelper(window).Handle;
        var ok = NotWin.Native.UnelevatedShell.Open(helper, NotWin.Core.DragArgs.CommandLine(paths), Path.GetDirectoryName(helper),
            (what, e) => Log.Error(what, e));
        Log.Info($"shelf: drag of {paths.Count} handed to the helper ok={ok}");
        if (ok && hwnd != 0 && window is not null) HoldClickThrough(window, hwnd, 0);
        return ok;
    }

    private const int VkLButton = 0x01, VkRButton = 0x02, SmSwapButton = 23;

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetPropW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool SetProp(nint hwnd, string name, nint data);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetPropW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern nint GetProp(nint hwnd, string name);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "RemovePropW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern nint RemoveProp(nint hwnd, string name);

    // The notch lets clicks through until the drag is over (NotWin.Core.Shelving.DragHandoffHold says why): the
    // helper's grip is under it and must take the re-sent press. The notch's own hold keeps its state's click-through
    // right afterwards; the press's token is taken off the window again.
    private static void HoldClickThrough(Window window, nint hwnd, long token)
    {
        if (window is not NotWin.Notch.NotchWindow notch) return;
        notch.HoldClickThrough(true);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var released = 0;
        var poll = new System.Windows.Threading.DispatcherTimer { Interval = NotWin.Core.Shelving.DragHandoffHold.Poll };
        poll.Tick += (_, _) =>
        {
            released = PrimaryButtonDown() ? 0 : released + 1;
            if (!NotWin.Core.Shelving.DragHandoffHold.ShouldRestore(clock.Elapsed, released)) return;
            poll.Stop();
            if (token != 0 && (long)GetProp(hwnd, NotWin.Core.DragGate.Property) == token) RemoveProp(hwnd, NotWin.Core.DragGate.Property);
            notch.HoldClickThrough(false);
            Log.Info($"shelf: notch hold released after {clock.ElapsedMilliseconds} ms");
        };
        poll.Start();
    }

    private static bool PrimaryButtonDown() =>
        (GetAsyncKeyState(GetSystemMetrics(SmSwapButton) != 0 ? VkRButton : VkLButton) & 0x8000) != 0;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
