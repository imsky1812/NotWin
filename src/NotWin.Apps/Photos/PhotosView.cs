using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NotWin.Core.Files;
using NotWin.Core.Viewer;
using NotWin.Files.Shell;
using NotWin.Native;

namespace NotWin.Apps.Photos;

/// <summary>What the player and the viewer remember.</summary>
internal sealed class PhotosKept
{
    public List<string> Stars { get; set; } = [];
    public double Volume { get; set; } = 0.7;
    public bool Muted { get; set; }
    public bool PlayNext { get; set; } = true;
    public bool Repeat { get; set; }
    public bool Captions { get; set; } = true;
    public double CaptionSize { get; set; } = 26;
    /// <summary>Where a long video was left, in seconds.</summary>
    public Dictionary<string, double> Left { get; set; } = [];
}

/// <summary>Photos and videos (approved mockups 2026-12-23): the picture fills the window. Always dark, whatever the theme. Names and paths are never logged.</summary>
internal sealed class PhotosView : AppView
{
    private readonly ContentControl _page = new() { Focusable = false };
    private readonly Border _said = new() { CornerRadius = new(18), Height = 36, Padding = new(16, 0, 16, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 66, 0, 0), Opacity = 0, IsHitTestVisible = false };
    private Stage? _stage;

    public PhotosKept Kept { get; } = Remembered.Load<PhotosKept>("photos");
    public IReadOnlyList<FileEntry> Files { get; private set; } = [];
    public int At { get; private set; }
    public FileEntry Now => Files[At];
    public Stage? Current => _stage;
    public nint Handle => Host?.Handle ?? 0;

