using System.IO;
using System.Windows;
using System.Windows.Controls;
using NotWin.Core;
using NotWin.Core.Notch;
using NotWin.Notch.Dashboard;
using NotWin.Notch.Dashboard.Tiles;
using NotWin.Widgets;

namespace NotWin.Tests;

// Quick Notes checklist (2026-12-05): the notch tile's face and the shared editor both show the items and follow a
// change made elsewhere (the desktop widget, a sync) when nothing is being typed.
public sealed class NotesTileSyncTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ns-notestile-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static void OnSta(Action body)
    {
        Exception? error = null;
        var t = new Thread(() => { try { body(); } catch (Exception e) { error = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException("on STA: " + error);
    }

    private static List<string> Texts(DependencyObject root)
    {
        var acc = new List<string>();
        void Walk(DependencyObject d)
        {
            if (d is TextBlock tb) acc.Add(tb.Text);
            foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) Walk(c);
        }
        Walk(root);
        return acc;
    }

    [Fact]
    public void TileFace_ShowsItems_AndFollowsAChangeMadeElsewhere() => OnSta(() =>
    {
        var notes = new SharedNotes(new NotesStore(_dir));
        notes.Add("old", null);
        var tile = new NotesTile(notes, () => null!);
        var face = tile.Build(TileSize.Big);
        Assert.Contains("old", Texts(face));

        notes.Add("from the widget", new object());
        Assert.Contains("from the widget", Texts(face)); // the face redrew

        tile.Dispose();
        Assert.Equal(2, notes.Items.Count); // redrawing did not add or drop items
    });

    [Fact]
    public void Checklist_FollowsAChangeMadeElsewhere_WhenNothingIsFocused() => OnSta(() =>
    {
        var notes = new SharedNotes(new NotesStore(_dir));
        notes.Add("old", null);
        var list = new NotesChecklist(notes, Theme());
        list.Build();
        Assert.Equal(new[] { "old" }, list.RowTexts);

        notes.Add("from the other PC", new object());
        Assert.Equal(new[] { "old", "from the other PC" }, list.RowTexts);
        list.Detach();
    });

    private static NotesChecklistTheme Theme() => new()
    {
        Text = WidgetTheme.Text, Dim = WidgetTheme.Dim, Red = TileChrome.Accent,
        Caret = WidgetTheme.Text, Selection = TileChrome.Frozen(0x88, 0x88, 0x88), Font = TileChrome.Font,
    };
}
