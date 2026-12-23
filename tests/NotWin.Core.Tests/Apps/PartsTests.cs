using System.Text;
using NotWin.Core.Launcher;
using NotWin.Core.Notch;
using NotWin.Core.Switcher;
using NotWin.Core.Tasks;
using NotWin.Core.Texts;
using NotWin.Core.Viewer;

namespace NotWin.Core.Tests.Apps;

public class PartsTests
{
    // ---- keys

    private const uint Tab = 9, Alt = 0xA4, Esc = 0x1B, Del = 0x2E;
    private readonly HashSet<uint> _down = [];
    private SwitcherKeys Keys() => new(_down.Contains) { Enabled = true };

    [Fact]
    public void AltTabOpensGoesOnAndTakes()
    {
        var k = Keys();
        _down.Add(0x12);
        Assert.Equal(new SwitchVerdict(true, SwitchDo.Next), k.OnKey(Tab, true, false));
        Assert.True(k.OnKey(Tab, false, false).Swallow);
        _down.Add(0x10);
        Assert.Equal(SwitchDo.Previous, k.OnKey(Tab, true, false).Do);
        var up = k.OnKey(Alt, false, false);
        Assert.Equal(new SwitchVerdict(false, SwitchDo.Take, Mask: true), up); // Alt itself always reaches Windows
        Assert.False(k.Open);
        Assert.Equal(default, k.OnKey(Alt, false, false));
    }

    [Fact]
    public void WhileOpenKeysAreHeldBackAndEscLeaves()
    {
        var k = Keys();
        _down.Add(0x12);
        k.OnKey(Tab, true, false);
        Assert.Equal(new SwitchVerdict(true, SwitchDo.Pick, 3), k.OnKey(0x33, true, false));
        Assert.False(k.Open);
        k.OnKey(Tab, true, false);
        Assert.Equal(SwitchDo.Close, k.OnKey(Del, true, false).Do);
        Assert.Equal(new SwitchVerdict(true), k.OnKey(0x41, true, false));
        Assert.False(k.OnKey(0xAF, true, false).Swallow); // volume keys still work
        Assert.Equal(SwitchDo.Leave, k.OnKey(Esc, true, false).Do);
        Assert.True(k.OnKey(Esc, false, false).Swallow);
        Assert.True(k.OnKey(Alt, false, false) is { Do: SwitchDo.Nothing, Mask: true });
    }

    [Fact]
    public void CtrlAltTabStaysAndOffIsWindowsOwn()
    {
        var k = Keys();
        _down.UnionWith([0x12u, 0x11u]);
        Assert.True(k.OnKey(Tab, true, false).Stays);
        Assert.Equal(SwitchDo.Nothing, k.OnKey(Alt, false, false).Do);
        Assert.True(k.Open);
        Assert.Equal(SwitchDo.Take, k.OnKey(0x0D, true, false).Do);
        k.Enabled = false;
        Assert.Equal(default, k.OnKey(Tab, true, false));
        k.Enabled = true;
        _down.Clear();
        Assert.Equal(default, k.OnKey(Tab, true, false)); // Tab alone
        _down.UnionWith([0x12u, 0x5Bu]);
        Assert.Equal(default, k.OnKey(Tab, true, false)); // Win+Tab
    }

    [Fact]
    public void VolumeAndTaskKeys()
    {
        var k = new ShellKeys(_down.Contains);
        Assert.Equal(default, k.OnKey(0xAF, true));
        k.Volume = k.Tasks = true;
        Assert.Equal((true, VolumeKey.Up, false, false), k.OnKey(0xAF, true));
        Assert.Equal((true, VolumeKey.None, false, false), k.OnKey(0xAF, false));
        Assert.Equal(default, k.OnKey(Esc, true));
        _down.UnionWith([0x10u, 0x11u]);
        Assert.Equal((true, VolumeKey.None, true, false), k.OnKey(Esc, true));
        Assert.Equal((true, VolumeKey.None, false, false), k.OnKey(Esc, true)); // held down: once
        Assert.True(k.OnKey(Esc, false).Swallow);
        Assert.Equal(default, k.OnKey(Esc, false));
        _down.Clear();
        Assert.Equal(default, k.OnKey(0x2C, true));
        k.Print = true;
        Assert.True(k.OnKey(0x2C, true) is { Swallow: true, Shot: true });
        Assert.True(k.OnKey(0x2C, false).Swallow);
        _down.Add(0x12);
        Assert.Equal(default, k.OnKey(0x2C, true)); // Alt+Print Screen is Windows' own
    }