    /// <summary>Asks where to save; tests answer themselves.</summary>
    public Func<string, string?> WhereTo { get; init; } = AskWhere;
    public IReadOnlyList<string> Homes { get; init; } = [Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos)];

    public override string Title => "Photos";
    public override Size Start => new(1300, 820);
    public override Size Least => new(760, 480);
    public override double Caption => 58;

    public PhotosView()
    {
        Background = Look.Of(0xFF070707);
        Children.Add(_page);
        Children.Add(_said);
        PreviewKeyDown += (_, e) => { if (!Busy && e.OriginalSource is not TextBox && Hot(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers)) e.Handled = true; };
        AllowDrop = true;
        Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) Open(files); };
    }

    public override void Open(IReadOnlyList<string> args)
    {
        var files = args.Where(File.Exists).Select(Listing.One).OfType<FileEntry>().Where(Ours).ToList();
        if (files.Count == 1) Show(files[0], Beside(files[0]));
        else if (files.Count > 1) Show(files[0], files);
        else if (_stage is null) Gallery();
    }

    public static bool Ours(FileEntry f) => !f.IsFolder && (ViewerFiles.IsPhoto(f.Path) || ViewerFiles.IsVideo(f.Path));

    // The others of its kind in the same folder, in the order Files shows them.
    private static List<FileEntry> Beside(FileEntry one)
    {
        var video = ViewerFiles.IsVideo(one.Path);
        try
        {
            var all = new DirectoryInfo(Path.GetDirectoryName(one.Path)!).EnumerateFiles().Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && (video ? ViewerFiles.IsVideo(f.Name) : ViewerFiles.IsPhoto(f.Name))).Select(Listing.Entry);
            var list = FileOrder.Sort(all, FileSort.Name, false);
            return list.Any(f => Places.Same(f.Path, one.Path)) ? list : [one, .. list];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return [one]; }
    }

    public void Show(FileEntry one, IReadOnlyList<FileEntry> all)
    {
        Files = all;
        At = Math.Max(0, all.ToList().FindIndex(f => Places.Same(f.Path, one.Path)));
        Turn();
    }

    public void Go(int by)
    {
        if (Files.Count == 0) return;
        To((At + by + Files.Count) % Files.Count);
    }

    public void To(int at)
    {
        if (at < 0 || at >= Files.Count || at == At) return;
        At = at;
        Turn();
    }

    /// <summary>Shows the file that is at hand now.</summary>
    public void Turn()
    {
        while (Files.Count > 0 && !File.Exists(Now.Path)) { Files = [.. Files.Where(f => f != Now)]; At = Math.Clamp(At, 0, Math.Max(0, Files.Count - 1)); }
        if (Files.Count == 0) { Gallery(); return; }
        var video = ViewerFiles.IsVideo(Now.Path);
        if (_stage is PhotoStage p && !video) { p.Show(); return; }
        if (_stage is VideoStage v && video) { v.Show(); return; }
        Use(video ? new VideoStage(this) : new PhotoStage(this));
        if (_stage is PhotoStage np) np.Show(); else ((VideoStage)_stage!).Show();
    }

    /// <summary>The file was changed on the disk: its name, size and time are read again.</summary>
    public void Fresh(string? path = null)
    {
        if (Listing.One(path ?? Now.Path) is not { } f) return;
        Files = [.. Files.Select((x, i) => i == At ? f : x)];
    }

    public void Gallery() => Use(new GalleryStage(this));

    public void Use(Stage s)
    {
        _stage?.Stop();
        if (Host is { } h) { h.Small = false; if (s is GalleryStage or EditStage) h.Whole = false; }
        _stage = s;
        _page.Content = s;
        Keyboard.Focus(this);
    }

    public override void Closed() { _stage?.Stop(); Keep(); }
    public override bool MayClose()
    {
        if (_stage is not EditStage { Changed: true } e) return true;
        _ = e.Leave(() => Host?.CloseNow());
        return false;
    }
    public override void WindowStateChanged() => _stage?.WindowChanged();
    public void Keep() => Remembered.Save("photos", Kept);
    public StackPanel Buttons() => WindowButtons();

    /// <summary>A few words that go away by themselves.</summary>
    public void Say(string text)
    {
        _said.Background = Look.Of(0xF01A1A1A);
        _said.Child = Look.Words(text, 13, Look.White);
        _said.BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames { KeyFrames = { new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(120)), new LinearDoubleKeyFrame(1, TimeSpan.FromMilliseconds(2400)), new LinearDoubleKeyFrame(0, TimeSpan.FromMilliseconds(2700)) } });
    }

    internal bool Hot(Key key, ModifierKeys with)
    {
        if (_stage is null) return false;
        if (_stage.Hot(key, with)) return true;
        if (_stage is GalleryStage or EditStage) { if ((with, key) != (ModifierKeys.Control, Key.O)) return false; }
        switch (with, key)
        {
            case (ModifierKeys.Control, Key.O): Browse(); return true;
            case (ModifierKeys.None, Key.F11): Whole(); return true;
            case (ModifierKeys.None, Key.Escape):
                if (Host is { Whole: true } or { Small: true }) { Host.Whole = false; Host.Small = false; }
                else Gallery();
                return true;
            case (ModifierKeys.None, Key.Delete): _ = Delete(); return true;
            case (ModifierKeys.None, Key.F2): Rename(); return true;
            case (ModifierKeys.Alt, Key.Enter): Properties(); return true;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.C): CopyPath(); return true;
        }
        return false;
    }

    public void Whole() { if (Host is { } h) { h.Small = false; h.Whole = !h.Whole; } }

    // ---- what both kinds can do with their file

    public bool Starred => Kept.Stars.Contains(Now.Path, StringComparer.OrdinalIgnoreCase);
    public void Star()
    {
        if (Starred) Kept.Stars.RemoveAll(s => Places.Same(s, Now.Path)); else Kept.Stars.Add(Now.Path);
        Keep();
    }

    public async Task Delete()
    {
        var gone = Now;
        if (_stage is VideoStage v) v.Release(); // Windows can't delete a file that is playing
        var r = await FileOps.Recycle(new FileJob("Deleting"), [gone.Path], Handle);
        if (File.Exists(gone.Path)) { if (!r.Stopped) Say("Windows couldn't delete it"); Turn(); return; }
        Files = [.. Files.Where(f => f != gone)];
        At = Math.Clamp(At, 0, Math.Max(0, Files.Count - 1));
        Say("In the Recycle Bin");
        Turn();
    }

    public void Rename()
    {
        var file = Now;
        AskText("Rename", "", Path.GetFileNameWithoutExtension(file.Name), "Rename", async text =>
        {
            var name = text.Trim() + Path.GetExtension(file.Name);
            if (name == file.Name) return null;
            if (FileNames.Problem(name) is { } wrong) return wrong;
            var to = Path.Combine(Path.GetDirectoryName(file.Path)!, name);
            if (File.Exists(to) && !Places.Same(to, file.Path)) return "There is one with that name already.";
            if (_stage is VideoStage v) v.Release();
            var was = Kept.Stars.RemoveAll(s => Places.Same(s, file.Path)) > 0;
            await FileOps.Rename(file.Path, name, Handle);
            var done = File.Exists(to);
            if (was) { Kept.Stars.Add(done ? to : file.Path); Keep(); }
            if (done) Fresh(to);
            Turn();
            return done ? null : "Windows couldn't rename it.";
        });
    }

    public void Properties() => ShellMenu.Properties(Handle, [Now.Path]);
    public void OpenWith() => ShellMenu.OpenWith(Handle, Now.Path);
    public void Reveal() => ShellLinkNative.Reveal(Now.Path);
    public void ToShelf() => Say(new NotWin.Files.FilesEnv(Remembered.Folder).ToShelf([Now.Path]) == 0 ? "Already on the Shelf, or the Shelf is full" : "On the notch Shelf");
    public void Share()
    {
        if (Handle == 0) return;
        try { ShellMenu.Share(Handle, [Now.Path], Now.Name); }
        catch (COMException e) { Log.Error("photos: share failed", e); Say("Windows' share window didn't open"); }
    }
    public void CopyPath() => Copy(() => Clipboard.SetText($"\"{Now.Path}\""), "Path copied");
    public void Copy(Action how, string says)
    {
        try { how(); Say(says); }
        catch (Exception e) when (e is COMException or OutOfMemoryException) { Say("Another program holds the clipboard"); }
    }

    public void Browse()
    {
        var kinds = string.Join(";", ViewerFiles.Photos.Concat(ViewerFiles.Videos).Select(x => "*" + x));
        var d = new Microsoft.Win32.OpenFileDialog { Filter = $"Photos and videos|{kinds}|All files|*.*", Multiselect = true };
        if (d.ShowDialog(Host) == true) Open(d.FileNames);
    }

    private static string? AskWhere(string name)
    {
        var d = new Microsoft.Win32.SaveFileDialog { FileName = Path.GetFileName(name), InitialDirectory = Path.GetDirectoryName(name), Filter = "JPG|*.jpg|PNG|*.png|Bitmap|*.bmp|TIFF|*.tif", DefaultExt = Path.GetExtension(name) };
        if (Path.GetExtension(name) == ".mp4") (d.Filter, d.DefaultExt) = ("MP4|*.mp4", ".mp4");
        else d.FilterIndex = Path.GetExtension(name).ToLowerInvariant() switch { ".png" => 2, ".bmp" => 3, ".tif" or ".tiff" => 4, _ => 1 };
        return d.ShowDialog(Application.Current?.MainWindow) == true ? d.FileName : null;
    }

    public static string FreeName(string path, string more, string kind)
    {
        var folder = Path.GetDirectoryName(path)!;
        return Path.Combine(folder, FileNames.Free(Path.GetFileNameWithoutExtension(path) + more + kind, false, n => File.Exists(Path.Combine(folder, n))));
    }

    /// <summary>A new file beside the one at hand: the arrows find it too.</summary>
    public void Added(string path)
    {
        if (Files.Count > 0 && Places.Same(Path.GetDirectoryName(path)!, Path.GetDirectoryName(Now.Path)!) && Files.All(f => !Places.Same(f.Path, path)) && Listing.One(path) is { } f) Files = [.. Files.Take(At + 1), f, .. Files.Skip(At + 1)];
    }

    /// <summary>A free name beside the file, in a kind that can be written.</summary>
    public static string CopyName(string path, string more = "")
    {
        var name = Path.GetFileNameWithoutExtension(path) + more + (PictureFile.CanWrite(path) ? Path.GetExtension(path) : Path.GetExtension(path).ToLowerInvariant() is ".gif" or ".webp" or ".ico" ? ".png" : ".jpg");
        var folder = Path.GetDirectoryName(path)!;
        return Path.Combine(folder, FileNames.Free(name, false, n => File.Exists(Path.Combine(folder, n))));
    }

    /// <summary>One line to type. The answer says what is wrong with it, or null when it is done.</summary>
    public void AskText(string title, string body, string text, string go, Func<string, Task<string?>> answer)
    {
        var field = Look.Field(16);
        (field.Text, field.MaxLength) = (text, 200);
        AutomationProperties.SetName(field, title);
        var wrong = Look.Mono(body, 11, Look.Dim);
        var busy = false;
        async void Go()
        {
            if (busy) return;
            busy = true;
            var said = await answer(field.Text);
            busy = false;
            if (said is null) Over(null); else (wrong.Text, wrong.Foreground) = (said, Look.Danger);
        }
        field.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Go(); } };
        var card = new Border
        {
            Width = 420, CornerRadius = new(28), Background = Look.Float, BorderBrush = Look.Edge, BorderThickness = new(1), Padding = new(26), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Children =
                {
                    Look.Words(title, 21, strong: true), new Border { Height = 46, CornerRadius = new(23), Background = Look.Sheet, Padding = new(18, 0, 18, 0), Margin = new(0, 18, 0, 8), Child = field }, wrong.Gap(18, 0, 0, 12),
                    Look.Row(Look.Pill(null, go, Go, true, 40).Gap(right: 8), Look.Pill(null, "Cancel", () => Over(null), false, 40)),
                },
            },
        };
        var veil = new Grid { Background = Look.Veil, Children = { card } };
        veil.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Over(null); } };
        Over(veil);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { field.Focus(); field.SelectAll(); });
    }
}

