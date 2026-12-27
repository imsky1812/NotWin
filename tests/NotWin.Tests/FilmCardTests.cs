using System.IO;
using System.IO.Compression;
using System.Windows;
using NotWin.Setup;
using NotWin.Startup;
using NotWin.Theme;
using NotWin.Update;

namespace NotWin.Tests;

/// <summary>The update card and setup's card, on the films (user 2026-12-27).</summary>
[Collection("WidgetTheme")]
public sealed class FilmCardTests
{
    private static readonly UpdateService.UpdateInfo Info = new(new Version(1, 5, 17, 0),
        ["What's new", "• **Films**. NotWin's window, its updates and setup show the five intro films.", .. Enumerable.Range(1, 14).Select(i => $"• Line {i} of the notes, long enough to go on a second line when the card has no more room for it.")]);

    [Fact]
    public void Update_NotesDownloadInstall() => Stand.Run(() =>
    {
        var closed = 0;
        IProgress<double>? progress = null;
        Action<UpdateService.Phase>? phase = null;
        var runs = 0;
        var view = new UpdateView(Info, (p, on, _) => { runs++; (progress, phase) = (p, on); return Task.CompletedTask; }, () => closed++);
        using var s = new Stand(view, FilmCard.Wide, FilmCard.Tall);
        Assert.Contains("NotWin 1.5.17 is available", s.Shown());
        Assert.DoesNotContain("Line 1 of", s.Shown());
        s.Save("card-update");
        s.Press("What's new");
        Assert.Contains("Line 1 of", s.Shown());
        Stand.Settle(300);
        s.Save("card-update-notes");
        s.Press("Hide notes");
        Assert.DoesNotContain("Line 1 of", s.Shown());
        s.Press("Later");
        Assert.Equal(1, closed);

        s.Press("Update now");
        Assert.Contains("Downloading NotWin 1.5.17", s.Shown());
        progress!.Report(0.42);
        Stand.Wait(() => s.Shown().Contains("42%"));
        Stand.Settle(350);
        s.Save("card-update-download");
        phase!(UpdateService.Phase.Installing);
        Assert.Contains("Installing NotWin 1.5.17", s.Shown());
        progress.Report(0.9); // too late
        Stand.Settle(100);
        Assert.DoesNotContain("90%", s.Shown());
        s.Save("card-update-install");

        phase(UpdateService.Phase.Failed);
        Assert.Contains("did not finish", s.Shown());
        Stand.Settle(300);
        s.Save("card-update-failed");
        s.Press("Try again");
        Assert.Equal(2, runs);
        Assert.Contains("Downloading", s.Shown());
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Setup_AsksInstallsAndSaysWhenItIsDone(bool again) => Stand.Run(() =>
    {
        var said = new List<string>();
        var closed = 0;
        var view = new SetupView("1.5.16", again, said.Add, () => closed++);
        using var s = new Stand(view, FilmCard.Wide, FilmCard.Tall);
        var name = again ? "-again" : "";
        s.Save("card-setup" + name);
        Assert.True(view.MayClose);
        s.Press("Not now");
        Assert.Equal(1, closed);
        Assert.Empty(said);

        s.Press(again ? "Update" : "Install");
        Assert.Equal(["install"], said);
        Assert.False(view.MayClose);
        view.Heard("step 0.35 Signing for this PC");
        Assert.Contains("Signing for this PC", s.Shown());
        view.Heard("nonsense");
        view.Heard("step x y");
        Stand.Settle(350);
        s.Save("card-setup-step" + name);

        view.Heard("done");
        Assert.True(view.MayClose);
        view.Heard(null); // setup ended after that: nothing failed
        Assert.Contains(again ? "NotWin is up to date" : "NotWin is installed", s.Shown());
        Stand.Settle(300);
        s.Save("card-setup-done" + name);
        s.Press("Done");
        Assert.Equal(2, closed);
    });

    [Fact]
    public void Setup_SaysWhatWentWrong() => Stand.Run(() =>
    {
        foreach (var (line, says) in new (string?, string)[] { ("failed the setup file is damaged", "the setup file is damaged"), (null, "Setup stopped") })
        {
            var view = new SetupView("1.5.16", false, _ => { }, () => { });
            var at = new System.Windows.Controls.Grid { Children = { view } };
            view.Heard(line);
            Assert.True(view.MayClose);
            view.Measure(new Size(FilmCard.Wide, FilmCard.Tall));
            view.Arrange(new Rect(0, 0, FilmCard.Wide, FilmCard.Tall));
            Assert.Contains(Stand.All<System.Windows.Controls.TextBlock>(at), t => t.Text.Contains(says));
        }
    });

    [Fact]
    public void Card_UnpacksWhatItRunsOn_FromTheMiddleOfAFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nw-card-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var file = new MemoryStream();
            file.Write([1, 2, 3, 4, 5]);
            using var zipped = new MemoryStream();
            using (var z = new ZipArchive(zipped, ZipArchiveMode.Create, leaveOpen: true))
                foreach (var n in new[] { "app/NotWin.SetupCard.exe", "app/NotWin.SetupCard.dll", "app/NotWin.exe", "app/NotWin.dll", "app/Startup/Films/intro.mp4", "app/Wallpapers/a.png", "app/de/x.dll", "NotWin.msix" })
                    using (var w = new StreamWriter(z.CreateEntry(n).Open())) w.Write(n);
            file.Write(zipped.ToArray());
            file.Write([9, 9, 9]);
            var to = Path.Combine(dir, "card");
            Card.Unpack(new Card.Part(file, 5, zipped.Length), to);
            Assert.Equal(["NotWin.SetupCard.dll", "NotWin.SetupCard.exe", "NotWin.dll", "Startup/Films/intro.mp4"],
                Directory.EnumerateFiles(to, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(to, f).Replace('\\', '/')).Order(StringComparer.Ordinal));
            Assert.Equal("app/NotWin.dll", File.ReadAllText(Path.Combine(to, "NotWin.dll")));

            using (var z = new ZipArchive(zipped, ZipArchiveMode.Update, leaveOpen: true)) z.CreateEntry("app/Startup/../../../out.txt");
            Assert.Throws<InvalidDataException>(() => Card.Unpack(new Card.Part(zipped, 0, zipped.Length), Path.Combine(dir, "other")));
        }
        finally { Directory.Delete(dir, true); }
    }
}
