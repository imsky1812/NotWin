using System.IO;
using System.Windows;
using System.Windows.Input;
using NotWin.Apps;
using NotWin.Apps.Calc;
using NotWin.Apps.Notes;
using NotWin.Apps.Photos;
using NotWin.Apps.Tasks;
using NotWin.Core.Tasks;
using NotWin.Native;

namespace NotWin.Tests;

/// <summary>NotWin's own programs, laid out without a window; what they remember goes to a throwaway folder.</summary>
[Collection("WidgetTheme")]
public sealed class CalculatorViewTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("NotWinApps").FullName;
    public CalculatorViewTests() => Remembered.Folder = _dir;
    public void Dispose() => Directory.Delete(_dir, true);

    private static Stand Show(AppView v) => new(v, v.Start.Width, v.Start.Height);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Standard(bool light) => Stand.Run(() =>
    {
        var v = new CalculatorView();
        using var s = Show(v);
        foreach (var k in "1 2 4 8 Multiply 1 Point 1 8 Equals".Split(' ')) s.Press(k);
        Assert.Equal(["1472.64"], s.Numbers());
        Assert.Contains("1248 × 1.18", s.Shown());
        s.Save("calc" + (light ? "-light" : ""));
        Assert.False(s.Button("Memory recall").IsEnabled);
        s.Press("Memory add");
        s.Press("Clear");
        s.Press("Memory recall");
        Assert.Equal(["1472.64"], s.Numbers());
        foreach (var c in "*2=") v.Type(c.ToString());
        Assert.Equal(["2945.28"], s.Numbers());
        v.Hot(Key.H, ModifierKeys.Control, false);
        s.Save("calc-history" + (light ? "-light" : ""));
        s.Press("1248 × 1.18 = 1472.64");
        Assert.Equal(["1472.64"], s.Numbers());
        s.Press("Square root");
        Assert.Equal("38.3750", Math.Round(double.Parse(s.Numbers()[0]), 4).ToString("0.0000"));
        v.PasteText("10+5");
        Assert.Equal(["15"], s.Numbers());
        v.Open(["200+10%"]);
        Assert.Equal(["220"], s.Numbers());
    }, light);

    [Fact]
    public void ScientificKeepsTheOrder() => Stand.Run(() =>
    {
        var v = new CalculatorView();
        using var s = Show(v);
        v.Use(CalcMode.Scientific);
        foreach (var k in "2 Plus 3 Multiply ( 4 Minus 1 )".Split(' ')) s.Press(k);
        Assert.Equal(["11"], s.Numbers()); // as it is typed
        s.Press("Equals");
        s.Press("Square");
        s.Press("Equals");
        Assert.Equal(["121"], s.Numbers());
        s.Save("calc-scientific");
        s.Press("sin");
        Assert.Contains("sin(", s.Shown());
        s.Press("3"); s.Press("0"); s.Press(")");
        Assert.Equal(["0.5"], s.Numbers());
        s.Press("Backspace"); s.Press("Backspace"); s.Press("Backspace");
        Assert.Contains("sin(", s.Shown());
        s.Press("Backspace");
        Assert.Equal(["0"], s.Numbers());
        s.Press("Second functions");
        s.Press("asin"); s.Press("1"); s.Press("Equals");
        Assert.Equal(["90"], s.Numbers());
        s.Press("Angles");
        Assert.Contains("RAD", s.Shown());
        Assert.Equal(CalcMode.Scientific, new CalculatorView().Mode); // remembered
    });

    [Fact]
    public void ProgrammerShowsAllBases() => Stand.Run(() =>
    {
        var v = new CalculatorView();
        using var s = Show(v);
        v.Use(CalcMode.Programmer);
        Assert.False(s.Button("A").IsEnabled);
        s.Press("HEX");
        foreach (var k in "9 F F 6".Split(' ')) s.Press(k);
        Assert.Contains("40,950", s.Shown());
        Assert.Contains("1001 1111 1111 0110", s.Shown());
        s.Save("calc-programmer");
        s.Press("AND"); s.Press("F"); s.Press("Equals");
        Assert.Contains("|DEC|6|", s.Shown());
        s.Press("Word size");
        Assert.Contains("DWORD", s.Shown());
        s.Press("Clear");
        Assert.Contains("|DEC|0|", s.Shown());
    });

    [Fact]
    public void CurrencyFromTheBankAndFromBefore() => Stand.Run(() =>
    {
        const string list = "<Envelope><Cube><Cube time='2026-12-22'><Cube currency='USD' rate='1.25'/><Cube currency='INR' rate='100'/></Cube></Cube></Envelope>";
        var was = CalculatorView.AskBank;
        try
        {
            var asked = 0;
            CalculatorView.AskBank = () => { asked++; return Task.FromResult(list); };
            var v = new CalculatorView();
            using var s = Show(v);
            {
                v.Use(CalcMode.Converter);
                v.Convert("currency", "USD", "INR");
                Stand.Wait(() => s.Shown().Contains("22 December 2026"));
                foreach (var k in "2 5".Split(' ')) s.Press(k);
                Assert.Equal(["125", "10000"], s.Numbers());
                s.Save("calc-currency");
                s.Press("Swap");
                Assert.Equal(["125", "1.56"], s.Numbers());
            }
            CalculatorView.AskBank = () => throw new System.Net.Http.HttpRequestException();
            var again = new CalculatorView();
            using var t = Show(again);
            again.Use(CalcMode.Converter);
            again.Convert("currency", null, null);
            Assert.Equal(["1", "0.0125"], t.Numbers()); // kept: nothing was asked, and the pair is remembered
            Assert.Equal(1, asked);
        }
        finally { CalculatorView.AskBank = was; }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Graphs(bool light) => Stand.Run(() =>
    {
        var v = new CalculatorView();
        using var s = Show(v);
        v.Use(CalcMode.Graphs);
        System.Windows.Controls.TextBox Field(int n) => Stand.All<System.Windows.Controls.TextBox>(v).First(t => System.Windows.Automation.AutomationProperties.GetName(t) == "Function " + n);
        Assert.Equal("sin(x)", Field(1).Text);
        Field(1).Text = "3sin(x";
        Field(1).CaretIndex = 6;
        s.Press("Type )");
        Field(2).Text = "x^2/4 - 3";
        Field(3).Text = "tan(x";
        var g = Stand.All<Graph>(v).Single();
        v.UpdateLayout();
        g.Over(new(g.ActualWidth / 2, 50));
        Assert.Contains("x 0", s.Shown());
        Assert.Contains("|-3|", s.Shown());
        s.Save("calc-graphs" + (light ? "-light" : ""));
        g.Over(null);
        Field(2).Text = "nonsense(x)";
        Assert.Null(g.Curves[1]);
        Assert.NotNull(g.Curves[0]);
        s.Press("Zoom in");
        Assert.True(g.Across < 20);
        s.Press("Back to the middle");
        Assert.Equal(20, g.Across);
        v.Use(CalcMode.Standard);
        Assert.Equal("3sin(x)", ((Func<string>)(() => { var w = new CalculatorView(); w.Use(CalcMode.Graphs, false); return Stand.All<System.Windows.Controls.TextBox>(w).First().Text; }))());
    }, light);

    [Fact]
    public void ConverterAndDates() => Stand.Run(() =>
    {
        var v = new CalculatorView();
        using var s = Show(v);
        v.Use(CalcMode.Converter);
        foreach (var k in "2 4 8".Split(' ')) s.Press(k);
        Assert.Equal(["1248", "1.248"], s.Numbers());
        s.Save("calc-converter");
        s.Press("Swap");
        Assert.Equal(["1248", "1248000"], s.Numbers());
        v.Use(CalcMode.Dates);
        s.Press("To a day later"); s.Press("To a day later");
        Assert.Equal(["2"], s.Numbers());
        Assert.Contains("2 days", s.Shown());
        s.Save("calc-dates");
        s.Press("Add or take away");
        s.Press("More months");
        Assert.Equal([DateTime.Today.AddMonths(1).ToString("dd.MM.yyyy")], s.Numbers());
    });
}

[Collection("WidgetTheme")]
public sealed class NotepadViewTests : IDisposable
{
    private const string Plan = "December plan\r\n\r\nFinish the Files window and try it on real folders for two days.\r\n\r\nCall the printer about the matte stock. Ask for the 300 g sample, not the 250.\r\n\r\nThings to bring on Friday:\r\n\r\n- grey folder\r\n- two copies of the contract\r\n- charger\r\n\r\nThen nothing until the 2nd.";
    private readonly string _dir = Directory.CreateTempSubdirectory("NotWinApps").FullName;
    public NotepadViewTests() => Remembered.Folder = Path.Combine(_dir, "state");
    public void Dispose() => Directory.Delete(_dir, true);
    private string File_(string name, string text) { var p = Path.Combine(_dir, name); File.WriteAllText(p, text); return p; }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANoteAsInTheMockup(bool light) => Stand.Run(() =>
    {
        var v = new NotepadView();
        using var s = new Stand(v, 1000, 800);
        v.Open([File_("December plan.txt", Plan), File_("Shopping.txt", "milk")]);
        v.Hot(Key.N, ModifierKeys.Control);
        v.Editor.Insert("x");
        v.Turn(0);
        Assert.IsType<NoteEditor>(v.Editor);
        Assert.Equal(Plan, v.Editor.Text);
        v.Editor.Select(Plan.Length, 0);
        v.Finder(false);
        Stand.All<System.Windows.Controls.TextBox>(v).First(t => System.Windows.Automation.AutomationProperties.GetName(t) == "Find").Text = "charger";
        Assert.Equal("charger", v.Editor.Selected);
        Assert.Contains("1 of 1", s.Shown());
        Assert.Contains("Saved", s.Shown());
        Assert.Equal(["49"], s.Numbers());
        s.Save("notepad" + (light ? "-light" : ""));
    }, light);

    [Theory]
    [InlineData(".txt")]
    [InlineData(".cs")]
    public void EditingKeepsThePlainText(string kind) => Stand.Run(() =>
    {
        var v = new NotepadView();
        using var s = new Stand(v, 1000, 800);
        v.Open([File_("a" + kind, "one\r\ntwo\r\nthree")]);
        Assert.Equal(kind == ".txt", v.Editor is NoteEditor);
        foreach (var at in new[] { 0, 2, 3, 5, 8, 10, 15 }) { v.Editor.Select(at, 0); Assert.Equal(at, v.Editor.Start); }
        v.Editor.Select(2, 5);
        Assert.Equal("e\r\ntw", v.Editor.Selected);
        v.Editor.Insert("X\r\nY");
        Assert.Equal("onX\r\nYo\r\nthree", v.Now.Text);
        Assert.Equal(6, v.Editor.Start);
        Assert.True(v.Now.Unsaved);
        v.Undo();
        Assert.Equal("one\r\ntwo\r\nthree", v.Editor.Text);
        Assert.False(v.Now.Unsaved);
        v.Redo();
        Assert.Equal("onX\r\nYo\r\nthree", v.Editor.Text);
        v.ToLine(3);
        Assert.Equal(9, v.Editor.Start);
        Assert.Contains("Line 3, column 1", s.Shown());
        System.Windows.Documents.EditingCommands.EnterParagraphBreak.Execute(null, v.Editor.Box); // the Enter key itself
        Assert.Equal("onX\r\nYo\r\n\r\nthree", v.Now.Text);
        System.Windows.Documents.EditingCommands.Backspace.Execute(null, v.Editor.Box);
        Assert.Equal("onX\r\nYo\r\nthree", v.Now.Text);
    });

    [Fact]
    public void FindGoesRoundAndReplaceAllIsOneStep() => Stand.Run(() =>
    {
        var v = new NotepadView();
        using var s = new Stand(v, 1000, 800);
        v.Editor.Insert("cat Cat concat");
        v.Finder(true);
        System.Windows.Controls.TextBox Field(string n) => Stand.All<System.Windows.Controls.TextBox>(v).First(t => System.Windows.Automation.AutomationProperties.GetName(t) == n);
        Field("Find").Text = "cat";
        Assert.Contains("1 of 3", s.Shown());
        v.Seek(1); v.Seek(1);
        Assert.Equal(11, v.Editor.Start);
        v.Seek(1);
        Assert.Equal(0, v.Editor.Start);
        v.Seek(-1);
        Assert.Equal(11, v.Editor.Start);
        s.Press("Whole words");
        Assert.Contains("of 2", s.Shown());
        Field("Replace with").Text = "dog";
        s.Save("notepad-replace");
        s.Press("Replace all");
        Assert.Equal("dog dog concat", v.Now.Text);
        v.Undo();
        Assert.Equal("cat Cat concat", v.Now.Text);
    });

    [Fact]
    public void SavesAndComesBack() => Stand.Run(() =>
    {
        var to = Path.Combine(_dir, "new.txt");
        var v = new NotepadView { PickSave = _ => to };
        using (var s = new Stand(v, 1000, 800))
        {
            v.Editor.Insert("héllo");
            Assert.True(v.Save(v.Now).Result);
            Assert.Equal("héllo", File.ReadAllText(to));
            Assert.Contains("Saved", s.Shown());
            v.Editor.Insert("!");
            v.Hot(Key.N, ModifierKeys.Control);
            v.Editor.Insert("never saved");
            v.Closed();
        }
        Assert.Equal("héllo", File.ReadAllText(to)); // closing writes no file
        var again = new NotepadView();
        Assert.Equal(["héllo!", "never saved"], again.Pages.Select(p => p.Text));
        Assert.All(again.Pages, p => Assert.True(p.Unsaved));
        again.Closed();
    });

    [Fact]
    public void ClosingATabAsks() => Stand.Run(() =>
    {
        var v = new NotepadView();
        using var s = new Stand(v, 1000, 800);
        v.Editor.Insert("words");
        _ = v.Shut(v.Now);
        Assert.Contains("Save changes?", s.Shown());
        s.Press("Cancel");
        Assert.Equal("words", v.Now.Text);
        _ = v.Shut(v.Now);
        s.Press("Don't save");
        Assert.Equal("", v.Now.Text);
        v.Closed();
    });
}

[Collection("WidgetTheme")]
public sealed class TasksViewTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("NotWinApps").FullName;
    public TasksViewTests() => Remembered.Folder = _dir;
    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class Hands : TasksHands
    {
        public List<int> Ended { get; } = [];
        public List<int> Raised { get; } = [];
        public List<StartupItem> Items { get; } = [new("Music", "Music", @"C:\x\music.exe", "You", "A Company", true, "k", false), new("Updater", "Updater", "", "Everyone", "B", false, "k", true)];
        public override int? End(ProcessLine p) { if (p.Id == 50) return 5; lock (Ended) Ended.Add(p.Id); return null; }
        public override bool EndElevated(IReadOnlyList<int> ids) { Raised.AddRange(ids); return true; }
        public override bool IsCritical(int id) => id == 4;
        public override List<StartupItem> Startup() => [.. Items];
        public override bool Set(StartupItem i, bool on) { if (i.Everyone) return false; Items[Items.IndexOf(i)] = i with { On = on }; return true; }
        public override List<ServiceRow> Services() => [new("Spooler", "Print Spooler", 4, 60), new("Fax", "Fax", 1, 0)];
        public Task? OtherNetworks; // held back until this ends
        public override async Task<Dictionary<string, (double Down, double Up)>> Traffic(TimeSpan back, bool everyNetwork)
        {
            var all = Figures;
            if (!everyNetwork) return all;
            if (OtherNetworks is { } t) await t;
            all[@"C:\x\elsewhere.exe"] = (700 << 20, 1 << 20);
            return all;
        }
        private static Dictionary<string, (double, double)> Figures =>
            (new Dictionary<string, (double, double)> { [@"C:\x\browser.exe"] = (48 << 20, 3 << 20), [@"C:\x\music.exe"] = (9 << 20, 200 << 10), ["System"] = (2 << 20, 1 << 20) });
        public bool Forgot;
        public override void ForgetUse() => Forgot = true;
        public override AppUseFile? Use() => Forgot ? null : new()
        {
            Since = new(2026, 12, 1), StartAt = new(2026, 12, 23, 8, 2, 0), Start = new() { [@"C:\x\music.exe"] = new(2.4, 40 << 20) },
            Days = new() { [DateTime.Today.ToString("yyyy-MM-dd")] = new() { [@"C:\x\browser.exe"] = 4210, [@"C:\x\render.exe"] = 940, ["System"] = 610 }, [DateTime.Today.AddDays(-3).ToString("yyyy-MM-dd")] = new() { [@"C:\x\render.exe"] = 9000 } },
        };
        public override bool Service(string name, string what) => throw new InvalidOperationException();
    }

    private static readonly MachineFacts Facts = new("AMD Ryzen 7 7840HS", 3.8, new(1, 8, 16, 512 << 10, 8 << 20, 16 << 20, true), new(2, 2, 5600, "SODIMM"), [("AMD Radeon 780M", "31.0.24002", 4L << 30)]);

    private static MachineNow Now(double cpu) => new()
    {
        Cpu = cpu, Ghz = 3.4, Memory = new(16L << 30, (long)(6.8 * (1L << 30)), 12L << 30, 20L << 30, 3L << 30, 500 << 20, 300 << 20, 100000, 214, 3000), Graphics = 23, Up = TimeSpan.FromMinutes(374),
        Disks = [new("0 C:", 4, 1 << 20, 0)], Nets = [new("Wi-Fi", "Wi-Fi", "192.168.1.2", 866_000_000, 1e6, 2e5)], EachCore = [.. Enumerable.Range(0, 16).Select(i => i * 6.0)], Engines = [("3D", 23)],
        Apps =
        [
            new(new("b", "Browser", "14 windows", 12, (long)(2.8 * (1L << 30)), 0, [10, 11]), "", 0, false), new(new("e", "Editor", "2 windows", 8, (long)(1.6 * (1L << 30)), 0, [20]), "", 0, false),
            new(new("r", "Render queue", "", 31, (long)(1.2 * (1L << 30)), 0, [30]), "", 0, true), new(new("m", "Music", "", 2, 410 << 20, 0, [50]), "", 0, false),
        ],
        Rest = new("", "Windows and background", "62 processes", 3, (long)(2.1 * (1L << 30)), 0, []),
        Processes = [new(10, 1, "Browser", @"C:\x\browser.exe", 12, 1L << 30, 0, 5, 40, false), new(30, 2, "Render queue", "", 31, 1L << 30, 5e6, 0, 9, false), new(4, 3, "System", "", 1, 1 << 20, 0, 0, 200, true), new(50, 4, "Music", @"C:\x\music.exe", 2, 410 << 20, 0, 0, 20, false)],
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AppsAsInTheMockup(bool light) => Stand.Run(() =>
    {
        var hands = new Hands();
        var v = new TasksView(() => Now(57), Facts, hands);
        using var s = new Stand(v, 1300, 820);
        v.Closed(); // the clock stands still
        Stand.Settle();
        for (var i = 0; i < 58; i++) v.Take(Now(20 + 25 * Math.Sin(i / 4.0) + (i > 40 ? 20 : 0)));
        v.Take(Now(57));
        v.Hot(Key.Down, ModifierKeys.None, false); v.Hot(Key.Down, ModifierKeys.None, false); v.Hot(Key.Down, ModifierKeys.None, false);
        _ = v.TrafficNow();
        Stand.Wait(() => s.Shown().Contains("51 MB"));
        s.Save("tasks" + (light ? "-light" : ""));
        Assert.Equal(["6:14", "57%", "9.2", "23", "4"], s.Numbers());
        Assert.Contains("3.4 GHz", s.Shown());
        Assert.Contains("51 MB", s.Shown()); // the browser's
        Assert.Contains("3.0 MB", s.Shown()); // no window's: Windows itself
        Assert.Contains("not responding", s.Shown());
        v.Hot(Key.Delete, ModifierKeys.None, false);
        Stand.Wait(() => hands.Ended.Count > 0);
        Assert.Equal([30], hands.Ended);
        s.Press("Sort by name");
        Assert.Matches("Music.*Render queue.*Editor.*Browser|Browser.*Editor.*Music.*Render queue", s.Shown());
    }, light);

    [Fact]
    public void EndingAsksWhenItMust() => Stand.Run(() =>
    {
        var hands = new Hands();
        var v = new TasksView(() => Now(57), Facts, hands);
        using var s = new Stand(v, 1300, 820);
        v.Closed();
        v.Take(Now(57));
        _ = v.End("System", [4]);
        Assert.Contains("The PC would stop at once", s.Shown());
        s.Press("OK");
        Assert.Empty(hands.Ended);
        _ = v.End("Music", [50]);
        Stand.Wait(() => v.Busy);
        s.Press("Ask Windows");
        Stand.Wait(() => hands.Raised.Count > 0);
        Assert.Equal([50], hands.Raised);
    });

    [Fact]
    public void HistoryShowsThisNetworkBeforeTheOthersAnswer() => Stand.Run(() =>
    {
        var rest = new TaskCompletionSource();
        var v = new TasksView(() => Now(57), Facts, new Hands { OtherNetworks = rest.Task });
        using var s = new Stand(v, 1300, 820);
        v.Closed();
        v.Take(Now(57));
        s.Press("History");
        Stand.Wait(() => s.Shown().Contains("browser"));
        Assert.Contains("Adding the other networks", s.Shown());
        Assert.DoesNotContain("elsewhere", s.Shown());
        rest.SetResult();
        Stand.Wait(() => s.Shown().Contains("elsewhere"));
        Assert.DoesNotContain("Adding the other networks", s.Shown());
    });

    [Fact]
    public void TheOtherPages() => Stand.Run(() =>
    {
        var hands = new Hands();
        var v = new TasksView(() => Now(57), Facts, hands);
        using var s = new Stand(v, 1300, 820);
        v.Closed();
        for (var i = 0; i < 30; i++) v.Take(Now(20 + 25 * Math.Sin(i / 4.0)));
        s.Press("Hardware"); Stand.Settle(); v.Take(Now(57)); s.Save("tasks-hardware");
        Assert.Contains("5600 MT/s", s.Shown());
        Assert.Contains("192.168.1.2", s.Shown());
        s.Press("Everything"); s.Save("tasks-everything");
        Assert.Contains("4 processes", s.Shown());
        s.Press("Startup"); s.Save("tasks-startup");
        Assert.Contains("1 of 2 start with Windows", s.Shown());
        Assert.Contains("|High|", s.Shown());
        Assert.Contains("23 December", s.Shown());
        s.Press("Music on");
        Stand.Wait(() => !hands.Items[0].On);
        Stand.Settle();
        Assert.Contains("0 of 2", s.Shown());
        s.Press("Updater off");
        Stand.Wait(() => v.Busy);
        Assert.Contains("It stays as it was", s.Shown());
        s.Press("OK");
        s.Press("Services"); s.Save("tasks-services");
        Assert.Contains("Print Spooler", s.Shown());
        s.Press("Run"); s.Save("tasks-run");
        Assert.Contains("As administrator", s.Shown());
    });

    [Fact]
    public void HistoryAddsUpTheDays() => Stand.Run(() =>
    {
        var hands = new Hands();
        var v = new TasksView(() => Now(57), Facts, hands);
        using var s = new Stand(v, 1300, 820);
        v.Closed();
        v.Take(Now(57));
        s.Press("History");
        Stand.Wait(() => s.Shown().Contains("render"));
        s.Save("tasks-history");
        Assert.Contains("2 h 45 min", s.Shown()); // 9940 s in seven days
        Assert.Contains("1 h 10 min", s.Shown());
        Assert.Contains("48 MB", s.Shown());
        Assert.Contains("1 December", s.Shown());
        s.Press("Today");
        Stand.Wait(() => s.Shown().Contains("15 min 40 s"));
        s.Press("Sort by received");
        Stand.Wait(() => s.Shown().Contains("browser"));
        s.Press("Clear the processor times");
        s.Press("Clear");
        Stand.Wait(() => hands.Forgot);
    });

    /// <summary>The readers against this PC: read only.</summary>
    [Fact]
    public void ReadsThisPc() => Stand.Run(() =>
    {
        using var r = new Reader();
        r.Look();
        Thread.Sleep(1100);
        var n = r.Look();
        Assert.InRange(n.Cpu, 0, 100);
        Assert.InRange(n.Ghz, 0.1, 8);
        Assert.InRange(n.Used, 0.05, 1);
        Assert.Equal(Environment.ProcessorCount, n.EachCore.Count);
        Assert.NotEmpty(n.Disks);
        Assert.Contains(n.Processes, p => p.Id == Environment.ProcessId && p.Memory > 1 << 20);
        Assert.True(n.Processes.Sum(p => p.Cpu) <= 101);
        Assert.NotEmpty(new TasksHands().Services());
        Assert.InRange(r.Facts.Cores.Cores, 1, Environment.ProcessorCount);
        if (Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is { Length: > 0 } dir)
            File.WriteAllText(Path.Combine(dir, "pc.txt"), $"{n.Cpu:0} {n.Ghz:0.00} {n.Memory} gpu {n.Graphics:0.0} {string.Join(";", n.Engines)} {n.GraphicsMemory} {string.Join(";", n.Disks)} nets {n.Nets.Count} apps {n.Apps.Count} procs {n.Processes.Count} {r.Facts.Processor} {r.Facts.Cores} {r.Facts.Modules} {string.Join(";", r.Facts.Graphics)} startup {new TasksHands().Startup().Count}");
        MachineNow live = n;
        var v = new TasksView(() => live, r.Facts, new TasksHands());
        using var s = new Stand(v, 1300, 820);
        v.Closed();
        v.Take(live);
        s.Press("Hardware"); s.Press("Startup"); s.Press("Services"); s.Press("Everything");
    });
}

[Collection("WidgetTheme")]
public sealed class PhotosViewTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("NotWinApps").FullName;
    private readonly string _pics;
    private string? _to;
    public PhotosViewTests() { Remembered.Folder = Path.Combine(_dir, "kept"); _pics = Directory.CreateDirectory(Path.Combine(_dir, "Pictures")).FullName; }
    public void Dispose()
    {
        for (var i = 0; i < 40; i++)
            try { Directory.Delete(_dir, true); return; }
            catch (IOException) { Thread.Sleep(50); } // a thumbnail is still being made
    }

    private PhotosView New() { var v = new PhotosView { WhereTo = _ => _to, Homes = [_pics] }; v.Kept.Muted = true; return v; }

    private string Paint(string name, int w = 120, int h = 80)
    {
        var px = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++) (px[i * 4], px[i * 4 + 1], px[i * 4 + 2], px[i * 4 + 3]) = i % w < w / 2 ? ((byte)30, (byte)30, (byte)220, (byte)255) : ((byte)220, (byte)120, (byte)30, (byte)255);
        var to = Path.Combine(_pics, name);
        Assert.True(PictureFile.Save(PictureFile.From(px, w, h), to, null));
        return to;
    }

    // The sample pictures of the mockups, when they are at hand.
    private static string? Samples => Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is { Length: > 0 } g && Path.GetFullPath(Path.Combine(g, "..", "files")) is var d && Directory.Exists(Path.Combine(d, "img")) ? d : null;

    private static PhotoStage Photo(PhotosView v) { Stand.Wait(() => v.Current is PhotoStage { Shot: not null }); Stand.Settle(150); return (PhotoStage)v.Current!; }

    [Fact]
    public void AsInTheMockup() => Stand.Run(() =>
    {
        if (Samples is { } s0)
        {
            string[] names = ["Alder fog", "Black pass", "Clay hour", "Copper morning", "Copper ridge", "Dust road", "Ember", "Far coast", "Harbour", "Late field"];
            for (var i = 0; i < 10; i++) File.Copy(Path.Combine(s0, "img", i + ".jpg"), Path.Combine(_pics, names[i] + ".jpg"));
        }
        else foreach (var n in new[] { "a", "Copper ridge", "z" }) Paint(n + ".jpg");
        var v = New();
        using var s = new Stand(v, 1300, 820);
        v.Open([Path.Combine(_pics, "Copper ridge.jpg")]);
        Photo(v);
        Stand.Settle(700);
        s.Save("photo");
        Assert.Contains("Copper ridge", s.Shown());
        Assert.Contains("of " + v.Files.Count, s.Shown());
        s.Press("About this photo"); s.Save("photo-info");
        Assert.Contains("MP", s.Shown());
        s.Press("Crop and adjust"); Stand.Settle(); s.Press("16:9"); Stand.Settle(); s.Save("photo-crop");
        s.Press("Light"); Stand.Settle(); s.Press("Mono"); Stand.Settle(400); s.Save("photo-light");
        s.Press("Draw"); Stand.Settle(); s.Save("photo-draw");
        s.Press("Leave the editor"); Stand.Settle(); s.Save("photo-ask");
        s.Press("Discard"); Stand.Wait(() => v.Current is PhotoStage);
        s.Press("Gallery"); Stand.Wait(() => v.Current is GalleryStage { Count: > 0 }); Stand.Settle(900); s.Save("photo-gallery");
        v.Closed();
    });

    [Fact]
    public void ArrowsZoomStarAndTurn() => Stand.Run(() =>
    {
        Paint("a.jpg"); var b = Paint("b.jpg"); Paint("c.png");
        var v = New();
        using var s = new Stand(v, 1000, 700);
        v.Open([b]);
        var p = Photo(v);
        Assert.Equal((1, 3), (v.At, v.Files.Count));
        v.Hot(Key.Right, ModifierKeys.None); Photo(v);
        Assert.Equal("c.png", v.Now.Name);
        v.Hot(Key.Right, ModifierKeys.None); Photo(v);
        Assert.Equal("a.jpg", v.Now.Name);
        var fit = p.Scale;
        p.Zoom(2, new(500, 350));
        Assert.Equal(fit * 2, p.Scale, 6);
        v.Hot(Key.D0, ModifierKeys.Control);
        Assert.Equal(fit, p.Scale, 6);
        s.Press("Favourite");
        Assert.True(v.Starred);
        Assert.Contains(v.Now.Path, Remembered.Load<PhotosKept>("photos").Stars);
        s.Press("Turn right");
        Stand.Wait(() => p.Shot is { Width: 80 });
        Assert.Equal(120, p.Shot!.Height);
        // Kept in the file, for every program: red was left, so it is on top now.
        var again = PictureFile.Read(v.Now.Path)!;
        Assert.Equal((80, 120), (again.Width, again.Height));
        Assert.True(PictureFile.Pixels(again.Image)[2] > 180);
        v.Closed();
    });

    [Fact]
    public void EditsAreSavedWhereAsked() => Stand.Run(() =>
    {
        var a = Paint("a.png");
        var before = File.ReadAllBytes(a);
        var v = New();
        using var s = new Stand(v, 1000, 700);
        v.Open([a]);
        Photo(v);
        s.Press("Crop and adjust"); Stand.Settle();
        s.Press("1:1");
        s.Press("Turn right"); // the crop is taken first
        var e = (EditStage)v.Current!;
        Assert.Equal((80, 80), (e.Work.PixelWidth, e.Work.PixelHeight));
        s.Press("Light"); s.Press("Mono"); Stand.Settle();
        s.Press("Draw"); Stand.Settle();
        e.Drawing!.Begin(NotWin.Tools.MarkTool.Box, System.Windows.Media.Colors.Yellow, 4, new(10, 10)); e.Drawing.Move(new(60, 60)); e.Drawing.End();
        _to = Path.Combine(_pics, "new.jpg");
        s.Press("Save a copy");
        Stand.Wait(() => File.Exists(_to)); Stand.Settle();
        Assert.Equal(before, File.ReadAllBytes(a));
        var n = PictureFile.Read(_to)!;
        Assert.Equal((80, 80), (n.Width, n.Height));
        var px = PictureFile.Pixels(n.Image);
        Assert.InRange(Math.Abs(px[4 * (80 * 40 + 40)] - px[4 * (80 * 40 + 40) + 2]), 0, 12); // grey inside
        for (var i = 0; i < 4; i++) s.Press("Undo");
        Stand.Settle();
        Assert.Equal((120, 80), (e.Work.PixelWidth, e.Work.PixelHeight));
        s.Press("Redo"); Stand.Settle();
        s.Press("Save"); Stand.Wait(() => v.Current is PhotoStage);
        Assert.Equal((80, 80), (Photo(v).Shot!.Width, Photo(v).Shot!.Height));
        v.Closed();
    });

    [Fact]
    public void VideoPlaysWithCaptions() => Stand.Run(() =>
    {
        if (Samples is not { } d || !Directory.Exists(Path.Combine(d, "vid"))) return; // no sample here
        var trips = Directory.CreateDirectory(Path.Combine(_pics, "Trips")).FullName;
        foreach (var f in new[] { "Walkthrough.mp4", "Walkthrough.srt", "Harbour at night.mp4" }) File.Copy(Path.Combine(d, "vid", f), Path.Combine(trips, f));
        var v = New();
        using var s = new Stand(v, 1300, 820);
        v.Open([Path.Combine(trips, "Walkthrough.mp4")]);
        Stand.Wait(() => v.Current is VideoStage { Opened: true });
        var p = (VideoStage)v.Current!;
        Assert.InRange(p.Length.TotalSeconds, 7.5, 8.6);
        Stand.Wait(() => p.Position.TotalSeconds > 0.8);
        s.Press("Pause");
        Assert.False(p.Playing);
        p.Jump(TimeSpan.FromSeconds(4)); Stand.Settle(600);
        Assert.Equal("0:04", s.Numbers()[0]);
        Assert.Equal("Hello from the hill", p.Words);
        s.Save("video");
        v.Hot(Key.C, ModifierKeys.None);
        Assert.Equal("", p.Words);
        p.Pace(2);
        Assert.Contains("2.0x", s.Shown());
        _to = Path.Combine(_pics, "still.png");
        p.Still();
        Assert.InRange(PictureFile.Read(_to)!.Width, 1276, 1280); // its dots are not quite square
        s.Press("Play next");
        Stand.Wait(() => p.Opened);
        Assert.Equal("Harbour at night", v.Now.Title);
        s.Press("Gallery");
        File.Delete(Path.Combine(trips, "Harbour at night.mp4")); // no longer held
        v.Closed();
    });

    [Fact]
    public void AVideoIsCut() => Stand.Run(() =>
    {
        if (Samples is not { } d || !File.Exists(Path.Combine(d, "vid", "Walkthrough.mp4"))) return; // no sample here
        var from = Path.Combine(_pics, "Walkthrough.mp4");
        File.Copy(Path.Combine(d, "vid", "Walkthrough.mp4"), from);
        var before = File.ReadAllBytes(from);
        var v = New();
        using var s = new Stand(v, 1300, 820);
        v.Open([from]);
        Stand.Wait(() => v.Current is VideoStage { Opened: true });
        var p = (VideoStage)v.Current!;
        s.Press("Trim");
        Assert.True(p.Trimming);
        Assert.False(p.Playing);
        p.Jump(TimeSpan.FromSeconds(2)); Stand.Settle(200);
        Assert.True(v.Hot(Key.I, ModifierKeys.None));
        p.Jump(TimeSpan.FromSeconds(5)); Stand.Settle(200);
        Assert.True(v.Hot(Key.O, ModifierKeys.None));
        Assert.Contains("0:02.0  to  0:05.0,  0:03.0 long", s.Shown());
        p.Jump(TimeSpan.FromSeconds(3)); Stand.Wait(() => Stand.All<TrimBar>(v).Single().Pictures == 14);
        s.Save("video-trim");
        _to = from;
        s.Press("Save a copy"); // never over the original
        Assert.True(p.Trimming);
        _to = Path.Combine(_pics, "part.mp4");
        s.Press("Save a copy");
        Stand.Settle(60);
        s.Save("video-trim-saving");
        Stand.Wait(() => !p.Trimming);
        Assert.Equal(before, File.ReadAllBytes(from));
        Assert.Equal(["Walkthrough.mp4", "part.mp4"], v.Files.Select(f => f.Name));
        v.Go(1);
        Stand.Wait(() => p.Opened && p.Length.TotalSeconds is > 2.8 and < 3.2);
        Assert.DoesNotContain(Directory.EnumerateFiles(_pics), f => f.Contains(".part."));
        s.Press("Trim");
        s.Press("Cancel");
        Assert.False(p.Trimming);
        v.Closed();
    });

    /// <summary>Held upright, without sound, other kinds: whatever Windows can read is cut, the rest is refused without leaving a file.</summary>
    [Fact]
    public async Task CutsOtherKindsToo()
    {
        if (Samples is not { } d || !Directory.Exists(Path.Combine(d, "vid", "odd"))) return; // no sample here
        Assert.Equal(6, (await VideoCut.Pictures(Path.Combine(d, "vid", "Walkthrough.mp4"), 6, 120)).Count);
        var says = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(d, "vid", "odd")))
        {
            var part = new NotWin.Core.Viewer.TrimRange(4);
            part.From(1); part.To(2.5);
            var to = Path.Combine(_pics, Path.GetFileName(f) + ".mp4");
            var done = await VideoCut.Save(f, part, true, to, _ => { }, CancellationToken.None);
            Assert.Equal(done, File.Exists(to));
            says.Add($"{Path.GetFileName(f)} {done}");
            if (done && Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is { } g) File.Copy(to, Path.Combine(g, Path.GetFileName(to)), true);
        }
        Assert.Contains("upright.mp4 True", says);
        Assert.DoesNotContain(Directory.EnumerateFiles(_pics), f => f.Contains(".part."));
        if (Environment.GetEnvironmentVariable("NOTWIN_GALLERY") is { } o) File.WriteAllLines(Path.Combine(o, "cuts.txt"), says);
    }

    [Fact]
    public void AMovingGifMoves() => Stand.Run(() =>
    {
        if (Samples is not { } d || !File.Exists(Path.Combine(d, "vid", "t.gif"))) return;
        var i = new System.Windows.Controls.Image();
        var g = GifPlayer.Start(Path.Combine(d, "vid", "t.gif"), i)!;
        var first = i.Source;
        Stand.Wait(() => i.Source != first);
        g.Stop();
        Assert.Equal(120, ((System.Windows.Media.Imaging.BitmapSource)i.Source).PixelWidth);
    });
}
