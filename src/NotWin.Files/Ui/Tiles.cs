using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Core.Files;
using NotWin.Files.Shell;

namespace NotWin.Files.Ui;

/// <summary>One thing in the file area, drawn while it is in view.</summary>
internal sealed class TileView : Border
{
    private volatile bool _live = true;

    public required FileEntry? Entry { get; init; }

    /// <summary>Where a rename box goes, in this tile.</summary>
    public Rect NameAt { get; set; }

    public Action<bool>? OnPick { get; set; }
    public Action<bool>? OnAim { get; set; }
    public bool Live { get => _live; set => _live = value; }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(TileView t) : FrameworkElementAutomationPeer(t)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => t.Entry is null ? AutomationControlType.Header : AutomationControlType.ListItem;
        protected override string GetNameCore() => t.Entry?.Name ?? "";
        protected override string GetClassNameCore() => "FileTile";
    }
}

/// <summary>Draws the tiles of <see cref="FileLayout"/> and folder shapes for Home.</summary>
internal static class Tiles
{
    private static readonly ConcurrentDictionary<string, (DateTime At, Peek Peek)> Peeks = new(StringComparer.OrdinalIgnoreCase);

    public static TileView Make(FileTile tile, FileEntry? entry, DateTime now, bool fullNames, bool showWhere)
    {
        var v = new TileView { Entry = entry, Width = tile.W, Height = tile.H, Background = Look.Clear };
        if (entry is null) Heading(v, tile.Text);
        else if (tile.Shape == TileShape.Row) Row(v, entry, now, fullNames, showWhere);
        else if (tile.Shape == TileShape.Folder) { v.Child = Folder(entry.Name, FileText.Day(entry.Modified, now), entry, tile.W, () => v.Live); FolderPick(v, tile); }
        else if (tile.Shape == TileShape.Photo) Photo(v, entry, tile);
        else Card(v, entry, tile, fullNames);
        if (entry is { Hidden: true }) v.Child.Opacity = 0.55;
        return v;
    }

    private static void Heading(TileView v, string text) => v.Child = Look.Columns("Auto *", Look.Mono(text), new DotRule { VerticalAlignment = VerticalAlignment.Center }.Gap(left: 14));

    /// <summary>A photo's or video's own picture; anything else gets the page with its type.</summary>
    public static FrameworkElement Face(FileEntry e, double size, double radius, Func<bool> live, double sheet)
    {
        if (e.IsFolder) return Look.Icon("folder", size * 0.6, Look.Dim);
        if (!e.IsPhoto && !e.IsVideo) return Look.Sheet34(e.Tag, sheet);
        var host = new Grid { Width = size, Height = size, Children = { Look.Sheet34(e.Tag, sheet) } };
        void Show(ImageSource i) { var p = new Picture(radius); p.Show(i); host.Children.Clear(); host.Children.Add(p); }
        var now = Thumbs.Get(e, 96, i => host.Dispatcher.BeginInvoke(() => Show(i)), live);
        if (now is not null) Show(now);
        return host;
    }

