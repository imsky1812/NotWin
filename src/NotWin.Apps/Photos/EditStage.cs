using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotWin.Core;
using NotWin.Core.Tools;
using NotWin.Core.Viewer;
using NotWin.Tools;

namespace NotWin.Apps.Photos;

internal enum EditTool { Crop, Light, Draw }

/// <summary>A row of dots to pull; twice clicked it goes back to where it began.</summary>
internal sealed class DotSlider : Grid
{
    private const int Dots = 21;
    private const double Pitch = 7;
    private readonly DotField _field = new(Dots, 1, Pitch, 4, true) { On = Look.White, Off = Look.Of(0x42FFFFFF) };
    private readonly TextBlock _says;
    private readonly double _least, _most, _rest;
    private readonly Func<double, string> _tell;
    private double _value;

    public event Action? Changed;

    public DotSlider(string name, double least, double most, double value, double rest, Func<double, string> tell)
    {
        (_least, _most, _rest, _tell) = (least, most, rest, tell);
        _says = Look.Mono("", 11, Look.SoftWhite);
        AutomationProperties.SetName(this, name);
        Background = Look.Clear;
        Cursor = Cursors.Hand;
        VerticalAlignment = VerticalAlignment.Center;
        Children.Add(new StackPanel { Children = { Look.Columns("* Auto", Look.Words(name, 12.5, Look.White), _says), _field.Gap(top: 9) } });
        Width = Dots * Pitch;
        MouseLeftButtonDown += (_, e) => { e.Handled = true; if (e.ClickCount == 2) { Value = _rest; Changed?.Invoke(); return; } CaptureMouse(); To(e.GetPosition(_field).X); };
        MouseMove += (_, e) => { if (IsMouseCaptured) To(e.GetPosition(_field).X); };
        MouseLeftButtonUp += (_, _) => ReleaseMouseCapture();
        MouseWheel += (_, e) => { e.Handled = true; Value += (_most - _least) / (Dots - 1) * Math.Sign(e.Delta); Changed?.Invoke(); };
        Value = value;
    }

    public double Value
    {
        get => _value;
        set { _value = Math.Clamp(value, _least, _most); _field.Share = Math.Max(1.0 / Dots, (_value - _least) / (_most - _least)); _says.Text = _tell(_value); }
    }

    private void To(double x) { Value = _least + Math.Round(x / (Dots * Pitch) * 40) / 40 * (_most - _least); Changed?.Invoke(); }
}

/// <summary>The part of the picture to keep, pulled by its edges and corners.</summary>
internal sealed class CropBox : FrameworkElement
{
    private readonly double _zoom;
    private readonly RectI _all;
    private Grip _grip;
    private Point _from;
    private RectI _start;

    public RectI Part { get; private set; }
    public double? Shape { get; private set; }
    public event Action? Changed;

    public CropBox(int width, int height, double zoom)
    {
        (_all, _zoom) = (new(0, 0, width, height), zoom);
        Part = _all;
        AutomationProperties.SetName(this, "Part to keep");
    }

    public void Use(double? shape)
    {
        Shape = shape;
        Part = shape is { } r ? PhotoMath.Largest(_all.Right, _all.Bottom, r) : _all;
        InvalidateVisual();
        Changed?.Invoke();
    }

    public void Restore(RectI part) { Part = part; InvalidateVisual(); }

    internal void Pull(Grip g, int dx, int dy)
    {
        var r = RegionGrip.Pull(Part, g, dx, dy, _all);
        Part = Shape is { } s && g != Grip.Inside ? PhotoMath.Shape(r, g, s, _all) : r;
        InvalidateVisual();
        Changed?.Invoke();
    }

