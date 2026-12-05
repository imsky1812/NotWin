using System.IO;
using NotWin.Clips;
using NotWin.Core.Clips;

namespace NotWin.Tests;

// Clipboard clears on boot (user 2026-12-05): history saved before the current boot is dropped, so the clipboard
// starts empty after a reboot; history saved during this boot (a shell restart) is kept.
public sealed class ClipboardBootClearTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ns-clip-boot-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Json => Path.Combine(_dir, "clipboard.json");

    [Fact]
    public void HistorySavedBeforeThisBoot_IsCleared()
    {
        Directory.CreateDirectory(_dir);
        new ClipboardStore(_dir).Save([ClipItem.OfText("from a previous boot")]);
        File.SetLastWriteTimeUtc(Json, DateTime.UtcNow.AddHours(-3)); // written before we booted

        using var svc = new ClipboardService(_dir, watch: false, bootTimeUtc: () => DateTime.UtcNow.AddHours(-1));

        Assert.Empty(svc.History.Items);
        Assert.Empty(new ClipboardStore(_dir).Load()); // the file was wiped too
    }

    [Fact]
    public void HistorySavedDuringThisBoot_IsKept()
    {
        Directory.CreateDirectory(_dir);
        new ClipboardStore(_dir).Save([ClipItem.OfText("this session")]); // written just now, after boot

        using var svc = new ClipboardService(_dir, watch: false, bootTimeUtc: () => DateTime.UtcNow.AddHours(-1));

        Assert.Equal("this session", Assert.Single(svc.History.Items).Text);
    }
}