    private static void Row(TileView v, FileEntry e, DateTime now, bool fullNames, bool showWhere)
    {
        v.CornerRadius = new(16);
        v.Padding = new(8, 0, 14, 0);
        var where = e.From ?? (showWhere ? System.IO.Path.GetDirectoryName(e.Path) : null);
        var face = Face(e, 36, 10, () => v.Live, 0.8);
        face.HorizontalAlignment = HorizontalAlignment.Center;
        var middle = Look.Words(where is null ? FileText.When(e.Modified, now) : Places.Title(where), ink: Look.Dim);
        if (where is not null) middle.ToolTip = where;
        middle.Margin = new(0, 0, 12, 0);
        var size = Look.Words(e.IsFolder ? "" : FileText.Size(e.Size), ink: Look.Dim);
        size.HorizontalAlignment = HorizontalAlignment.Right;
        var name = Look.Words(fullNames ? e.Name : e.Title, 14.5, strong: true).Gap(right: 14);
        if (name.Text.Length > 40) name.ToolTip = e.Name;
        var type = Look.Mono(e.IsFolder ? "Folder" : e.Type);
        type.Margin = new(0, 0, 8, 0);
        var narrow = v.Width < 540;
        v.Child = Look.Columns(narrow ? "36 14 * 0 0 74" : "36 14 * 64 140 74", face, new Border(), name, type, middle, size);
        v.NameAt = new(50, 8, Math.Max(120, v.Width - (narrow ? 150 : 360)), 32);
        v.MouseEnter += (_, _) => { if (v.Background == Look.Clear) v.Background = Look.Hover; };
        v.MouseLeave += (_, _) => { if (v.Background == Look.Hover) v.Background = Look.Clear; };
        v.OnPick = on => v.Background = on ? Look.Picked : v.IsMouseOver ? Look.Hover : Look.Clear;
        v.OnAim = on => { v.BorderBrush = on ? Look.Text : null; v.BorderThickness = new(on ? 1.5 : 0); v.Padding = on ? new(6.5, -1.5, 12.5, -1.5) : new(8, 0, 14, 0); };
    }

