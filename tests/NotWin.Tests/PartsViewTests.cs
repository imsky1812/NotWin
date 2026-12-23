using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotWin.Core;
using NotWin.Core.Notch;
using NotWin.Notch;
using NotWin.Switcher;
using NotWin.Theme;
using NotWin.Tools;

namespace NotWin.Tests;

/// <summary>The parts that live in the shell: the volume card and the window switcher.</summary>
[Collection("WidgetTheme")]
public sealed class PartsViewTests
{
    internal static ImageSource Sample(int i)
    {
        if (Environment.GetEnvironmentVariable("NOTWIN_SAMPLES") is { } dir) return new BitmapImage(new Uri(Path.Combine(dir, i + ".jpg")));
        return BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgr32, null, Enumerable.Repeat((byte)(40 + i * 18), 64).ToArray(), 16);
    }

    [Theory]
    [InlineData("volume", LevelKind.Volume, 64, false, null, null, "64")]
    [InlineData("volume-full", LevelKind.Volume, 100, false, null, null, "100")]
    [InlineData("brightness", LevelKind.Brightness, 80, false, null, null, "80")]
    [InlineData("muted", LevelKind.Volume, 40, true, null, null, "Muted")]
    [InlineData("device", LevelKind.Device, 0, false, "Headphones", 82, "Headphones|NOW PLAYING HERE|%")]
    [InlineData("device-plain", LevelKind.Device, 0, false, "Speakers", null, "Speakers|NOW PLAYING HERE")]
    public void LevelCardShowsWhatIsSet(string name, LevelKind kind, int percent, bool muted, string? device, int? battery, string says) => Stand.Run(() =>
    {
        var faces = new PillFaces();
        faces.SetLevel(new(kind, percent, muted, device, battery));
        faces.Level.Opacity = 1;
        using var s = new Stand(faces.Level, PillFaces.LevelWide, PillFaces.LevelTall);
        Assert.Equal(says, string.Join("|", (int.TryParse(says, out _) ? s.Numbers() : [s.Shown()])));
        s.Save("level-" + name);
    });

    [Fact]
    public void SwitcherShowsThePickedWindowLargeAndSixAround() => Stand.Run(() =>
    {
        var names = new[] { "Browser", "Files", "Editor", "Music", "Messages", "Photos", "Notepad", "Tasks", "Mail" };
        var items = names.Select((n, i) => new SwitchItem(i + 1, n, n + " window", null)).ToList();
        var v = new SwitcherView();
        using var s = new Stand(v, 1400, 900);
        v.Draw(items, 1, _ => (1600, 1000));
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7"], s.Numbers().Order());
        Assert.Equal(7, v.Slots.Count);
        Assert.Equal((nint)2, v.Slots.Single(x => x.Ring).Handle);
        Assert.Contains("1 of 2", s.Shown());
        for (var i = 0; i < 7; i++) { v.Slots[i].Place.Background = new ImageBrush(Sample(i)) { Stretch = Stretch.UniformToFill }; v.Slots[i].Place.Child = null; }
        s.Save("switcher");
        (int taken, int closed) = (-1, -1);
        v.CloseOne += i => closed = i;
        v.Take += i => taken = i;
        s.Press("Close Files");
        Assert.Equal((1, -1), (closed, taken));
        v.Draw(items, 8, _ => (0, 0));
        Assert.Equal(["8", "9"], s.Numbers().Order());
        v.Draw([items[0]], 0, _ => (600, 1000));
        Assert.Single(v.Slots);
        Assert.True(v.Slots[0].Place.Height > v.Slots[0].Place.Width);
        v.Draw([], 0, _ => default);
        Assert.Equal("Nothing open", s.Shown());
    });

    [Fact]
    public void SmallPicturesAreCutFromTheTopLeft()
    {
        Assert.Equal(new RectI(0, 0, 1000, 500), WindowSwitcher.Crop(1000, 2000, 2));
        Assert.Equal(new RectI(0, 0, 750, 500), WindowSwitcher.Crop(2000, 500, 1.5));
    }
}