/// <summary>What fills the window: a photo, a video, the editor or the gallery.</summary>
internal abstract class Stage : Grid
{
    protected static readonly Brush Bottom = Fade((0, 0), (0.48, 0), (0.75, 0x70), (1, 0xDC)), Top = Fade((0, 0x90), (0.18, 0));
    private static LinearGradientBrush Fade(params (double At, byte Dark)[] steps) =>
        Look.Freeze(new LinearGradientBrush(new GradientStopCollection(steps.Select(s => new GradientStop(Color.FromArgb(s.Dark, 0, 0, 0), s.At))), new Point(0, 0), new Point(0, 1)));

    protected readonly PhotosView View;
    protected readonly Grid Chrome = new();
    private readonly DispatcherTimer _rest;
    private Point _mouse;

    protected Stage(PhotosView view)
    {
        View = view;
        ClipToBounds = true;
        _rest = new(TimeSpan.FromSeconds(2.8), DispatcherPriority.Background, (_, _) => { _rest!.Stop(); if (Hides && !View.Busy && !Chrome.Children.OfType<UIElement>().Any(c => c.IsMouseOver && c is not Border { Child: null })) Seen(false); }, Dispatcher);
        _rest.Stop();
        PreviewMouseMove += (_, e) =>
        {
            var p = e.GetPosition(this);
            if (p == _mouse) return; // a new layout under a still pointer
            _mouse = p;
            Seen(true);
        };
    }

