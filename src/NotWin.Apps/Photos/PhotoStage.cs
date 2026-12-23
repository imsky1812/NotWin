using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NotWin.Core.Files;
using NotWin.Core.Tools;
using NotWin.Files.Shell;
using NotWin.Native;

namespace NotWin.Apps.Photos;

/// <summary>One photo: the wheel zooms at the pointer, dragging moves it, the arrows go through the folder.</summary>
internal sealed class PhotoStage : Stage
{
    private readonly Image _glow = new() { Stretch = Stretch.UniformToFill, Opacity = 0.35, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Image _image = new() { Stretch = Stretch.Fill };
    private readonly Canvas _table = new() { ClipToBounds = true };
    private readonly MatrixTransform _place = new();
    private readonly StackPanel _strip = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(32, 0, 0, 28), Height = 80 };
    private readonly ContentControl _top = new() { Focusable = false }, _info = new() { Focusable = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 64, 18, 0) };
    private readonly TextBlock _date = Look.Mono("", 11, Look.SoftWhite), _name = Look.Words("", 44, Look.White, true), _of = Look.Mono("", 11, Look.SoftWhite);
    private readonly Notch.DotMatrix _at = Look.Dots("0", 5.4, 1.7, Look.White);
    private readonly Border _dock;
    private readonly DispatcherTimer _show = new() { Interval = TimeSpan.FromSeconds(4) };
    private volatile int _generation;
    private GifPlayer? _gif;
    private Shot? _shot;
    private double _w, _h, _scale = 1;
    private bool _fit = true, _showInfo;
    private Point? _drag;

    public Shot? Shot => _shot;
    public double Scale => _scale;

    public PhotoStage(PhotosView view) : base(view)
    {
        Background = Look.Of(0xFF070707);
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        _image.RenderTransform = _place;
        _table.Children.Add(_image);
        _name.TextTrimming = TextTrimming.CharacterEllipsis;
        Children.Add(_glow);
        Children.Add(_table);
        Children.Add(Chrome);
        Chrome.Children.Add(new Border { Background = Bottom, IsHitTestVisible = false });
        Chrome.Children.Add(new Border { Background = Top, IsHitTestVisible = false });
        Chrome.Children.Add(new StackPanel { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(32, 0, 200, 134), IsHitTestVisible = false, Children = { _date, _name.Gap(-2, 5) } });
        var count = Look.Row(_at, _of.Gap(12, 34));
        (count.HorizontalAlignment, count.VerticalAlignment, count.Margin, count.IsHitTestVisible) = (HorizontalAlignment.Right, VerticalAlignment.Bottom, new(0, 0, 34, 112), false);
        Chrome.Children.Add(count);
        Chrome.Children.Add(_strip);
        _dock = new() { Height = 60, CornerRadius = new(30), Background = Look.Black, Padding = new(12, 0, 12, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 28, 28) };
        Border Line() => new() { Width = 1, Height = 20, Background = Look.Of(0x26FFFFFF), Margin = new(9, 0, 9, 0) };
        _dock.Child = Look.Row(Glass("back", "Previous", () => View.Go(-1), 42), Glass("fwd", "Next", () => View.Go(1), 42), Line(), Glass("rot", "Turn right", () => _ = TurnRight(), 42), Glass("crop", "Crop and adjust", () => Edit(EditTool.Crop), 42),
            Glass("pencil", "Draw", () => Edit(EditTool.Draw), 42), Glass("share", "Share", View.Share, 42), Glass("shelf", "Send to notch Shelf", View.ToShelf, 42), Line(), Glass("bin", "Delete", () => _ = View.Delete(), 42, ink: Look.Of(0xFFFF6A6F)));
        Chrome.Children.Add(_dock);
        Chrome.Children.Add(_top);
        Chrome.Children.Add(_info);

        SizeChanged += (_, _) => { Place(); Strip(); };
        MouseWheel += (_, e) => { if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) View.Go(e.Delta < 0 ? 1 : -1); else Zoom(Math.Pow(1.2, e.Delta / 120.0), e.GetPosition(_table)); };
        _table.Background = Look.Clear;
        _table.MouseLeftButtonDown += (_, e) =>
        {
            Keyboard.Focus(View);
            if (e.ClickCount == 2) { if (_fit) Actual(e.GetPosition(_table)); else Fit(); return; }
            _drag = e.GetPosition(_table);
            _table.CaptureMouse();
        };
        _table.MouseMove += (_, e) =>
        {
            if (_drag is not { } from) return;
            var to = e.GetPosition(_table);
            Move(to - from);
            _drag = to;
        };
        _table.MouseLeftButtonUp += (_, _) => { _drag = null; _table.ReleaseMouseCapture(); };
        _table.LostMouseCapture += (_, _) => _drag = null;
        MouseRightButtonUp += (_, e) => { e.Handled = true; View.Menu(Rows(), e.GetPosition(View)); };
        _show.Tick += (_, _) => View.Go(1);
    }

    protected override bool Hides => base.Hides || _show.IsEnabled;
    public override void Stop() { base.Stop(); _generation++; _gif?.Stop(); _show.Stop(); }
    public override void WindowChanged() { if (View.Host?.Whole != true) _show.Stop(); Bar(); }

    private void Bar() => _top.Content = TopBar(_fit ? Path.GetFileName(Path.GetDirectoryName(View.Now.Path)) is { Length: > 0 } f ? f : View.Now.Path[..2] : $"{Math.Round(_scale * Dpi * 100)}%",
        Glass("star", View.Starred ? "Not a favourite any more" : "Favourite", () => { View.Star(); Bar(); }, 38, 19, View.Starred ? Look.Accent : Look.White), Glass("info", "About this photo", () => { _showInfo = !_showInfo; Info(); }), More());

    private Chip More()
    {
        Chip c = null!;
        c = Glass("more", "Menu", () => View.MenuUnder(c, Rows()));
        return c;
    }

    private double Dpi => PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;

    /// <summary>Shows the file at hand: its small picture at once, the whole one as soon as it is read.</summary>
    public void Show()
    {
        var mine = ++_generation;
        var e = View.Now;
        _gif?.Stop();
        _gif = null;
        _shot = null;
        _fit = true;
        var when = e.Modified;
        Told(when);
        _name.Text = e.Title;
        (_at.Text, _of.Text) = (Look.Count(View.At + 1), "of " + View.Files.Count.ToString(CultureInfo.InvariantCulture));
        Bar();
        Strip();
        Info();
        void Small(ImageSource i)
        {
            if (mine != _generation) return;
            _glow.Source = i;
            if (_shot is null) Put(i, i.Width, i.Height);
        }
        if (Thumbs.Get(e, 256, i => Dispatcher.BeginInvoke(() => Small(i)), () => mine == _generation) is { } have) Small(have);
        _ = Task.Run(() => PictureFile.Read(e.Path)).ContinueWith(t => Dispatcher.BeginInvoke(() =>
        {
            if (mine != _generation) return;
            if (t.Result is not { } s)
            {
                // No decoder for this kind: Windows' own large thumbnail is the best there is.
                if (Thumbs.Get(e, 1600, i => Dispatcher.BeginInvoke(() => { if (mine == _generation) Put(i, i.Width, i.Height); }), () => mine == _generation) is { } big) Put(big, big.Width, big.Height);
                return;
            }
            _shot = s;
            Put(s.Image, s.Image.PixelWidth, s.Image.PixelHeight);
            if (s.Taken is { } taken) Told(taken);
            if (_showInfo) Info();
            if (e.Type == "GIF") _gif = GifPlayer.Start(e.Path, _image);
        }), TaskScheduler.Default);
    }

    private void Told(DateTime when) => _date.Text = when.ToString(when.Year == DateTime.Now.Year ? "d MMMM, HH:mm" : "d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture);

    private void Put(ImageSource i, double w, double h)
    {
        // The whole picture takes the small one's place without a jump.
        var keep = !_fit && _w > 0 ? _w / w : 0;
        _image.Source = i;
        (_w, _h, _image.Width, _image.Height) = (w, h, w, h);
        if (keep > 0) { var m = _place.Matrix; m.M11 = m.M22 = _scale *= keep; _place.Matrix = m; Move(default); }
        else Place();
    }

    private double FitScale()
    {
        double w = ActualWidth, h = ActualHeight;
        if (_w <= 0 || w <= 0) return 1;
        double whole = Math.Min(w / _w, h / _h), full = Math.Max(w / _w, h / _h);
        if (full / whole < 1.03) return full; // nearly the window's shape: no hairlines at the sides
        return Math.Min(whole, _shot is null ? whole : Math.Max(1 / Dpi, Math.Min(2, 640 / Math.Max(_w, _h)))); // a small picture is not blown up to a blur
    }

    private void Place()
    {
        if (_fit) _scale = FitScale();
        Move(default);
    }

    private void Fit() { _fit = true; Place(); Bar(); }
    private void Actual(Point at) => Zoom(1 / Dpi / _scale, at);

    /// <summary>What is under <paramref name="at"/> stays there.</summary>
    internal void Zoom(double by, Point at)
    {
        var fit = FitScale();
        var to = Math.Clamp(_scale * by, Math.Min(fit, 1 / Dpi), Math.Max(fit, 16 / Dpi));
        if (to <= fit && by < 1) { Fit(); return; }
        if (to == _scale) return;
        var m = _place.Matrix;
        var k = to / _scale;
        (m.OffsetX, m.OffsetY, m.M11, m.M22) = (at.X - (at.X - m.OffsetX) * k, at.Y - (at.Y - m.OffsetY) * k, to, to);
        (_scale, _fit, _place.Matrix) = (to, false, m);
        RenderOptions.SetBitmapScalingMode(_image, to * Dpi >= 3 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
        Move(default);
        Bar();
    }

    // An edge never comes further in than the window's, and what is smaller than the window stays in the middle.
    private void Move(Vector by)
    {
        double Held(double at, double size, double room) => size <= room || _fit ? (room - size) / 2 : Math.Clamp(at, room - size, 0);
        var m = _place.Matrix;
        (m.M11, m.M22) = (_scale, _scale);
        (m.OffsetX, m.OffsetY) = (Held(m.OffsetX + by.X, _w * _scale, ActualWidth), Held(m.OffsetY + by.Y, _h * _scale, ActualHeight));
        _place.Matrix = m;
        _table.Cursor = _w * _scale > ActualWidth + 1 || _h * _scale > ActualHeight + 1 ? Cursors.SizeAll : null;
    }

    private void Strip()
    {
        _strip.Children.Clear();
        var room = ActualWidth - 32 - 28 - (_dock.ActualWidth > 0 ? _dock.ActualWidth : 430) - 24 - 108;
        if (ActualWidth <= 0 || View.Files.Count < 2) return;
        var n = Math.Clamp((int)(room / 63) + 1, 1, View.Files.Count);
        var from = Math.Clamp(View.At - (n - 1) / 2, 0, View.Files.Count - n);
        var mine = _generation;
        for (var i = from; i < from + n; i++)
        {
            var (at, now, file) = (i, i == View.At, View.Files[i]);
            var p = new Picture(now ? 15 : 13) { Width = now ? 108 : 56, Height = now ? 80 : 64 };
            if (Thumbs.Get(file, 256, x => Dispatcher.BeginInvoke(() => p.Show(x)), () => mine == _generation) is { } have) p.Show(have);
            var c = new Chip
            {
                Radius = new(17), Padding = new(0), Opacity = now ? 1 : 0.62, Focusable = false, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 7, 0), ToolTip = file.Name,
                Content = now ? new Border { CornerRadius = new(17), BorderThickness = new(2.5), BorderBrush = Look.White, Child = p, Margin = new(-2.5) } : p,
            };
            AutomationProperties.SetName(c, file.Name);
            c.Click += (_, _) => View.To(at);
            _strip.Children.Add(c);
        }
    }

    // ---- facts

    private void Info()
    {
        if (!_showInfo) { _info.Content = null; return; }
        var e = View.Now;
        var rows = new StackPanel();
        rows.Children.Add(Look.Words("About this photo", 17, strong: true).Gap(bottom: 6));
        foreach (var (name, value) in new[] { ("Name", e.Name) }.Concat(_shot?.Facts ?? []).Concat([("Size", FileText.Size(e.Size)), ("Taken", _shot?.Taken?.ToString("d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture) ?? "Not recorded"), ("Changed", e.Modified.ToString("d MMMM yyyy, HH:mm", CultureInfo.CurrentCulture)), ("Folder", Path.GetDirectoryName(e.Path) ?? "")]))
        {
            var v = Look.Words(value, 13.5);
            v.TextWrapping = TextWrapping.Wrap;
            rows.Children.Add(Look.Mono(name).Gap(top: 11));
            rows.Children.Add(v.Gap(top: 2));
        }
        rows.Children.Add(Look.Row(Look.Pill("folder", "Show", View.Reveal, false, 34).Gap(right: 8), Look.Pill("info", "Properties", View.Properties, false, 34)).Gap(top: 18));
        _info.Content = new Border { Width = 300, CornerRadius = new(26), Background = Look.Sheet, Padding = new(22, 20, 22, 20), Child = rows };
    }

    // ---- what can be done with it

    private List<MenuRow> Rows() =>
    [
        new("pencil", "Edit", () => Edit(EditTool.Crop), "Ctrl E"), new("copy", "Copy", Copy, "Ctrl C"), new("text", "Copy the text in it", () => _ = Text()), new("save", "Save a copy", SaveCopy, "Ctrl S"), new("crop", "Change its size", Resize), new("print", "Print", Print, "Ctrl P"), MenuRow.Line,
        new("play", "Slide show", Slides, "F5"), new("full", "Full screen", View.Whole, "F11"), new("zoomin", "Actual size", () => Actual(new(ActualWidth / 2, ActualHeight / 2)), "Ctrl 1"), new("fit", "Fit the window", Fit, "Ctrl 0"), MenuRow.Line,
        new("pic", "Use as wallpaper", () => _ = Wallpaper()), new("lock", "Use on the lock screen", () => _ = Lock()), MenuRow.Line,
        new("open", "Open with", View.OpenWith), new("folder", "Show in its folder", View.Reveal), new("copy", "Copy as path", View.CopyPath, "Ctrl Shift C"), new("text", "Rename", View.Rename, "F2"), new("info", "Properties", View.Properties, "Alt Enter"),
    ];

    private void Edit(EditTool tool)
    {
        if (_shot is not { Shrunk: false } s) { View.Say(_shot is null ? "Windows can't read this one well enough to edit it" : "This one is too large to edit"); return; }
        View.Use(new EditStage(View, s, tool));
    }

    internal async Task TurnRight()
    {
        var path = View.Now.Path;
        if (await PictureFile.Turn(path)) { if (View.Now.Path == path) { View.Fresh(); Show(); } }
        else View.Say("This kind can't be turned; edit it and save a copy");
    }

    private void Copy()
    {
        if (_shot is not { } s) return;
        View.Copy(() =>
        {
            var d = new DataObject();
            d.SetImage(s.Image);
            d.SetFileDropList([View.Now.Path]);
            Clipboard.SetDataObject(d, true);
        }, "Copied");
    }

    private async Task Text()
    {
        try
        {
            using var file = new MemoryStream(await File.ReadAllBytesAsync(View.Now.Path));
            var d = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(file.AsRandomAccessStream());
            var most = Windows.Media.Ocr.OcrEngine.MaxImageDimension;
            var k = Math.Min(1, most / (double)Math.Max(d.PixelWidth, d.PixelHeight));
            using var b = await d.GetSoftwareBitmapAsync(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Premultiplied,
                new() { ScaledWidth = (uint)(d.PixelWidth * k), ScaledHeight = (uint)(d.PixelHeight * k) }, Windows.Graphics.Imaging.ExifOrientationMode.RespectExifOrientation, Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage);
            var r = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages() is { } engine ? await engine.RecognizeAsync(b) : null;
            var text = r is null ? "" : ToolMath.JoinOcrLines(r.Lines.Select(l => l.Text));
            if (text.Length == 0) View.Say("No text found"); else View.Copy(() => Clipboard.SetText(text), "Text copied");
        }
        catch (Exception e) { Log.Info($"photos: reading text failed: {e.GetType().Name}"); View.Say("Windows can't read this one"); }
    }

    private void SaveCopy()
    {
        if (_shot is not { Shrunk: false } s || View.WhereTo(PhotosView.CopyName(View.Now.Path)) is not { } to) return;
        View.Say(PictureFile.Save(s.Image, to, View.Now.Path) ? "Saved" : "Windows couldn't save it");
    }

    private void Resize()
    {
        if (_shot is not { Shrunk: false } s) return;
        View.AskText("Change its size", $"Longest side in pixels; now {Math.Max(s.Width, s.Height)}. Saved as a copy.", Math.Min(1920, Math.Max(s.Width, s.Height)).ToString(CultureInfo.InvariantCulture), "Save a copy", async text =>
        {
            if (!int.TryParse(text.Trim(), CultureInfo.InvariantCulture, out var n) || n is < 8 or > 12000) return "A number from 8 to 12000";
            if (View.WhereTo(PhotosView.CopyName(View.Now.Path, " " + n)) is not { } to) return null;
            var like = View.Now.Path;
            var ok = await Task.Run(() => PictureFile.Save(PictureFile.Sized(s.Image, n), to, like));
            if (ok) View.Say("Saved");
            return ok ? null : "Windows couldn't save it";
        });
    }

    private void Print()
    {
        if (_shot is not { } s) return;
        var d = new PrintDialog();
        if (s.Width > s.Height) d.PrintTicket.PageOrientation = System.Printing.PageOrientation.Landscape;
        if (d.ShowDialog() != true) return;
        double w = d.PrintableAreaWidth, h = d.PrintableAreaHeight, k = Math.Min((w - 48) / s.Image.PixelWidth, (h - 48) / s.Image.PixelHeight), iw = s.Image.PixelWidth * k, ih = s.Image.PixelHeight * k;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen()) dc.DrawImage(s.Image, new((w - iw) / 2, (h - ih) / 2, iw, ih));
        d.PrintVisual(v, "Photo");
    }

    private void Slides()
    {
        if (View.Host is { } h) h.Whole = true;
        _show.Start();
        Seen(false);
    }

    // Windows wants a JPG, PNG or bitmap; another kind gets a copy among NotWin's own files.
    private async Task<string?> Plain(string name)
    {
        if (View.Now.Type is "JPG" or "JPEG" or "PNG" or "BMP") return View.Now.Path;
        if (_shot is not { } s) return null;
        var to = Path.Combine(Remembered.Folder, name + ".jpg");
        Directory.CreateDirectory(Remembered.Folder);
        return await Task.Run(() => PictureFile.Save(s.Image, to, null)) ? to : null;
    }

    private async Task Wallpaper() => View.Say(await Plain("wallpaper-photo") is { } p && await Task.Run(() => WallpaperNative.ApplyFaded(p)) ? "It is your wallpaper now" : "Windows couldn't use it");

    private async Task Lock()
    {
        try
        {
            if (await Plain("lock-photo") is not { } p) { View.Say("Windows couldn't use it"); return; }
            await Windows.System.UserProfile.LockScreen.SetImageFileAsync(await Windows.Storage.StorageFile.GetFileFromPathAsync(p));
            View.Say("It is on your lock screen now");
        }
        catch (Exception e) { Log.Info($"photos: lock screen failed: {e.GetType().Name}"); View.Say("Windows doesn't let programs change it here"); }
    }

    public override bool Hot(Key key, ModifierKeys with)
    {
        var middle = new Point(ActualWidth / 2, ActualHeight / 2);
        switch (with, key)
        {
            case (ModifierKeys.None, Key.Right or Key.PageDown): View.Go(1); return true;
            case (ModifierKeys.None, Key.Left or Key.PageUp): View.Go(-1); return true;
            case (ModifierKeys.None, Key.Home): View.To(0); return true;
            case (ModifierKeys.None, Key.End): View.To(View.Files.Count - 1); return true;
            case (ModifierKeys.Control or ModifierKeys.None, Key.OemPlus or Key.Add): Zoom(1.25, middle); return true;
            case (ModifierKeys.Control or ModifierKeys.None, Key.OemMinus or Key.Subtract): Zoom(0.8, middle); return true;
            case (ModifierKeys.Control, Key.D0 or Key.NumPad0): Fit(); return true;
            case (ModifierKeys.Control, Key.D1 or Key.NumPad1): Actual(middle); return true;
            case (ModifierKeys.Control, Key.R): _ = TurnRight(); return true;
            case (ModifierKeys.Control, Key.E): Edit(EditTool.Crop); return true;
            case (ModifierKeys.Control, Key.C): Copy(); return true;
            case (ModifierKeys.Control, Key.S): SaveCopy(); return true;
            case (ModifierKeys.Control, Key.P): Print(); return true;
            case (ModifierKeys.None, Key.F): View.Star(); Bar(); return true;
            case (ModifierKeys.None, Key.I): _showInfo = !_showInfo; Info(); return true;
            case (ModifierKeys.None, Key.F5): if (_show.IsEnabled) _show.Stop(); else Slides(); return true;
            case (ModifierKeys.None, Key.Space): if (_show.IsEnabled) _show.Stop(); else View.Go(1); return true;
            case (ModifierKeys.None, Key.Escape) when !_fit: Fit(); return true;
        }
        return false;
    }
}