    private static void FolderPick(TileView v, FileTile tile)
    {
        var h = tile.W * 108 / 150;
        var ring = new Border { CornerRadius = new(17), BorderThickness = new(2), BorderBrush = Look.Text, Margin = new(-4, 0, -4, 0), Height = h + 4, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        var inner = v.Child;
        v.Child = null;
        v.Child = new Grid { Children = { inner, ring } };
        v.NameAt = new(-6, h + 4, tile.W + 10, 32);
        bool picked = false, aimed = false;
        void Paint() => ring.Visibility = picked || aimed ? Visibility.Visible : Visibility.Collapsed;
        v.OnPick = on => { picked = on; Paint(); };
        v.OnAim = on => { aimed = on; Paint(); };
    }

    private static readonly Geometry FolderBack = Look.Freeze(Geometry.Parse(
        "M0 18A14 14 0 0 1 14 4H50a12 12 0 0 1 9 4l6 7a12 12 0 0 0 9 4H136a14 14 0 0 1 14 14V94a14 14 0 0 1-14 14H14A14 14 0 0 1 0 94Z"));

    /// <summary>A folder with its newest files peeking out, how many things are in it, its name and a second line.</summary>
    public static FrameworkElement Folder(string name, string second, FileEntry folder, double w, Func<bool> live)
    {
        double k = w / 150, h = 108 * k;
        var shape = new Canvas { Width = w, Height = h, ClipToBounds = true };
        shape.Children.Add(new Path { Data = FolderBack, Fill = Look.FolderBack, RenderTransform = new ScaleTransform(k, k) });
        var inside = new Canvas();
        shape.Children.Add(inside);
        var front = new Border { Width = w, Height = h * 0.62, CornerRadius = new(14), Background = Look.FolderFront, BorderBrush = Look.Edge, BorderThickness = new(0, 1, 0, 0) };
        Canvas.SetTop(front, h * 0.38);
        shape.Children.Add(front);
        var count = Look.Dots("", 3, 1);
        Canvas.SetLeft(count, 14); Canvas.SetBottom(count, 13);
        shape.Children.Add(count);

        void Fill(Peek p)
        {
            count.Text = p.Count < 0 ? "" : Look.Count(p.Count);
            inside.Children.Clear();
            for (var i = 0; i < p.Files.Count; i++)
            {
                var card = Peeking(p.Files[i], w * 0.62, h * 0.6, live);
                Canvas.SetLeft(card, w * (i == 0 ? 0.19 : 0.145)); Canvas.SetTop(card, h * (i == 0 ? 0.15 : 0.19));
                card.RenderTransformOrigin = new(0.5, 0.5);
                card.RenderTransform = new RotateTransform(i == 0 ? 3 : -4);
                inside.Children.Add(card);
            }
        }
        if (Peeks.TryGetValue(folder.Path, out var had)) Fill(had.Peek);
        if (had.Peek is null || had.At != folder.Modified || folder.Modified == default)
            _ = Task.Run(() =>
            {
                if (!live()) return;
                var p = Listing.Inside(folder.Path);
                Peeks[folder.Path] = (folder.Modified, p);
                shape.Dispatcher.BeginInvoke(() => Fill(p));
            });

        var title = Look.Words(name, 14, strong: true);
        var below = Look.Mono(second);
        title.Margin = new(2, 9, 0, 1);
        below.Margin = new(2, 0, 0, 0);
        return new StackPanel { Children = { shape, title, below } };
    }

    private static Border Peeking(FileEntry f, double w, double h, Func<bool> live)
    {
        var card = new Picture(8) { Width = w, Height = h, Background = Look.Paper, ClipToBounds = true };
        if (Look.Light) { card.BorderBrush = Look.Edge; card.BorderThickness = new(1); }
        if (f.IsPhoto || f.IsVideo)
        {
            var have = Thumbs.Get(f, 256, i => card.Dispatcher.BeginInvoke(() => { card.Child = null; card.Show(i); }), live);
            if (have is not null) { card.Show(have); return card; }
        }
        var lines = new StackPanel { Margin = new(12, 12, 12, 0) };
        for (var i = 0; i < 3; i++)
            lines.Children.Add(new Border { Height = 2.5, CornerRadius = new(1.25), Background = Look.Freeze(new SolidColorBrush(Color.FromArgb(0x33, 0, 0, 0))), Margin = new(0, 0, i == 2 ? w * 0.3 : 0, 5) });
        card.Child = lines;
        return card;
    }

    private static void Photo(TileView v, FileEntry e, FileTile tile)
    {
        var picture = new Picture(16) { Child = Look.Sheet34(e.Tag) };
        var have = Thumbs.Get(e, 480, i => picture.Dispatcher.BeginInvoke(() => { picture.Child = null; picture.Show(i); Badge(); }), () => v.Live);
        void Badge()
        {
            if (e.IsVideo) picture.Child = new Border { Width = 34, Height = 34, CornerRadius = new(17), Background = Look.Black, Child = new Grid { Children = { Look.Icon("play", 14, Look.White, Look.White) } }, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(10) };
        }
        if (have is not null) { picture.Child = null; picture.Show(have); Badge(); }
        var ring = new Border { CornerRadius = new(19), BorderThickness = new(2), BorderBrush = Look.Text, Margin = new(-4), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        var check = new Border
        {
            Width = 24, Height = 24, CornerRadius = new(12), Background = Look.White, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new(10), Child = new Grid { Children = { Look.Icon("check", 14, Look.Black) } }, Visibility = Visibility.Collapsed, IsHitTestVisible = false,
        };
        v.Child = new Grid { Children = { picture, ring, check } };
        v.ToolTip = e.Name;
        v.NameAt = new(8, tile.H - 40, Math.Max(100, tile.W - 16), 32);
        v.OnPick = on =>
        {
            ring.Visibility = check.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            picture.Margin = new(on ? 2 : 0); // the gap between photos has room for the outline
        };
    }

    private static void Card(TileView v, FileEntry e, FileTile tile, bool fullNames)
    {
        v.CornerRadius = new(16);
        var name = Look.Words(fullNames ? e.Name : e.Title, 13, strong: true);
        name.TextAlignment = TextAlignment.Center;
        name.Margin = new(10, 12, 10, 2);
        var size = Look.Mono(FileText.Size(e.Size));
        size.HorizontalAlignment = HorizontalAlignment.Center;
        v.Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Look.Sheet34(e.Tag, 1.4), name, size } };
        v.ToolTip = e.Name;
        v.NameAt = new(6, 96, tile.W - 12, 32);
        v.Background = Look.Card;
        v.MouseEnter += (_, _) => { if (v.Background == Look.Card) v.Background = Look.CardHover; };
        v.MouseLeave += (_, _) => { if (v.Background == Look.CardHover) v.Background = Look.Card; };
        v.OnPick = on =>
        {
            v.Background = Look.Card;
            v.BorderBrush = on ? Look.Text : null;
            v.BorderThickness = new(on ? 2 : 0);
        };
    }
}