    /// <summary>The buttons may go away while nothing moves.</summary>
    protected virtual bool Hides => View.Host?.Whole == true;

    protected void Seen(bool on)
    {
        Cursor = on ? null : Cursors.None;
        if (Chrome.IsHitTestVisible != on)
        {
            Chrome.IsHitTestVisible = on;
            Chrome.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(on ? 100 : 260)));
        }
        _rest.Stop();
        if (on) _rest.Start();
    }

    public virtual void Stop() => _rest.Stop();
    public virtual void WindowChanged() { }
    public virtual bool Hot(Key key, ModifierKeys with) => false;

    protected static Chip Glass(string icon, string says, Action act, double size = 38, double glyph = 19, Brush? ink = null)
    {
        var c = Look.Round(icon, says, act, size, glyph, ink: ink ?? Look.White);
        c.Focusable = false; // the arrows belong to the picture
        return c;
    }

    protected Grid TopBar(string name, params UIElement[] tools)
    {
        var home = new Chip { Height = 36, Radius = new(18), Padding = new(12, 0, 14, 0), Focusable = false, Content = Look.Words(name, 15, Look.White, true), ToolTip = "All photos and videos" };
        AutomationProperties.SetName(home, "Gallery");
        home.Click += (_, _) => View.Gallery();
        var row = Look.Row([.. tools, new Border { Width = 18 }, View.Buttons()]);
        var g = Look.Columns("Auto * Auto", home, new Border(), row);
        (g.Height, g.VerticalAlignment, g.Margin) = (38, VerticalAlignment.Top, new(12, 13, 12, 0));
        return g;
    }
}
