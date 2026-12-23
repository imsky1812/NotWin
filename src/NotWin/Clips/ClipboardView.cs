using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core.Clips;
using NotWin.Theme;

namespace NotWin.Clips;

/// <summary>
/// The Win+V panel (approved mockup 2026-12-23): what was copied, as cards in three columns, with search and filters. The
/// first nine have a number to paste them with. Contents are never logged.
/// </summary>
internal sealed class ClipboardView : Grid
{
    public const double W = 940, H = 644;
    private static readonly (string Name, ClipKind? Kind)[] Filters = [("All", null), ("Text", ClipKind.Text), ("Images", ClipKind.Image), ("Links", ClipKind.Link), ("Files", ClipKind.File), ("Colours", ClipKind.Colour)];
    private static readonly double[] Widths = [1.15, 1, 0.9];
    private readonly ClipboardService _clips;
    private readonly Func<DateTime> _now;
    private readonly TextBox _find = Look.Field();
    private readonly TextBlock _hint = Look.Words("Search", ink: Look.Dim);
    private readonly StackPanel _filters = new() { Orientation = Orientation.Horizontal, Margin = new(0, 20, 0, 18) };
    private readonly Grid _cards = new();
    private readonly ScrollViewer _scroll;
    private readonly Notch.DotMatrix _count = Look.Dots("", 3, 1, Look.Dim);
    private readonly Dictionary<ClipItem, Border> _shown = new(ReferenceEqualityComparer.Instance);
    private readonly Grid _over = new();
    private List<ClipItem> _items = [];
    private ClipItem? _picked;
    private ClipKind? _only;

    public event Action<ClipItem, bool>? Paste;
    public event Action? Close;
    public Action<string> OpenLink { get; init; } = _ => { };
    public Action<string> ShowFile { get; init; } = _ => { };

    public ClipItem? Picked => _picked;
    public IReadOnlyList<ClipItem> Items => _items;

    public ClipboardView(ClipboardService clips, Func<DateTime>? now = null)
    {
        (_clips, _now) = (clips, now ?? (() => DateTime.UtcNow));
        Focusable = true;
        FocusVisualStyle = null;
        var title = Look.Words("Clipboard", 32, strong: true);
        var field = new Border
        {
            Width = 230, Height = 36, CornerRadius = new(18), Background = Look.Card, Padding = new(14, 0, 14, 0),
            Child = Look.Columns("16 10 *", Look.Icon("search", 16, Look.Dim), new Border(), new Grid { Children = { _hint, _find } }),
        };
        AutomationProperties.SetName(_find, "Search");
        field.MouseLeftButtonUp += (_, _) => _find.Focus();
        _hint.IsHitTestVisible = false;
        _find.TextChanged += (_, _) => { _hint.Visibility = _find.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; _picked = null; Fill(); };
        var head = Look.Columns("Auto 14 Auto * Auto 8 Auto", title, new Border(), _count.Gap(top: 8), new Border(), field, new Border(), Look.Round("bin", "Clear all but the pinned", Clear, 36, 16, Look.Card));
        _count.VerticalAlignment = VerticalAlignment.Top;
        var foot = Look.Columns("Auto * Auto", Look.Row(
            Hint("Enter", "paste"), Hint("1-9", "paste that one"), Hint("P", "pin"), Hint("Del", "remove"), Hint("Shift Enter", "plain text")), new Border(), Look.Mono("Kept on this PC only"));
        foot.Height = 62;
        _scroll = Look.Scroller(_cards);
        var body = new Grid { Margin = new(28, 28, 28, 0) };
        foreach (var h in new[] { GridLength.Auto, GridLength.Auto, new(1, GridUnitType.Star), GridLength.Auto }) body.RowDefinitions.Add(new() { Height = h });
        body.Children.Add(head);
        body.Children.Add(_filters.At(row: 1));
        body.Children.Add(_scroll.At(row: 2));
        body.Children.Add(foot.At(row: 3));
        Children.Add(new Border { CornerRadius = new(34), Background = Look.Light ? Look.Sheet : Look.Of(0xFF0E0E0E), BorderBrush = Look.Edge, BorderThickness = new(1), Child = body });
        Children.Add(_over);
        PreviewKeyDown += OnKey;
        _clips.Changed += Changed;
        Unloaded += (_, _) => _clips.Changed -= Changed;
        Loaded += (_, _) => Keyboard.Focus(this);
        Fill();
    }