/// <summary>The Win+V panel over a history in a throwaway folder; the user's clipboard is never touched.</summary>
[Collection("WidgetTheme")]
public sealed class ClipboardViewTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
    private readonly string _dir = Directory.CreateTempSubdirectory("NotWinClips").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private Clips.ClipboardService Filled()
    {
        var s = new Clips.ClipboardService(_dir, watch: false);
        void Add(Core.Clips.ClipItem i, double minutes, bool pin = false)
        {
            s.History.Add(i with { At = Now.AddMinutes(-minutes) });
            if (pin) s.History.Pin(i, true);
        }
        Add(Core.Clips.ClipItem.OfText("GMT +5:30"), 4000, true);
        Add(Core.Clips.ClipItem.OfText("14 Harbour Lane, Unit 3"), 3000, true);
        Add(Core.Clips.ClipItem.OfText("https://fieldguide.example/slow-light"), 65);
        Add(Core.Clips.ClipItem.OfFiles([@"C:\x\Invoice-December.pdf", @"C:\x\b.pdf", @"C:\x\c.pdf"]), 21);
        Add(Core.Clips.ClipItem.OfText("git log --oneline -5"), 9);
        Add(Core.Clips.ClipItem.OfText("#D71921"), 6);
        Add(Core.Clips.ClipItem.OfText("Second note"), 2);
        Add(Core.Clips.ClipItem.OfText("The gate opens at 7. Bring the grey folder and two copies of the contract."), 0);
        if (Environment.GetEnvironmentVariable("NOTWIN_SAMPLES") is { } dir)
        {
            Directory.CreateDirectory(Path.Combine(_dir, "clips"));
            File.Copy(Path.Combine(dir, "4.jpg"), Path.Combine(_dir, "clips", "abc.png"));
            s.History.AddImage("abc", 1280, 720);
        }
        return s;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PicksFiltersPinsAndPastes(bool light) => Stand.Run(() =>
    {
        using var clips = Filled();
        var v = new Clips.ClipboardView(clips, () => Now);
        using var s = new Stand(v, Clips.ClipboardView.W, Clips.ClipboardView.H);
        s.Save("clipboard" + (light ? "-light" : ""));
        var pasted = new List<string>();
        var closed = false;
        v.Paste += (i, plain) => pasted.Add((plain ? "plain " : "") + (i.Text ?? i.Files?[0] ?? i.ImageId));
        v.Close += () => closed = true;
        s.Press("Links");
        Assert.Single(v.Items);
        Assert.Contains("fieldguide.example", s.Shown());
        s.Press("Files");
        Assert.Contains("+ 2 files", s.Shown());
        s.Press("Text");
        Assert.True(v.Press(System.Windows.Input.Key.Enter, 0, false));
        Assert.True(v.Press(System.Windows.Input.Key.D2, 0, false));
        Assert.True(v.Press(System.Windows.Input.Key.Enter, System.Windows.Input.ModifierKeys.Shift, false));
        Assert.Equal(["The gate opens at 7. Bring the grey folder and two copies of the contract.", "Second note", "plain The gate opens at 7. Bring the grey folder and two copies of the contract."], pasted);
        Assert.False(v.Press(System.Windows.Input.Key.D2, 0, true)); // a digit typed in the search
        Assert.True(v.Press(System.Windows.Input.Key.Down, 0, false));
        var picked = v.Picked!;
        Assert.NotEqual(v.Items[0], picked);
        Assert.True(v.Press(System.Windows.Input.Key.P, 0, false));
        Assert.NotEqual(picked.Pinned, v.Picked!.Pinned);
        Assert.True(v.Picked.Same(picked));
        var before = clips.History.Items.Count;
        Assert.True(v.Press(System.Windows.Input.Key.Delete, 0, false));
        Assert.Equal(before - 1, clips.History.Items.Count);
        s.Press("All");
        s.Press("Clear all but the pinned");
        Assert.All(clips.History.Items, i => Assert.True(i.Pinned));
        Assert.True(v.Press(System.Windows.Input.Key.Escape, 0, false));
        Assert.True(closed);
    }, light);
}

/// <summary>The screenshot screen over a made-up picture; the real screen and clipboard are never touched.</summary>
[Collection("WidgetTheme")]
public sealed class ShotViewTests
{
    private static BitmapSource Screen()
    {
        if (Environment.GetEnvironmentVariable("NOTWIN_SAMPLES") is { } dir)
        {
            var b = new BitmapImage();
            b.BeginInit();
            b.UriSource = new Uri(Path.Combine(dir, "2.jpg"));
            (b.DecodePixelWidth, b.DecodePixelHeight) = (1400, 900);
            b.EndInit();
            return new FormatConvertedBitmap(b, PixelFormats.Bgr32, null, 0);
        }
        var px = new byte[1400 * 900 * 4];
        for (var i = 0; i < px.Length; i++) px[i] = (byte)(i / 4 % 2 == 0 ? 0 : 200); // fine stripes: a blur must even them out
        return BitmapSource.Create(1400, 900, 96, 96, PixelFormats.Bgr32, null, px, 1400 * 4);
    }

