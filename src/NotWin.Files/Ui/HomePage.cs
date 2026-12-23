using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Core.Files;
using NotWin.Files.Shell;

namespace NotWin.Files.Ui;

/// <summary>Home: the drives in dots, the latest photo, the last file, and the user's folders.</summary>
internal sealed class HomePage : Grid
{
    private readonly FilesEnv _env;
    private readonly FilesView _view;
    private readonly Grid _folders = new();
    private readonly List<FrameworkElement> _cards = [];
    private bool _live = true;

    public HomePage(FilesEnv env, FilesView view, IReadOnlyList<DriveCard> drives)
    {
        (_env, _view) = (env, view);
        _shown = [.. drives.Select(Told)];
        var now = env.Now();
        var bento = new Grid { Height = 380 };
        foreach (var w in new[] { new GridLength(452, GridUnitType.Star), new(12), new(388, GridUnitType.Star), new(12), new(196) }) bento.ColumnDefinitions.Add(new() { Width = w });
        foreach (var h in new[] { new GridLength(1, GridUnitType.Star), new(12), new(1, GridUnitType.Star) }) bento.RowDefinitions.Add(new() { Height = h });
        if (drives.FirstOrDefault() is { } main) bento.Children.Add(Main(main).At(0, 0, 1, 3));
        bento.Children.Add(Photo().At(2, 0, 1, 3));
        bento.Children.Add((drives.Count > 1 ? Second(drives[1]) : Bin()).At(4));
        bento.Children.Add(Continue(now).At(4, 2));

        var page = new StackPanel { Children = { bento, Title("Folders"), _folders } };
        if (drives.Count > 2)
        {
            var more = new WrapPanel();
            foreach (var d in drives.Skip(2)) more.Children.Add(Small(d));
            page.Children.Add(Title("More drives"));
            page.Children.Add(more);
        }
        foreach (var f in env.Folders)
        {
            var e = Listing.One(f.Path) ?? new FileEntry(f.Path, f.Name, true, 0, default, default);
            var card = new Border { Background = Look.Clear, Cursor = Cursors.Hand, AllowDrop = true, Tag = (f, e) };
            _view.Opens(card, f.Path);
            _view.TakesDrops(card, () => f.Path);
            _cards.Add(card);
        }
        _folders.SizeChanged += (_, _) => Folders(now);
        Children.Add(Look.Scroller(page.Gap(right: 14), 24));
        Unloaded += (_, _) => _live = false;
    }

    private static TextBlock Title(string t) => Look.Words(t, 17, strong: true).Gap(top: 22, bottom: 14);

    private int _columns;

    private void Folders(DateTime now)
    {
        const double gap = 18;
        var columns = Math.Clamp((int)((_folders.ActualWidth + gap) / (140 + gap)), 2, 6);
        var w = (_folders.ActualWidth - gap * (columns - 1)) / columns;
        if (w < 60) return;
        if (_columns != columns)
        {
            _columns = columns;
            _folders.Children.Clear(); _folders.ColumnDefinitions.Clear(); _folders.RowDefinitions.Clear();
            for (var i = 0; i < columns; i++) _folders.ColumnDefinitions.Add(new());
            for (var i = 0; i < _cards.Count; i++)
            {
                if (i % columns == 0) _folders.RowDefinitions.Add(new() { Height = GridLength.Auto });
                _folders.Children.Add(_cards[i].At(i % columns, i / columns));
            }
        }
        for (var i = 0; i < _cards.Count; i++)
        {
            var (f, e) = ((Place, FileEntry))_cards[i].Tag;
            var c = i % columns;
            _cards[i].Margin = new(gap * c / columns, 0, gap * (columns - 1 - c) / columns, 14);
            ((Border)_cards[i]).Child = Tiles.Folder(f.Name, FileText.Day(e.Modified, now), e, w, () => _live);
        }
    }

    private static Border Card(UIElement child, double pad = 20) => new() { CornerRadius = new(26), Background = Look.Card, Padding = new(pad), Child = child };