    private static FrameworkElement Hint(string key, string does) => Look.Row(new Border { CornerRadius = new(7), Background = Look.Picked, Padding = new(8, 4, 8, 4), Child = Look.Mono(key, 10.5, Look.Text) },
        Look.Words(does, 13, Look.Dim).Gap(left: 8)).Gap(right: 20);

    private void Changed() => Fill();

    private void Fill()
    {
        var all = _clips.History.Items;
        _count.Text = Look.Count(all.Count);
        _filters.Children.Clear();
        foreach (var (name, kind) in Filters)
        {
            var on = kind == _only;
            var b = Look.Pill(null, name, () => { _only = kind; _picked = null; Fill(); Keyboard.Focus(this); }, on, 34);
            b.Padding = new(16, 0, 16, 0);
            if (!on) ((TextBlock)b.Content).Foreground = Look.Dim;
            _filters.Children.Add(b.Gap(right: 6));
        }
        _items = [.. ClipFace.Ordered(all.Where(i => (_only is null || ClipFace.Kind(i) == _only) && ClipFace.Matches(i, _find.Text)))];
        // The same copy may be a new object now (pinned, copied again).
        _picked = _picked is { } was && _items.FirstOrDefault(i => i.Same(was)) is { } now ? now : _items.FirstOrDefault();
        Cards();
    }

    private void Cards()
    {
        _shown.Clear();
        _cards.Children.Clear();
        _cards.ColumnDefinitions.Clear();
        if (_items.Count == 0)
        {
            var empty = Look.Words(_clips.History.Items.Count == 0 ? "Nothing copied yet" : "Nothing like that here", 19, Look.Dim);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            _cards.Children.Add(empty.Gap(top: 150));
            return;
        }
        var columns = Widths.Select(_ => new StackPanel()).ToArray();
        for (var i = 0; i < Widths.Length; i++)
        {
            _cards.ColumnDefinitions.Add(new() { Width = new(Widths[i], GridUnitType.Star) });
            _cards.Children.Add(columns[i].At(i).Gap(right: i == 2 ? 0 : 12, bottom: 4));
        }
        var tall = new double[3];
        for (var i = 0; i < _items.Count; i++)
        {
            var c = Array.IndexOf(tall, tall.Min());
            var card = Card(_items[i], i);
            _shown[_items[i]] = card;
            columns[c].Children.Add(card);
            tall[c] += Tall(_items[i]);
        }
    }

    private static double Tall(ClipItem i) => ClipFace.Kind(i) switch
    {
        ClipKind.Image => 230, ClipKind.Colour => 170, ClipKind.File or ClipKind.Link => 110,
        _ => 80 + 22 * Math.Min(6, 1 + ClipFace.OneLine(i.Text).Length / 30),
    };

    private Border Card(ClipItem item, int index)
    {
        var on = ReferenceEquals(item, _picked);
        var (ink, dim) = on ? (Look.Ink, Look.Light ? Look.Of(0xFFB0B0B0) : Look.Of(0xFF666666)) : (Look.Text, Look.Dim);
        var kind = ClipFace.Kind(item);
        var top = Look.Columns("Auto Auto * Auto", index < 9 ? Look.Dots(Look.Count(index + 1), 2.4, 0.8, ink).Gap(right: 10) : new Border(),
            Look.Mono(item.Pinned ? "pinned" : ClipFace.Age(item.At, _now()), 11, dim), new Border(), item.Pinned ? Look.Icon("pin", 14, ink) : new Border());
        top.Height = 17;
        FrameworkElement body = kind switch
        {
            ClipKind.Image => Image(item),
            ClipKind.Colour => Colour(item, ink),
            ClipKind.File => Files(item, ink, dim, on),
            ClipKind.Link => Link(item, ink, dim),
            _ => Text(item, ink, on),
        };
        var card = new Border { CornerRadius = new(24), Background = on ? Look.Text : Look.Card, Padding = new(18), Margin = new(0, 0, 0, 12), Cursor = Cursors.Hand, Child = new StackPanel { Children = { top, body.Gap(top: 14) } } };
        AutomationProperties.SetName(card, $"{kind} {index + 1}");
        if (!on)
        {
            var (rest, over) = (Look.Card, Look.CardHover);
            card.MouseEnter += (_, _) => card.Background = over;
            card.MouseLeave += (_, _) => card.Background = rest;
        }
        card.MouseLeftButtonUp += (_, e) => { e.Handled = true; Paste?.Invoke(item, false); };
        card.MouseRightButtonUp += (_, e) => { e.Handled = true; Pick(item); Menu(item, e.GetPosition(this)); };
        return card;
    }