    private Grip At(Point p) => RegionGrip.At(Part, new((int)(p.X / _zoom), (int)(p.Y / _zoom)), (int)Math.Max(3, 14 / _zoom));

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _from = e.GetPosition(this);
        (_grip, _start) = (At(_from), Part);
        if (_grip != Grip.None) CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (IsMouseCaptured) { Part = _start; Pull(_grip, (int)((p.X - _from.X) / _zoom), (int)((p.Y - _from.Y) / _zoom)); return; }
        Cursor = At(p) switch
        {
            Grip.Inside => Cursors.SizeAll, Grip.Left or Grip.Right => Cursors.SizeWE, Grip.Top or Grip.Bottom => Cursors.SizeNS,
            Grip.Left | Grip.Top or Grip.Right | Grip.Bottom => Cursors.SizeNWSE, Grip.Right | Grip.Top or Grip.Left | Grip.Bottom => Cursors.SizeNESW, _ => Cursors.Arrow,
        };
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();

    protected override void OnRender(DrawingContext dc)
    {
        var all = new Rect(0, 0, _all.Right * _zoom, _all.Bottom * _zoom);
        var r = new Rect(Part.Left * _zoom, Part.Top * _zoom, (Part.Right - Part.Left) * _zoom, (Part.Bottom - Part.Top) * _zoom);
        dc.DrawRectangle(Look.Clear, null, all);
        dc.DrawGeometry(Look.Of(0xA0000000), null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), new RectangleGeometry(r)));
        for (var i = 1; i < 3; i++)
        {
            for (var x = r.X + 5; x < r.Right; x += 9) dc.DrawEllipse(Look.Of(0x80FFFFFF), null, new(x, r.Y + r.Height * i / 3), 1, 1);
            for (var y = r.Y + 5; y < r.Bottom; y += 9) dc.DrawEllipse(Look.Of(0x80FFFFFF), null, new(r.X + r.Width * i / 3, y), 1, 1);
        }
        dc.DrawRectangle(null, new Pen(Look.White, 1.5), r);
        foreach (var p in new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight }) dc.DrawEllipse(Look.White, null, p, 6, 6);
        foreach (var p in new Point[] { new(r.X + r.Width / 2, r.Y), new(r.X + r.Width / 2, r.Bottom), new(r.X, r.Y + r.Height / 2), new(r.Right, r.Y + r.Height / 2) }) dc.DrawEllipse(Look.White, null, p, 4, 4);
    }
}

/// <summary>The photo's editor: crop, straighten, turn and flip; light and colour; drawing. Nothing touches the file before Save.</summary>
internal sealed class EditStage : Stage
{
    /// <summary>There while changes are not saved: setup waits for them.</summary>
    public const string BusyName = @"Local\NotWin.Photos.Busy";
    private EventWaitHandle? _busy;
    private const int MostSteps = 6; // each keeps a whole picture
    private static Color s_ink = Color.FromRgb(0xD7, 0x19, 0x21);
    private static double s_width = 6;
    private static MarkTool s_pen = MarkTool.Pencil;

