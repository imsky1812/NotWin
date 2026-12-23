using NotWin.Core.Tasks;

namespace NotWin.Core.Tests.Apps;

public class AppUseTests
{
    private static ProcessReading P(int id, long cpu, long started = 1000, int parent = 0, string name = "a.exe", long disk = 0) => new(id, parent, name, cpu, 0, disk, started, 1);

    [Theory]
    [InlineData(null, "System")]
    [InlineData("", "System")]
    [InlineData(@"C:\x\a.exe", @"C:\x\a.exe")]
    [InlineData(@"C:\Program Files\WindowsApps\Some.App_1.2.3.0_x64__abc123\app\a.exe", "Some.App_abc123")]
    [InlineData(@"C:\Program Files\WindowsApps\Some.App_1.2.3.0_neutral_split.scale_abc123\a.exe", "Some.App_abc123")]
    public void OneKeyForEveryVersion(string? file, string key) => Assert.Equal(key, AppKey.Of(file));

    [Fact]
    public void WindowsNamesOfDrives()
    {
        var drives = new Dictionary<string, string> { [@"\Device\HarddiskVolume1"] = "D:", [@"\Device\HarddiskVolume12"] = "C:" };
        Assert.Equal(@"C:\x\a.exe", AppKey.OfNetwork(@"\device\harddiskvolume12\x\a.exe", drives));
        Assert.Equal("Some.App_abc", AppKey.OfNetwork("Some.App_abc", drives));
        Assert.Equal("System", AppKey.OfNetwork("", drives));
        Assert.Equal(@"\device\harddiskvolume7\a.exe", AppKey.OfNetwork(@"\device\harddiskvolume7\a.exe", drives)); // a drive no longer there
    }

    [Fact]
    public void CountsOnlyWhatIsUsedWhileItLooks()
    {
        var day = new DateTime(2026, 12, 23, 23, 59, 0);
        var log = new AppUseLog(null, DateOnly.FromDateTime(day));
        log.Sample([(P(1, 90_000_000), "a")], day);
        log.Sample([(P(1, 110_000_000), "a"), (P(2, 30_000_000), "b"), (P(0, 900_000_000), "idle")], day);
        log.Sample([(P(1, 5_000_000, started: 2000), "a")], day.AddMinutes(2)); // the number again, another process, the next day
        var kept = log.ToSave(new(2026, 12, 24));
        Assert.Equal(new() { ["a"] = 2.0, ["b"] = 3.0 }, kept.Days["2026-12-23"]);
        Assert.Equal(new() { ["a"] = 0.5 }, kept.Days["2026-12-24"]);
        Assert.Equal(new(2026, 12, 23), kept.Since);
        Assert.Equal(2.5, AppUseLog.Sum(kept, new(2026, 12, 24), 7)["A"]);
        Assert.Equal(0.5, AppUseLog.Sum(kept, new(2026, 12, 24), 1)["a"]);
        var again = new AppUseLog(kept, new(2026, 12, 24));
        Assert.Single(again.ToSave(new DateOnly(2026, 12, 24).AddDays(29)).Days); // the first has gone
        again.Forget(new(2026, 12, 25));
        Assert.Empty(again.ToSave(new(2026, 12, 25)).Days);
    }

    [Fact]
    public void AStartedProgramAnswersForItsHelpers()
    {
        var m = new StartMeter(1000);
        m.Sample([(P(10, 1, 1000, 0, "explorer.exe"), "explorer"), (P(20, 4_000_000, 1100, 10, "update.exe", 5 << 20), "update"), (P(5, 99_000_000, 500), "old")]);
        m.Sample([(P(10, 1, 1000, 0, "explorer.exe"), "explorer"), (P(30, 9_000_000, 1200, 20, "chat.exe"), "chat"), (P(31, 1_000_000, 1300, 30, "chat.exe", 100), "chat")]);
        var r = m.Result();
        Assert.Equal(1.4, r["update"].Cpu, 6); // it has ended, and started the others
        Assert.Equal(1.0, r["chat"].Cpu, 6);
        Assert.False(r.ContainsKey("old"));
        Assert.True(r["explorer"].Cpu < 0.1);
        Assert.Equal("High", StartMeter.Says(r["update"]));
        Assert.Equal("Medium", StartMeter.Says(new(0.5, 0)));
        Assert.Equal("Low", StartMeter.Says(new(0.1, 1000)));
    }
}