    private static TextBlock Text(ClipItem item, Brush ink, bool on)
    {
        var text = item.Text!.Trim();
        if (text.Length > 600) text = text[..600];
        var code = ClipFace.IsCode(text);
        var t = code ? Look.Mono(text, on ? 15 : 13, ink) : Look.Words(text, on ? 21 : 15, ink);
        t.TextWrapping = TextWrapping.Wrap;
        t.LineHeight = code ? 19 : on ? 27 : 21.5;
        t.MaxHeight = t.LineHeight * (on ? 6 : 5);
        return t;
    }

    private FrameworkElement Image(ClipItem item)
    {
        var p = new Picture(14) { Height = 150 };
        if (_clips.Thumbnail(item.ImageId!, 480) is { } i) p.Show(i);
        var size = new Border { CornerRadius = new(9), Background = Look.Veil, Padding = new(8, 3, 8, 3), Margin = new(8), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Child = Look.Mono($"{item.Width} x {item.Height}", 10, Look.White) };
        p.Child = size;
        return p;
    }

    private static FrameworkElement Colour(ClipItem item, Brush ink)
    {
        var (r, g, b) = ClipFace.Color(item.Text)!.Value;
        var hex = Look.Mono(item.Text!.Trim().ToUpperInvariant(), 15, ink);
        hex.FontWeight = FontWeights.Medium;
        return new StackPanel { Children = { new Border { Height = 78, CornerRadius = new(14), Background = Look.Of(r, g, b), BorderBrush = Look.Edge, BorderThickness = new(1) }, hex.Gap(top: 14) } };
    }

    private static FrameworkElement Files(ClipItem item, Brush ink, Brush dim, bool on)
    {
        var files = item.Files!;
        var (name, tag) = (Path.GetFileNameWithoutExtension(files[0].TrimEnd('\\')), Path.GetExtension(files[0]).TrimStart('.').ToUpperInvariant());
        if (name.Length == 0) name = files[0];
        var icon = tag.Length is > 0 and <= 4 ? on ? Look.Sheet34(tag, 0.9, Look.Of(0xFF303030), Look.Of(0xFF555555), Look.White) : Look.Sheet34(tag, 0.9) : Look.Icon(tag.Length == 0 ? "folder" : "doc", 30, ink);
        return Two(icon, name, files.Count > 1 ? $"+ {files.Count - 1} {(files.Count == 2 ? "file" : "files")}" : Path.GetFileName(Path.GetDirectoryName(files[0].TrimEnd('\\'))) ?? "", ink, dim);
    }

    private static FrameworkElement Link(ClipItem item, Brush ink, Brush dim)
    {
        var u = ClipFace.Link(item.Text)!;
        var path = Uri.UnescapeDataString(u.AbsolutePath.Trim('/')).Split('/')[^1].Replace('-', ' ').Replace('_', ' ');
        var host = u.Host.StartsWith("www.") ? u.Host[4..] : u.Host;
        return Two(Look.Icon("link", 16, ink), path.Length > 0 ? char.ToUpper(path[0]) + path[1..] : host, host, ink, dim);
    }