    private readonly Grid _area = new() { Margin = new(44, 78, 44, 196) };
    private readonly ContentControl _tools = new() { Focusable = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 104) };
    private readonly ContentControl _dock = new() { Focusable = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 28) };
    private readonly ContentControl _bar = new() { Focusable = false };
    private readonly List<BitmapSource> _before = [], _after = [];
    private readonly Image _image = new() { Stretch = Stretch.Fill };
    private readonly Core.Files.FileEntry _file;
    private BitmapSource _work;
    private double _zoom = 1, _tilt;
    private Tone _tone = new();
    private CropBox? _crop;
    private Marks? _marks;
    private BitmapSource? _small;
    private bool _toning, _saving, _kept;

    public EditTool Tool { get; private set; }
    public BitmapSource Work => _work;
    public CropBox? Crop => _crop;
    public Marks? Drawing => _marks;
    public bool Changed => !_kept && (_before.Count > 0 || Pending);
    private bool Pending => _tilt != 0 || !_tone.IsPlain || _crop is { } c && c.Part != new RectI(0, 0, _work.PixelWidth, _work.PixelHeight) || _marks?.All.Count > 0;

    public EditStage(PhotosView view, Shot shot, EditTool tool) : base(view)
    {
        (_work, _file, Tool) = (shot.Image, view.Now, tool);
        Background = Look.Of(0xFF070707);
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        Children.Add(_area);
        Children.Add(Chrome);
        Chrome.Children.Add(_tools);
        Chrome.Children.Add(_dock);
        Chrome.Children.Add(_bar);
        _area.SizeChanged += (_, _) => Lay(false);
        Lay();
    }

    protected override bool Hides => false;
    public override void Stop() { base.Stop(); _busy?.Dispose(); _busy = null; }

    public void Use(EditTool tool) { Settle(); Tool = tool; Lay(); }

    // What is set but not yet part of the picture becomes part of it.
    private void Settle()
    {
        if (!Pending) return;
        var part = _crop?.Part ?? new RectI(0, 0, _work.PixelWidth, _work.PixelHeight);
        var next = Tool switch
        {
            EditTool.Crop => PictureFile.Cut(_work, _tilt, new(part.Left, part.Top, part.Right - part.Left, part.Bottom - part.Top)),
            EditTool.Light => PictureFile.Toned(_work, _tone),
            _ => PictureFile.Whole(_marks!.Render(new(0, 0, _work.PixelWidth, _work.PixelHeight))),
        };
        Push(next);
    }

    private void Push(BitmapSource next)
    {
        _before.Add(_work);
        if (_before.Count > MostSteps) _before.RemoveAt(0);
        _after.Clear();
        Set(next);
    }

    private void Set(BitmapSource b) { (_work, _tilt, _tone, _crop, _marks, _small, _kept) = (b, 0, new(), null, null, null, false); }

    public void Undo()
    {
        if (Tool == EditTool.Draw && _marks?.All.Count > 0) { _marks.Undo(); return; }
        if (Pending) { Set(_work); Lay(); return; }
        if (_before.Count == 0) return;
        _after.Add(_work);
        var b = _before[^1];
        _before.RemoveAt(_before.Count - 1);
        Set(b);
        Lay();
    }

    public void Redo()
    {
        if (Tool == EditTool.Draw && _marks?.CanRedo == true) { _marks.Redo(); return; }
        if (_after.Count == 0) return;
        _before.Add(_work);
        var b = _after[^1];
        _after.RemoveAt(_after.Count - 1);
        Set(b);
        Lay();
    }

    private void Turned(double quarter, bool flip) { Settle(); Push(PictureFile.Turned(_work, quarter, flip)); Lay(); }

    /// <summary>Puts the picture on the table with what the tool needs over it.</summary>
    private void Lay(bool tools = true)
    {
        _area.Margin = new(44, 78, 44, Tool == EditTool.Light ? 236 : 196);
        Bar();
        if (tools) { Dock(); Tools(); }
        if (_area.ActualWidth <= 0) return;
        double w = _work.PixelWidth, h = _work.PixelHeight;
        _zoom = Math.Min(Math.Min(_area.ActualWidth / w, _area.ActualHeight / h), 3);
        _area.Children.Clear();
        if (_image.Parent is Grid old) old.Children.Remove(_image);
        _image.Source = _work;
        var board = new Grid { Width = w * _zoom, Height = h * _zoom, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var frame = new Grid { ClipToBounds = true, Children = { _image } };
        board.Children.Add(frame);
        Tilt();
        if (Tool == EditTool.Crop)
        {
            var before = _crop;
            _crop = new CropBox((int)w, (int)h, _zoom);
            if (before is not null) { _crop.Use(before.Shape); _crop.Restore(before.Part); }
            _crop.Changed += Bar;
            board.Children.Add(_crop);
        }
        else if (Tool == EditTool.Light) Toned();
        else
        {
            if (_marks is null) { _marks = new(_work); _marks.Changed += Bar; }
            frame.Children.Add(new MarkLayer(_marks, _zoom));
            var pad = new Border { Background = Look.Clear, Cursor = Cursors.Cross };
            Point P(MouseEventArgs e) { var p = e.GetPosition(pad); return new(p.X / _zoom, p.Y / _zoom); }
            pad.MouseLeftButtonDown += (_, e) => { e.Handled = true; _marks.Begin(s_pen, s_ink, s_width / _zoom, P(e)); pad.CaptureMouse(); };
            pad.MouseMove += (_, e) => { if (pad.IsMouseCaptured) _marks.Move(P(e)); };
            pad.MouseLeftButtonUp += (_, _) => pad.ReleaseMouseCapture();
            pad.LostMouseCapture += (_, _) => _marks.End();
            board.Children.Add(pad);
        }
        _area.Children.Add(board);
    }

    private void Tilt()
    {
        double w = _work.PixelWidth * _zoom, h = _work.PixelHeight * _zoom, k = PhotoMath.Cover(w, h, _tilt);
        _image.RenderTransform = _tilt == 0 ? Transform.Identity : new TransformGroup { Children = { new ScaleTransform(k, k, w / 2, h / 2), new RotateTransform(_tilt, w / 2, h / 2) } };
    }

    // The sliders work on a small copy so that they follow the hand; Settle does the real one.
    private async void Toned()
    {
        if (_toning) return;
        _toning = true;
        try
        {
            Tone done;
            do
            {
                done = _tone;
                var from = _small ??= _work.PixelWidth > 1400 || _work.PixelHeight > 1400 ? PictureFile.Sized(_work, 1400) : _work;
                var shown = done.IsPlain ? from : await Task.Run(() => PictureFile.Toned(from, done));
                if (Tool != EditTool.Light) return;
                if (from == _small) _image.Source = shown;
            }
            while (done != _tone);
        }
        finally { _toning = false; }
    }

    // ---- buttons

    private void Bar()
    {
        if (Changed) _busy ??= new(false, EventResetMode.ManualReset, BusyName);
        else { _busy?.Dispose(); _busy = null; }
        Chip Can(Chip c, bool can) { c.IsEnabled = can; return c; }
        var copy = Look.Pill("save", "Save a copy", () => _ = Save(true), false, 36);
        copy.Rest = Look.Of(0xFF1E1E1E);
        ((StackPanel)copy.Content).Children.OfType<TextBlock>().ToList().ForEach(t => t.Foreground = Look.White);
        var save = new Chip { Height = 36, Radius = new(18), Rest = Look.White, Padding = new(18, 0, 18, 0), Content = Look.Words("Save", 13.5, Look.Black, true) };
        AutomationProperties.SetName(save, "Save");
        save.Click += (_, _) => _ = Save(!PictureFile.CanWrite(_file.Path));
        var name = Look.Words("Edit", 15, Look.White, true).Gap(left: 12);
        var g = Look.Columns("Auto * Auto", name, new Border(), Look.Row(Can(Glass("undo", "Undo", Undo), _before.Count > 0 || Pending), Can(Glass("redo", "Redo", Redo), _after.Count > 0 || _marks?.CanRedo == true), new Border { Width = 10 }, Can(copy.Gap(right: 8), !_saving), Can(save, Changed && !_saving), new Border { Width = 14 }, Glass("x", "Leave the editor", () => _ = Leave(null), 34, 15)));
        (g.Height, g.VerticalAlignment, g.Margin) = (38, VerticalAlignment.Top, new(12, 13, 12, 0));
        _bar.Content = g;
    }

    private void Dock()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (icon, name, tool) in new[] { ("crop", "Crop", EditTool.Crop), ("sun", "Light", EditTool.Light), ("pencil", "Draw", EditTool.Draw) })
        {
            var on = Tool == tool;
            var ink = on ? Look.Black : Look.White;
            var c = new Chip { Height = 42, Radius = new(21), Padding = new(16, 0, 18, 0), Rest = on ? Look.White : Look.Clear, Over = on ? Look.White : Look.Of(0x18FFFFFF), Focusable = false, Content = Look.Row(Look.Icon(icon, 17, ink), Look.Words(name, 13.5, ink, on).Gap(left: 9)) };
            AutomationProperties.SetName(c, name);
            c.Click += (_, _) => Use(tool);
            row.Children.Add(c);
        }
        _dock.Content = new Border { Height = 60, CornerRadius = new(30), Background = Look.Black, Padding = new(9, 0, 9, 0), Child = row };
    }

    private Chip Choice(string says, bool on, Action act)
    {
        var c = new Chip { Height = 34, Radius = new(17), Padding = new(13, 0, 13, 0), Margin = new(0, 0, 4, 0), Rest = on ? Look.Of(0xFF343434) : Look.Clear, Over = Look.Of(0xFF2A2A2A), Focusable = false, Content = Look.Words(says, 13, on ? Look.White : Look.SoftWhite, on) };
        AutomationProperties.SetName(c, says);
        c.Click += (_, _) => { act(); Tools(); };
        return c;
    }

    private void Tools()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (Tool == EditTool.Crop)
        {
            var shape = _crop?.Shape;
            var own = _work.PixelWidth / (double)_work.PixelHeight;
            foreach (var (says, r) in new (string, double?)[] { ("Free", null), ("Original", own), ("1:1", 1), ("4:3", 4 / 3.0), ("3:2", 1.5), ("16:9", 16 / 9.0), ("9:16", 9 / 16.0) }) row.Children.Add(Choice(says, shape == r, () => _crop?.Use(r)));
            var tilt = new DotSlider("Straighten", -15, 15, _tilt, 0, v => $"{v:0.#}°");
            tilt.Changed += () => { _tilt = Math.Round(tilt.Value, 2); Tilt(); Bar(); };
            row.Children.Add(tilt.Gap(16, 0, 14, 0));
            row.Children.Add(Glass("rot", "Turn right", () => Turned(90, false)));
            row.Children.Add(Glass("flip", "Flip", () => Turned(0, true)));
            row.Children.Add(Glass("flip", "Flip upside down", () => Turned(180, true)).Upright());
        }
        else if (Tool == EditTool.Light)
        {
            var looks = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var l in Tone.Looks) looks.Children.Add(Choice(l.Length == 0 ? "As it is" : l, _tone.Look == l, () => { _tone = _tone with { Look = l }; Toned(); Bar(); }));
            void Slide(string name, double least, double value, Func<Tone, double, Tone> with)
            {
                var s = new DotSlider(name, least, 1, value, 0, v => $"{v * 100:0}");
                s.Changed += () => { _tone = with(_tone, Math.Round(s.Value, 3)); Toned(); Bar(); };
                row.Children.Add(s.Gap(row.Children.Count == 0 ? 0 : 22));
            }
            Slide("Light", -1, _tone.Light, (t, v) => t with { Light = v });
            Slide("Contrast", -1, _tone.Contrast, (t, v) => t with { Contrast = v });
            Slide("Colour", -1, _tone.Colour, (t, v) => t with { Colour = v });
            Slide("Warmth", -1, _tone.Warmth, (t, v) => t with { Warmth = v });
            Slide("Dark corners", 0, _tone.Shade, (t, v) => t with { Shade = v });
            _tools.Content = Plate(new StackPanel { Children = { row, looks.Gap(top: 10) } });
            return;
        }
        else
        {
            foreach (var (icon, says, pen) in new[] { ("pencil", "Pencil", MarkTool.Pencil), ("arrow", "Arrow", MarkTool.Arrow), ("box", "Box", MarkTool.Box), ("mark", "Marker", MarkTool.Marker), ("blur", "Blur", MarkTool.Blur) })
            {
                var c = Glass(icon, says, () => { s_pen = pen; Tools(); });
                if (s_pen == pen) c.Rest = Look.Of(0xFF343434);
                row.Children.Add(c);
            }
            row.Children.Add(new Border { Width = 12 });
            foreach (var (says, ink) in new[] { ("Red", Color.FromRgb(0xD7, 0x19, 0x21)), ("White", Colors.White), ("Black", Color.FromRgb(0x11, 0x11, 0x11)), ("Yellow", Color.FromRgb(0xFF, 0xC8, 0x2E)), ("Blue", Color.FromRgb(0x3E, 0x8B, 0xFF)), ("Green", Color.FromRgb(0x3C, 0xB4, 0x5F)) })
            {
                var dot = new Border { Width = 18, Height = 18, CornerRadius = new(9), Background = new SolidColorBrush(ink), BorderBrush = Look.Of(0x40FFFFFF), BorderThickness = new(1) };
                var c = new Chip { Width = 30, Height = 38, Focusable = false, ToolTip = says, Content = new Border { Width = 26, Height = 26, CornerRadius = new(13), BorderThickness = new(2), BorderBrush = s_ink == ink ? Look.White : Look.Clear, Child = dot } };
                AutomationProperties.SetName(c, says);
                c.Click += (_, _) => { s_ink = ink; Tools(); };
                row.Children.Add(c);
            }
            var width = new DotSlider("Width", 2, 30, s_width, 6, v => $"{v:0}");
            width.Changed += () => s_width = width.Value;
            row.Children.Add(width.Gap(16));
        }
        _tools.Content = Plate(row);
    }

    private static Border Plate(UIElement e) => new() { CornerRadius = new(26), Background = Look.Of(0xF0141414), Padding = new(18, 11, 18, 11), Child = e };

    // ---- saving and leaving

    internal async Task<bool> Save(bool copy)
    {
        if (_saving) return false;
        var to = copy ? View.WhereTo(PhotosView.CopyName(_file.Path)) : _file.Path;
        if (to is null) return false;
        Settle();
        _saving = true;
        Lay();
        var (image, like) = (_work, _file.Path);
        var ok = await Task.Run(() => PictureFile.Save(image, to, like));
        _saving = false;
        if (!ok) { View.Say(PictureFile.CanWrite(to) ? "Windows couldn't save it" : "Choose JPG, PNG, BMP or TIFF"); Lay(); return false; }
        _kept = true;
        View.Fresh();
        View.Say("Saved");
        Bar();
        if (!copy && View.Current == this) View.Turn();
        return true;
    }

    /// <summary>Back to the photo; asks first when something would be lost.</summary>
    public async Task Leave(Action? then)
    {
        if (Changed)
        {
            var i = await View.AskAsync("Keep the changes?", "They are not in the file yet.", ["Save", "Save a copy", "Discard", "Cancel"]);
            if (i == 3 || i < 2 && !await Save(i == 1 || !PictureFile.CanWrite(_file.Path))) return;
        }
        if (then is not null) then();
        else if (View.Current == this) View.Turn();
    }

    public override bool Hot(Key key, ModifierKeys with)
    {
        switch (with, key)
        {
            case (ModifierKeys.Control, Key.Z): Undo(); return true;
            case (ModifierKeys.Control, Key.Y) or (ModifierKeys.Control | ModifierKeys.Shift, Key.Z): Redo(); return true;
            case (ModifierKeys.Control, Key.S): if (Changed) _ = Save(!PictureFile.CanWrite(_file.Path)); return true;
            case (ModifierKeys.Control | ModifierKeys.Shift, Key.S): _ = Save(true); return true;
            case (ModifierKeys.None, Key.Enter): Settle(); Lay(); return true;
            case (ModifierKeys.None, Key.Escape): _ = Leave(null); return true;
        }
        return false;
    }
}

file static class Sideways
{
    /// <summary>The same picture on its side, for the flip the other way.</summary>
    public static Chip Upright(this Chip c)
    {
        if (c.Content is FrameworkElement e) (e.RenderTransformOrigin, e.RenderTransform) = (new(0.5, 0.5), new RotateTransform(90));
        return c;
    }
}