    private static (string Dots, string Unit) Big(long bytes)
    {
        var gb = bytes / (double)(1L << 30);
        return gb >= 999.5 ? ((gb / 1024).ToString("0.0", CultureInfo.InvariantCulture), "TB")
            : gb < 9.95 ? (gb.ToString("0.0", CultureInfo.InvariantCulture), "GB") : (gb.ToString("0", CultureInfo.InvariantCulture), "GB");
    }

    private Border Main(DriveCard d)
    {
        var (n, unit) = Big(d.Free);
        var used = d.Total > 0 ? 1 - (double)d.Free / d.Total : 0;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children =
        {
            Look.Words(unit + " free", 19, strong: true).Gap(bottom: 4),
            Look.Mono($"{Big(d.Total - d.Free).Dots} of {Big(d.Total).Dots} {Big(d.Total).Unit} used"),
        } }.Gap(left: 18);
        // The field keeps its size in dots and is drawn as wide as the card.
        var field = new Viewbox { Child = new DotField(43, 7, 9.6, 4.6) { Share = used }, HorizontalAlignment = HorizontalAlignment.Left, Stretch = System.Windows.Media.Stretch.Uniform };
        var top = Look.Columns("* Auto", Look.Words(d.Name, 16, strong: true), Look.Mono(d.Letter));
        var body = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(top, System.Windows.Controls.Dock.Top); DockPanel.SetDock(field, System.Windows.Controls.Dock.Bottom);
        body.Children.Add(top); body.Children.Add(field);
        var big = Look.Row(Look.Dots(n, 9.4, 3), words);
        big.VerticalAlignment = VerticalAlignment.Center;
        big.Children[0].SetValue(VerticalAlignmentProperty, VerticalAlignment.Bottom);
        body.Children.Add(big);
        return Open(Card(body, 22), d.Root);
    }

    /// <summary>The same drives, and as much room on them as far as the page shows it.</summary>
    public bool Shows(IReadOnlyList<DriveCard> drives) => _shown.SequenceEqual(drives.Select(Told));
    private readonly List<string> _shown;
    private static string Told(DriveCard d) => $"{d.Root}|{d.Name}|{d.Total}|{Big(d.Free)}";

    private Border Second(DriveCard d)
    {
        var (n, unit) = Big(d.Free);
        return d.Total == 0 ? Open(Ring(new DotRing(114, 34, 4, 0), "", "Locked", d.Name, ""), d.Root)
            : Open(Ring(new DotRing(114, 34, 4, 1 - (double)d.Free / d.Total), n, unit + " free", d.Name, d.Letter), d.Root);
    }

    private Border Bin()
    {
        var card = Ring(new DotRing(114, 34, 4, 0), "0", "items", "Recycle Bin", "");
        var count = ((StackPanel)((Grid)card.Child).Children[1]).Children.OfType<NotWin.Notch.DotMatrix>().First();
        _ = Task.Run(_env.BinCount).ContinueWith(t => { if (t.IsCompletedSuccessfully) Dispatcher.BeginInvoke(() => count.Text = Look.Count(t.Result)); }, TaskScheduler.Default);
        return Open(card, Places.Bin);
    }

    private static Border Ring(DotRing ring, string n, string unit, string name, string letter)
    {
        ring.HorizontalAlignment = HorizontalAlignment.Center;
        ring.VerticalAlignment = VerticalAlignment.Top;
        var dots = Look.Dots(n, 2.9, 1);
        dots.HorizontalAlignment = HorizontalAlignment.Center;
        var label = Look.Mono(unit, 9.5);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var foot = Look.Columns("* Auto", Look.Words(name, strong: true), Look.Mono(letter));
        foot.VerticalAlignment = VerticalAlignment.Bottom;
        return Card(new Grid { Children = { ring.Gap(top: -6), new StackPanel { Children = { dots, label.Gap(top: 5) } }.Gap(top: 36), foot.Gap(bottom: -4) } });
    }

    private Border Small(DriveCard d)
    {
        var (n, unit) = Big(d.Free);
        var bar = new DotField(25, 2, 6.6, 3.4, true) { Share = d.Total > 0 ? 1 - (double)d.Free / d.Total : 0 };
        return Open(new Border
        {
            CornerRadius = new(20), Background = Look.Card, Padding = new(16), Width = 197, Margin = new(0, 0, 12, 12),
            Child = new StackPanel { Children = { Look.Columns("* Auto", Look.Words(d.Name, strong: true), Look.Mono(d.Letter)), bar.Gap(top: 11, bottom: 9), Look.Mono(d.Total == 0 ? "Locked" : $"{n} {unit} free") } },
        }, d.Root);
    }

    private Border Photo()
    {
        var picture = new Picture(26) { Cursor = Cursors.Hand };
        var name = Look.Words("Pictures", 22, Look.White, true);
        var label = Look.Mono("Latest photo", ink: Look.SoftWhite);
        void Empty()
        {
            picture.Background = Look.Card;
            label.Text = "No photos yet";
            label.Foreground = Look.Dim;
            name.Foreground = Look.Text;
        }
        Empty();
        label.Text = "Latest photo";
        var scrim = new Border { CornerRadius = new(26), Background = Look.Clear };
        FileEntry? photo = null;
        void Go() { if (photo is null) _view.OpenPlace(_env.Pictures); else _view.Reveal(photo.Path); }
        var go = Look.Round("open", "Open the latest photo", Go, 38, 17, Look.White, Look.Black);
        go.HorizontalAlignment = HorizontalAlignment.Right; go.VerticalAlignment = VerticalAlignment.Bottom;
        picture.Child = new Grid { Children = { scrim,
            new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { label, name.Gap(top: 3) } }.Gap(18, 0, 66, 15), go.Gap(0, 0, 14, 14) } };
        picture.MouseLeftButtonUp += (_, _) => Go();
        _ = Task.Run(() =>
        {
            var p = Listing.LatestPhoto(_env.Pictures);
            if (p is null) { Dispatcher.BeginInvoke(Empty); return; }
            void Show(System.Windows.Media.ImageSource i) => Dispatcher.BeginInvoke(() =>
            {
                photo = p;
                picture.Show(i);
                scrim.Background = Look.Scrim;
                name.Text = p.Title;
                name.Foreground = Look.White;
                label.Foreground = Look.SoftWhite;
            });
            if (Thumbs.Get(p, 640, Show, () => _live) is { } now) Show(now);
        });
        return picture;
    }

    private Border Continue(DateTime now)
    {
        var s = _env.State;
        var last = s.LastFile is { } f && File.Exists(f) ? f : null;
        var name = last is null ? "Nothing opened yet" : Path.GetFileNameWithoutExtension(last) is { Length: > 0 } n ? n : Path.GetFileName(last);
        var when = last is null ? "" : s.LastOpened.Date == now.Date ? s.LastOpened.ToString("H:mm", CultureInfo.InvariantCulture) : FileText.Day(s.LastOpened, now);
        var top = Look.Columns("* Auto", Look.Mono("Continue", ink: Look.SoftWhite), Look.Mono(when, ink: Look.SoftWhite));
        top.VerticalAlignment = VerticalAlignment.Top;
        var tag = last is null ? "FILE" : new FileEntry(last, Path.GetFileName(last), false, 0, default, default).Tag;
        var sheet = Look.Sheet34(tag, 1.25, Look.White, Theme.Accent.Pale, Look.Accent);
        sheet.HorizontalAlignment = HorizontalAlignment.Left;
        var title = Look.Words(name, 15, Look.White, true);
        title.VerticalAlignment = VerticalAlignment.Bottom;
        var card = new Border { CornerRadius = new(26), Background = Look.Accent, Padding = new(18, 16, 18, 16), Child = new Grid { Children = { top, sheet, title } } };
        if (last is null) return card;
        card.Cursor = Cursors.Hand;
        card.ToolTip = Path.GetFileName(last);
        card.MouseLeftButtonUp += (_, _) => _view.OpenFile(last);
        return card;
    }

    private Border Open(Border card, string location)
    {
        card.Cursor = Cursors.Hand;
        _view.Opens(card, location);
        if (!Places.IsPlace(location) && !Places.IsWholePhone(location)) _view.TakesDrops(card, () => location);
        card.MouseEnter += (_, _) => card.Background = Look.CardHover;
        card.MouseLeave += (_, _) => card.Background = Look.Card;
        return card;
    }
}