    private static Grid Two(FrameworkElement icon, string name, string under, Brush ink, Brush dim) =>
        Look.Columns("Auto 13 *", icon, new Border(), new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Look.Words(name, 14, ink, true), Look.Mono(under, 11, dim).Gap(top: 3) } });

    // ---- what the keys and the menu do

    private void Pick(ClipItem item)
    {
        if (ReferenceEquals(item, _picked)) return;
        _picked = item;
        var at = _scroll.VerticalOffset;
        Cards();
        UpdateLayout();
        _scroll.ScrollToVerticalOffset(at);
        if (_shown.TryGetValue(item, out var card)) card.BringIntoView();
    }

    private void Menu(ClipItem item, Point at)
    {
        var kind = ClipFace.Kind(item);
        var rows = new List<MenuRow> { new("paste", "Paste", () => Paste?.Invoke(item, false), "Enter") };
        if (item.Html is not null || item.Rtf is not null) rows.Add(new("text", "Paste as plain text", () => Paste?.Invoke(item, true), "Shift Enter"));
        rows.Add(new("copy", "Copy again", () => { _clips.Copy(item); Close?.Invoke(); }, "Ctrl C"));
        if (kind == ClipKind.Link) rows.Add(new("open", "Open the link", () => { OpenLink(ClipFace.Link(item.Text)!.AbsoluteUri); Close?.Invoke(); }));
        if (kind == ClipKind.File) rows.Add(new("folder", "Show in folder", () => { ShowFile(item.Files![0]); Close?.Invoke(); }));
        rows.AddRange([MenuRow.Line, new("pin", item.Pinned ? "Unpin" : "Pin", () => _clips.Pin(item, !item.Pinned), "P"), new("bin", "Remove", () => Remove(item), "Del", Danger: true)]);
        _over.Children.Clear();
        _over.Children.Add(new FilesMenu(rows, at, new Size(ActualWidth, ActualHeight), () => { _over.Children.Clear(); Keyboard.Focus(this); }));
    }

    private void Remove(ClipItem item)
    {
        var at = _items.IndexOf(item);
        _picked = _items.ElementAtOrDefault(at + 1) ?? _items.ElementAtOrDefault(at - 1);
        _clips.Remove(item);
    }

    private void Clear()
    {
        _clips.Clear();
        Keyboard.Focus(this);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_over.Children.Count > 0) return;
        if (Press(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, _find.IsKeyboardFocused)) e.Handled = true;
    }

    /// <summary>A key, with whether the search field has the caret; false: let it type.</summary>
    internal bool Press(Key key, ModifierKeys with, bool typing)
    {
        var ctrl = with == ModifierKeys.Control;
        switch (key)
        {
            case Key.Escape:
                if (_find.Text.Length > 0) _find.Clear(); else Close?.Invoke();
                return true;
            case Key.Enter:
                if (_picked is { } p) Paste?.Invoke(p, with == ModifierKeys.Shift);
                return true;
            case Key.Up or Key.Down: Step(0, key == Key.Up ? -1 : 1); return true;
            case Key.Left or Key.Right when !typing: Step(key == Key.Left ? -1 : 1, 0); return true;
            case Key.F when ctrl: _find.Focus(); return true;
            case Key.C when ctrl && !typing: if (_picked is { } c) { _clips.Copy(c); Close?.Invoke(); } return true;
        }
        if (typing || with is not (ModifierKeys.None or ModifierKeys.Shift)) return false;
        if (key is >= Key.D1 and <= Key.D9 or >= Key.NumPad1 and <= Key.NumPad9)
        {
            var n = key >= Key.NumPad1 ? key - Key.NumPad1 : key - Key.D1;
            if (n < _items.Count) Paste?.Invoke(_items[n], false);
            return true;
        }
        if (key == Key.P && _picked is { } pin) { _clips.Pin(pin, !pin.Pinned); return true; }
        if (key == Key.Delete && _picked is { } gone) { Remove(gone); return true; }
        if (key is >= Key.A and <= Key.Z) { _find.Focus(); return false; } // any other letter starts a search
        return false;
    }

    // To the nearest card that way.
    private void Step(int dx, int dy)
    {
        if (_picked is null || !_shown.TryGetValue(_picked, out var from)) return;
        UpdateLayout();
        Rect Of(Border b) => b.TransformToAncestor(_cards).TransformBounds(new Rect(0, 0, b.ActualWidth, b.ActualHeight));
        var a = Of(from);
        var best = _shown.Where(c => !ReferenceEquals(c.Key, _picked)).Select(c => (c.Key, R: Of(c.Value)))
            .Where(c => dx != 0 ? Math.Sign(c.R.X - a.X) == dx : Math.Abs(c.R.X - a.X) < 1 && Math.Sign(c.R.Y - a.Y) == dy)
            .OrderBy(c => dx != 0 ? Math.Abs(c.R.X - a.X) * 100 + Math.Abs(c.R.Y - a.Y) : Math.Abs(c.R.Y - a.Y)).FirstOrDefault();
        if (best.Key is { } to) Pick(to);
        else if (dy != 0 && _items.ElementAtOrDefault(_items.IndexOf(_picked) + dy) is { } next) Pick(next); // the end of a column: on in the list
    }
}
