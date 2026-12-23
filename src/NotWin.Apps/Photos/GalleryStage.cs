using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using NotWin.Apps.Tasks;
using NotWin.Core.Files;
using NotWin.Core.Viewer;
using NotWin.Files.Shell;

namespace NotWin.Apps.Photos;

/// <summary>Everything in Pictures and Videos, the newest first.</summary>
internal sealed class GalleryStage : Stage
{
    private const int Most = 20000;
    private static string s_kind = "All";
    private readonly RowList<FileEntry[]> _list;
    private readonly ContentControl _bar = new() { Focusable = false };
    private readonly TextBlock _none = Look.Words("", 15, Look.Of(0xFF8F8F8F));
    private readonly Notch.DotMatrix _count = Look.Dots("0", 5.4, 1.7, Look.White);
    private readonly CancellationTokenSource _stop = new();
    private List<FileEntry> _all = [], _shown = [];
    private int _across = 5;
    private bool _read;

    public int Count => _shown.Count;

    public GalleryStage(PhotosView view) : base(view)
    {
        Background = Look.Of(0xFF070707);
        _list = new(206, Tiles);
        _none.HorizontalAlignment = HorizontalAlignment.Center;
        var head = Look.Row(_count, Look.Mono("photos and videos", 11, Look.SoftWhite).Gap(14, 34));
        head.Margin = new(32, 78, 0, 22);
        RowDefinitions.Add(new() { Height = GridLength.Auto });
        RowDefinitions.Add(new());
        Children.Add(head);
        Children.Add(_list.Gap(28, 0, 12, 12).At(row: 1));
        Children.Add(_none.At(row: 1));
        Children.Add(_bar);
        SizeChanged += (_, e) => { var n = Math.Max(2, (int)((ActualWidth - 50) / 236)); if (e.WidthChanged) { _across = n; Fill(); } };
        Bar();
        var stop = _stop.Token;
        _ = Task.Run(() => Find(view.Homes, stop)).ContinueWith(t => Dispatcher.BeginInvoke(() =>
        {
            if (stop.IsCancellationRequested) return;
            (_all, _read) = (t.Result, true);
            Fill();
        }), TaskScheduler.Default);
    }

    protected override bool Hides => false;
    public override void Stop() { base.Stop(); _stop.Cancel(); }
    public override void WindowChanged() => Bar();

    private static List<FileEntry> Find(IReadOnlyList<string> homes, CancellationToken stop)
    {
        var all = new List<FileEntry>();
        var how = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System };
        foreach (var home in homes.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            try
            {
                foreach (var f in new DirectoryInfo(home).EnumerateFiles("*", how))
                {
                    if (stop.IsCancellationRequested || all.Count >= Most) break;
                    if (ViewerFiles.IsPhoto(f.Name) || ViewerFiles.IsVideo(f.Name)) all.Add(Listing.Entry(f));
                }
            }
            catch (IOException) { } // a folder that went away meanwhile
        return [.. all.OrderByDescending(f => f.Modified)];
    }

    private void Bar()
    {
        var row = Look.Row(Look.Words("Photos", 15, Look.White, true).Gap(12, 0, 18, 0));
        foreach (var kind in new[] { "All", "Photos", "Videos", "Favourites" })
        {
            var on = s_kind == kind;
            var c = new Chip { Height = 34, Radius = new(17), Padding = new(14, 0, 14, 0), Rest = on ? Look.White : Look.Clear, Over = on ? Look.White : Look.Of(0x18FFFFFF), Focusable = false, Content = Look.Words(kind, 13, on ? Look.Black : Look.White, on) };
            AutomationProperties.SetName(c, kind);
            c.Click += (_, _) => { s_kind = kind; Bar(); Fill(); };
            row.Children.Add(c);
        }
        var g = Look.Columns("Auto * Auto", row, new Border(), Look.Row(Glass("folder", "Open a file", View.Browse), new Border { Width = 18 }, View.Buttons()));
        (g.Height, g.VerticalAlignment, g.Margin) = (38, VerticalAlignment.Top, new(12, 13, 12, 0));
        SetRowSpan(_bar, 2);
        _bar.VerticalAlignment = VerticalAlignment.Top;
        _bar.Content = g;
    }

    private void Fill()
    {
        _shown = s_kind switch
        {
            "Photos" => [.. _all.Where(f => ViewerFiles.IsPhoto(f.Path))],
            "Videos" => [.. _all.Where(f => ViewerFiles.IsVideo(f.Path))],
            "Favourites" => [.. View.Kept.Stars.Where(File.Exists).Select(Listing.One).OfType<FileEntry>().Reverse()],
            _ => _all,
        };
        _count.Text = Look.Count(_shown.Count);
        _none.Text = _shown.Count > 0 ? "" : !_read && s_kind != "Favourites" ? "Looking" : s_kind == "Favourites" ? "The star on a photo puts it here" : "Nothing in Pictures and Videos yet";
        _list.Items = [.. _shown.Chunk(_across)];
    }

    private (FrameworkElement, Action<FileEntry[]>) Tiles()
    {
        var row = new Grid();
        FileEntry[]? now = null;
        return (row, files =>
        {
            row.Width = Math.Max(0, _list.ActualWidth - 16);
            if (now == files) return;
            now = files;
            row.Children.Clear();
            row.ColumnDefinitions.Clear();
            for (var i = 0; i < _across; i++)
            {
                row.ColumnDefinitions.Add(new());
                if (i >= files.Length) continue;
                var f = files[i];
                var p = new Picture(20) { Background = Look.Of(0xFF1B1B1B) };
                if (Thumbs.Get(f, 256, x => Dispatcher.BeginInvoke(() => p.Show(x)), () => now == files) is { } have) p.Show(have);
                if (ViewerFiles.IsVideo(f.Path)) p.Child = new Border { Width = 34, Height = 34, CornerRadius = new(17), Background = Look.Black, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(12), Child = new Grid { Children = { Look.Icon("play", 14, Look.White, Look.White) } } };
                var b = new Button { Template = Bare, Content = p, Cursor = Cursors.Hand, Focusable = false, Margin = new(0, 0, 8, 8), ToolTip = $"{f.Name}\n{f.Modified.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)}" };
                AutomationProperties.SetName(b, f.Name);
                b.Click += (_, _) => { var video = ViewerFiles.IsVideo(f.Path); View.Show(f, [.. _shown.Where(x => ViewerFiles.IsVideo(x.Path) == video)]); };
                row.Children.Add(b.At(i));
            }
        });
    }

    private readonly ControlTemplate Bare = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate TargetType=\"Button\" xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><ContentPresenter/></ControlTemplate>");
}