    private static Color At(BitmapSource b, int x, int y)
    {
        var px = new byte[4];
        new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0).CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), px, 4, 0);
        return Color.FromArgb(px[3], px[2], px[1], px[0]);
    }

    private static void Drag(ShotView v, params (int X, int Y)[] way)
    {
        v.Down(new(way[0].X, way[0].Y));
        foreach (var p in way.Skip(1)) v.Over(new(p.X, p.Y));
        v.Up(new(way[^1].X, way[^1].Y));
    }

    [Fact]
    public void ChooseDrawUndoAndTake() => Stand.Run(() =>
    {
        var v = new ShotView(Screen(), 1, [new RectI(600, 200, 1100, 700), new RectI(-20, 0, 900, 880)]);
        using var s = new Stand(v, 1400, 900);
        var acts = new List<ShotAct>();
        v.Done += acts.Add;
        Assert.False(s.Button("Copy").IsEnabled);
        v.Press(System.Windows.Input.Key.Enter, 0);
        Assert.Empty(acts); // nothing chosen yet
        Drag(v, (130, 124), (500, 300), (830, 554));
        Assert.Equal(new RectI(130, 124, 830, 554), v.Cut);
        Assert.Equal(["700", "430"], s.Numbers());

        s.Press("Box");
        Drag(v, (150, 160), (380, 220));
        s.Press("Arrow");
        Drag(v, (580, 380), (400, 200));
        s.Press("Blur");
        Drag(v, (600, 440), (820, 540));
        s.Press("Marker");
        s.Press("White");
        Drag(v, (160, 480), (260, 470), (360, 485));
        Assert.Equal(4, v.Marks.All.Count);
        s.Save("shot");
        var pic = v.Picture()!;
        Assert.Equal((700, 430), (pic.PixelWidth, pic.PixelHeight));
        var red = At(pic, 135, 36); // on the box's top edge
        Assert.True(red is { R: > 190, G: < 60, A: 255 }, red.ToString());
        if (Environment.GetEnvironmentVariable("NOTWIN_SAMPLES") is null)
        {
            Assert.InRange(At(pic, 600, 380).R, 90, 110); // the stripes are gone
            Assert.InRange(At(pic, 601, 380).R, 90, 110);
        }
        s.Press("Undo");
        v.Press(System.Windows.Input.Key.Z, System.Windows.Input.ModifierKeys.Control);
        Assert.Equal(2, v.Marks.All.Count);
        v.Press(System.Windows.Input.Key.Y, System.Windows.Input.ModifierKeys.Control);
        Assert.Equal(3, v.Marks.All.Count);

        s.Press("Marker"); // put down: the region moves
        Drag(v, (300, 300), (310, 290));
        Assert.Equal(new RectI(140, 114, 840, 544), v.Cut);
        Drag(v, (840, 544), (900, 600));
        Assert.Equal(new RectI(140, 114, 900, 600), v.Cut);
        v.Press(System.Windows.Input.Key.Left, System.Windows.Input.ModifierKeys.Shift);
        Assert.Equal(130, v.Cut!.Value.Left);
        foreach (var b in new[] { "Copy text", "Send to notch Shelf", "Save", "Copy", "In 3 seconds", "Close" }) s.Press(b);
        Assert.Equal([ShotAct.Text, ShotAct.Shelf, ShotAct.Save, ShotAct.Copy, ShotAct.Later, ShotAct.Cancel], acts);
    });

    [Fact]
    public void WindowScreenAndFreehand() => Stand.Run(() =>
    {
        var v = new ShotView(Screen(), 1, [new RectI(600, 200, 1100, 700), new RectI(-20, 0, 900, 880)]);
        using var s = new Stand(v, 1400, 900);
        s.Press("Window");
        v.Over(new(700, 300));
        Assert.Equal(new RectI(600, 200, 1100, 700), v.Cut); // the one on top
        v.Over(new(100, 300));
        Assert.Equal(new RectI(0, 0, 900, 880), v.Cut); // only what is on the screen
        Drag(v, (100, 300), (100, 300));
        v.Over(new(700, 300));
        Assert.Equal(new RectI(0, 0, 900, 880), v.Cut); // clicked: it stays
        s.Press("Full screen");
        Assert.Equal(new RectI(0, 0, 1400, 900), v.Cut);
        s.Press("Freehand region");
        Assert.Null(v.Cut);
        Drag(v, (200, 200), (400, 200), (400, 400), (200, 400));
        var pic = v.Picture()!;
        Assert.InRange(pic.PixelWidth, 200, 201);
        Drag(v, (200, 200), (400, 200), (200, 400));
        pic = v.Picture()!;
        Assert.Equal(0, At(pic, 195, 195).A); // outside the line
        Assert.Equal(255, At(pic, 10, 10).A);
    });
}