    [Fact]
    public void WinVAndWinShiftSOnlyWhenOurs()
    {
        const uint win = 0x5B, shift = 0xA0, v = 0x56, s = 0x53;
        var d = new LoneWinDetector();
        d.OnKey(win, true, false);
        Assert.False(d.OnKey(v, true, false).Swallow);
        d = new LoneWinDetector { ClipboardKey = true, ShotKey = true };
        d.OnKey(win, true, false);
        Assert.True(d.OnKey(v, true, false) is { Swallow: true, OpenClipboard: true, OpenPanel: false });
        Assert.False(d.OnKey(s, true, false).Swallow); // Win+S is Windows' search
        d.OnKey(s, false, false);
        d.OnKey(shift, true, false);
        Assert.True(d.OnKey(s, true, false) is { Swallow: true, OpenShot: true });
        Assert.True(d.OnKey(win, false, false) is { InjectMaskFirst: true, OpenLauncher: false });
    }

    [Fact]
    public void LevelShowsAboveNotificationsAndInFullScreenThenGoes()
    {
        var m = new NotchStateMachine();
        var t = DateTimeOffset.UnixEpoch;
        m.SetFullscreen(true);
        m.LevelChanged(t);
        Assert.Equal(NotchState.Level, m.StateAt(t));
        Assert.Equal(t + NotchStateMachine.LevelTime, m.NextChangeAt(t));
        Assert.Equal(NotchState.Hidden, m.StateAt(t + NotchStateMachine.LevelTime));
    }

    // ---- switcher

    [Fact]
    public void LastUsedFirstAndRound()
    {
        var o = new WindowOrder();
        foreach (nint w in new nint[] { 3, 1, 2 }) o.Used(w);
        Assert.Equal([2, 1, 3, 9, 8], o.Sort<nint>([9, 1, 3, 8, 2], w => w));
        Assert.Equal((1, 0, 4, -1), (WindowOrder.Step(0, 1, 5), WindowOrder.Step(4, 1, 5), WindowOrder.Step(0, -1, 5), WindowOrder.Step(0, 1, 0)));
        Assert.Equal((760, 427.5), WindowOrder.Fit(1920, 1080, 760, 500));
        Assert.Equal((300, 200), WindowOrder.Fit(300, 200, 760, 500));
    }

    // ---- text

    public static TheoryData<byte[], string, string, string> Files => new()
    {
        { "a\nb"u8.ToArray(), "a\r\nb", "UTF-8", "\n" },
        { [0xEF, 0xBB, 0xBF, (byte)'a', 13, 10], "a\r\n", "UTF-8 with BOM", "\r\n" },
        { [0xFF, 0xFE, (byte)'a', 0, 13, 0], "a\r\n", "UTF-16 LE", "\r" },
        { [0xFE, 0xFF, 0, (byte)'a'], "a", "UTF-16 BE", "\r\n" },
        { [], "", "UTF-8", "\r\n" },
    };

    [Theory]
    [MemberData(nameof(Files))]
    public void AFileComesBackByteForByte(byte[] b, string text, string code, string end)
    {
        var (t, form) = TextFile.Read(b);
        Assert.Equal((text, new TextForm(code, end)), (t, form));
        Assert.Equal(b, TextFile.Write(t, form));
    }

    [Fact]
    public void OldFilesAreAnsiAndSayWhatDoesNotFit()
    {
        var (t, form) = TextFile.Read([(byte)'n', 0xE9, (byte)'e']);
        Assert.Equal("ANSI", form.Code);
        Assert.Equal(3, t.Length);
        Assert.False(TextFile.Fits("日本", form));
        Assert.True(TextFile.Fits("日本", TextForm.New));
    }

    [Fact]
    public void Facts()
    {
        Assert.Equal(5, TextFacts.Words("Don't stop - it's a well-made"));
        Assert.Equal((2, 3), TextFacts.At("ab\r\ncde", 6));
        Assert.Equal((1, 1), TextFacts.At("", 0));
        Assert.Equal("Plans", TextFacts.Title("\r\n  Plans \r\nmore"));
        Assert.Equal([0, 4, 9], TextFacts.Find("the The other", "the", false));
        Assert.Equal([0, 4], TextFacts.Find("the The other", "the", false, true));
        Assert.Equal([4], TextFacts.Find("the The other", "The", true));
        Assert.Equal("a a other", TextFacts.Replace("the The other", "the", "a", false, true));
        Assert.Empty(TextFacts.Find("x", "", false));
    }

    // ---- video

    [Fact]
    public void Srt()
    {
        var s = Subtitles.Read("1\r\n00:00:01,500 --> 00:00:03,000\r\n<i>Hello</i>\r\nthere\r\n\r\n2\n00:00:04.0 --> 00:00:05.25 line:0\nBye\n");
        Assert.Equal(2, s.Count);
        Assert.Equal("Hello\nthere", Subtitles.At(s, TimeSpan.FromSeconds(2)));
        Assert.Equal("", Subtitles.At(s, TimeSpan.FromSeconds(3)));
        Assert.Equal("Bye", Subtitles.At(s, TimeSpan.FromSeconds(5.2)));
        Assert.Equal(["1:05", "1:01:05", "0:00"], new[] { 65, 3665, 0 }.Select(n => ViewerFiles.Clock(TimeSpan.FromSeconds(n))));
    }

    // ---- processes

    private static ProcessReading P(int id, int parent, string name, long cpu = 0, long mem = 0, long disk = 0, long started = 1) => new(id, parent, name, cpu, mem, disk, started, 1);

    [Fact]
    public void SharesAreOfTheWholeProcessorAndReusedIdsStartOver()
    {
        var t = new ProcessTable();
        Assert.All(t.Next([P(1, 0, "a", 500), P(2, 0, "b", 900)], 1000, 4), r => Assert.Equal(0, r.Cpu));
        var rows = t.Next([P(1, 0, "a", 500 + 20_000_000, disk: 4096), P(2, 0, "b", 100, started: 9)], 1000 + 20_000_000, 4);
        Assert.Equal((25, 2048), (rows[0].Cpu, rows[0].Disk));
        Assert.Equal(0, rows[1].Cpu);
    }

    [Fact]
    public void AnAppTakesInItsOwnHelpersOnly()
    {
        ProcessRow R(int id, int parent, string name, long mem) => new(id, parent, name, 1, mem, 0, 1, 1);
        var rows = new[] { R(0, 0, "idle", 0), R(10, 1, "explorer.exe", 5), R(20, 10, "chrome.exe", 10), R(21, 20, "chrome.exe", 20), R(22, 21, "chrome.exe", 30), R(30, 10, "svc.exe", 7), R(40, 20, "game.exe", 9) };
        var apps = ProcessTable.Apps(rows, [(20, "chrome", "Chrome"), (20, "chrome", "Chrome"), (10, "explorer", "Files")], out var rest);
        var chrome = apps.Single(a => a.Key == "chrome");
        Assert.Equal((60, 3, "2 windows"), (chrome.Memory, chrome.Cpu, chrome.Says));
        Assert.Equal([20, 21, 22], chrome.Ids);
        Assert.Equal([10], apps.Single(a => a.Key == "explorer").Ids);
        Assert.Equal((16, "2 processes"), (rest.Memory, rest.Says));
        Assert.Equal(["1.5 GB", "3 MB", "2 KB", "0 KB"], new double[] { 1.5 * (1 << 30), 3 << 20, 2048, 10 }.Select(ProcessTable.Size));
    }
}

public class LevelCardTests
{
    [Fact]
    public void NamesAndSteps()
    {
        Assert.Equal("Headphones", LevelCard.ShortName("Headphones (WH-1000XM4)"));
        Assert.Equal("(odd)", LevelCard.ShortName("(odd)"));
        Assert.True(LevelCard.IsWorn("Galaxy Buds"));
        var s = new BrightnessSteps();
        var t = DateTimeOffset.UnixEpoch;
        Assert.Null(s.Last);
        Assert.False(s.IsKey(50, t)); // the first reading is no change
        Assert.Equal(50, s.Last); // what a press at the end of the scale shows
        Assert.True(s.IsKey(60, t));
        Assert.False(s.IsKey(61, t)); // the light sensor
        s.Quiet(t.AddSeconds(3));
        Assert.False(s.IsKey(30, t.AddSeconds(1)));
        Assert.True(s.IsKey(40, t.AddSeconds(4)));
    }
}

public class RegionGripTests
{
    private static readonly RectI R = new(100, 100, 300, 200), All = new(0, 0, 1000, 800);

    [Fact]
    public void HoldAndPull()
    {
        Assert.Equal(Core.Tools.Grip.Inside, Core.Tools.RegionGrip.At(R, new(200, 150), 8));
        Assert.Equal(Core.Tools.Grip.Left | Core.Tools.Grip.Top, Core.Tools.RegionGrip.At(R, new(96, 104), 8));
        Assert.Equal(Core.Tools.Grip.Right, Core.Tools.RegionGrip.At(R, new(303, 150), 8));
        Assert.Equal(Core.Tools.Grip.None, Core.Tools.RegionGrip.At(R, new(320, 150), 8));
        Assert.Equal(new RectI(0, 700, 200, 800), Core.Tools.RegionGrip.Pull(R, Core.Tools.Grip.Inside, -500, 5000, All));
        Assert.Equal(new RectI(100, 100, 350, 220), Core.Tools.RegionGrip.Pull(R, Core.Tools.Grip.Right | Core.Tools.Grip.Bottom, 50, 20, All));
        Assert.Equal(new RectI(300, 100, 400, 200), Core.Tools.RegionGrip.Pull(R, Core.Tools.Grip.Left, 300, 0, All)); // pulled past the other edge
        Assert.Equal(R, Core.Tools.RegionGrip.Pull(R, Core.Tools.Grip.Left, 199, 0, All)); // too small: stays
    }
}
