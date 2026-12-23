using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core.Files;
using NotWin.Files.Shell;

namespace NotWin.Files.Ui;

/// <summary>Quick look: the file large over the darkened window; arrows go through the folder.</summary>
internal sealed class QuickLook : Grid
{
    private readonly FilesView _view;
    private readonly Action _closed;
    private readonly Grid _stage = new() { Margin = new(110, 58, 110, 110) };
    private readonly ContentControl _dock = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 26), Focusable = false };
    private IReadOnlyList<FileEntry> _files;
    private int _at;
    private volatile int _generation;
    private MediaElement? _media;

    public QuickLook(FilesView view, IReadOnlyList<FileEntry> files, int at, Action closed)
    {
        (_view, _files, _at, _closed) = (view, files, at, closed);
        Background = Look.Veil;
        Focusable = true;
        FocusVisualStyle = null;
        Children.Add(_stage);
        Children.Add(_dock);
        MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == this || e.OriginalSource == _stage) Close(); };
        PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            if (e.Key is Key.Escape or Key.Space) Close();
            else if (e.Key is Key.Left or Key.Up) Go(-1);
            else if (e.Key is Key.Right or Key.Down) Go(1);
            else if (e.Key == Key.Enter) Open();
            else if (e.Key == Key.Delete) Delete();
            else e.Handled = false;
        };
        Loaded += (_, _) => Keyboard.Focus(this);
        Unloaded += (_, _) => Stop();
        Show();
    }

    private FileEntry Now => _files[_at];

    private void Go(int by)
    {
        var next = _at + by;
        if (next < 0 || next >= _files.Count) return;
        _at = next;
        Show();
    }

    private void Close() { Stop(); _view.Pane.Select([Now.Path]); _closed(); }
    private void Open() { var e = Now; Close(); _view.OpenEntry(e); }

    private async void Delete()
    {
        var gone = Now;
        if (!await _view.Delete([gone], false)) return;
        _files = [.. _files.Where(f => f != gone)];
        if (_files.Count == 0) { Stop(); _closed(); return; }
        _at = Math.Min(_at, _files.Count - 1);
        Show();
        Keyboard.Focus(this);
    }

    private void Stop()
    {
        _generation++;
        _media?.Close();
        _media = null;
    }

    private void Show()
    {
        Stop();
        var mine = _generation;
        bool Live() => mine == _generation;
        var e = Now;
        _stage.Children.Clear();
        var bin = _view.InBin;
        var parts = new List<UIElement>
        {
            Look.Row(Look.Dots(Look.Count(_at + 1), 2.6, 0.9), Look.Mono("of " + _files.Count).Gap(left: 10)).Gap(14, 0, 4, 0), Look.Bar(),
            Off(Look.Round("back", "Previous", () => Go(-1), 38), _at == 0), Off(Look.Round("fwd", "Next", () => Go(1), 38), _at == _files.Count - 1), Look.Bar(),
        };
        if (!bin && e.OnPhone) parts.AddRange([Look.Pill("open", "Open", Open, true).Gap(right: 5), Look.Round("info", "Properties", () => _view.Properties([Now]), 38), Look.Bar(), Look.Round("bin", "Delete", Delete, 38, ink: Look.Danger)]);
        else if (!bin) parts.AddRange([Look.Pill("open", "Open", Open, true).Gap(right: 5), Look.Round("share", "Share", () => _view.Share([Now]), 38), Look.Round("shelf", "Send to notch Shelf", () => _view.ToShelf([Now]), 38), Look.Round("info", "Properties", () => _view.Properties([Now]), 38), Look.Bar(), Look.Round("bin", "Delete", Delete, 38, ink: Look.Danger)]);
        parts.Add(Look.Round("x", "Close", Close, 38, 15));
        _dock.Content = Look.Floating(Look.Row([.. parts]));

        var name = Look.Words(e.Title, 28, Look.White, true);
        var facts = Look.Mono(string.Join(", ", new[] { e.Type, e.IsFolder ? "" : FileText.Size(e.Size) }.Where(s => s.Length > 0)), 12, Look.SoftWhite);
        var caption = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Children = { name, facts.Gap(top: 6) }, IsHitTestVisible = false }.Gap(26, 0, 26, 24);

        var plain = new Border { Width = 420, Height = 420, CornerRadius = new(28), Background = Look.Card, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var plainName = Look.Words(e.Title, 20, strong: true);
        plainName.HorizontalAlignment = HorizontalAlignment.Center;
        var plainFacts = Look.Mono(facts.Text.Length > 0 ? facts.Text : "Folder", 12);
        plainFacts.HorizontalAlignment = HorizontalAlignment.Center;
        plain.Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(28), Children = { e.IsFolder ? Look.Icon("folder", 120, Look.Dim, line: 0.7) : Look.Sheet34(e.Tag, 4), plainName.Gap(top: 26), plainFacts.Gap(top: 6) } };
        _stage.Children.Add(plain);

        void Picture(ImageSource i, bool scrim = true)
        {
            if (!Live() || i.Width <= 0 || i.Height <= 0) return;
            var frame = new Picture(28);
            frame.Show(i);
            frame.Child = new Grid { Children = { new Border { CornerRadius = new(28), Background = scrim ? Look.Scrim : null }, caption } };
            // As large as it fits in its own shape; a small picture grows to twice its size at most.
            void Fit()
            {
                var k = Math.Min(Math.Min(_stage.ActualWidth / i.Width, _stage.ActualHeight / i.Height), 2);
                if (k > 0) { frame.Width = Math.Max(160, i.Width * k); frame.Height = Math.Max(100, i.Height * k); }
            }
            _stage.SizeChanged += (_, _) => Fit();
            Fit();
            _stage.Children.Clear();
            _stage.Children.Add(frame);
        }

        if (e.IsFolder || e.CloudOnly && !e.IsPhoto) return;
        if (e.OnPhone)
        {
            if (e.Size > 300L << 20) return; // a long film: the card, and Open for who wants it
            plainFacts.Text = "Fetching from the phone";
            _ = Phones.Fetch(e, new FileJob("")).ContinueWith(t => Dispatcher.BeginInvoke(() =>
            {
                if (!Live()) return;
                plainFacts.Text = facts.Text;
                if (t.IsCompletedSuccessfully && t.Result is { } copy && Listing.One(copy) is { } here) Fill(here);
            }), TaskScheduler.Default);
            return;
        }
        Fill(e);

        void Fill(FileEntry e)
        {
            if (e.IsVideo || e.IsSound) { Play(e, Live, caption); return; }
            if (e.IsText)
            {
                _ = Task.Run(() => Ui.Preview.TextOf(e.Path, 200_000)).ContinueWith(t => Dispatcher.BeginInvoke(() =>
                {
                    if (!Live() || t.Result is not { } text) return;
                    var box = new TextBox
                    {
                        Text = text, IsReadOnly = true, Background = Look.Clear, BorderThickness = new(0), Foreground = Look.Text, FontFamily = NotWin.Notch.Dashboard.TileChrome.Mono, FontSize = 13,
                        TextWrapping = TextWrapping.Wrap, SelectionBrush = Look.Accent,
                    };
                    _stage.Children.Clear();
                    _stage.Children.Add(new Border { MaxWidth = 900, CornerRadius = new(28), Background = Look.Sheet, Padding = new(28, 22, 14, 22), Child = Look.Scroller(box.Gap(right: 14)) });
                }), TaskScheduler.Default);
                return;
            }
            if (e.Type == "PDF" && !bin) { _ = Pages(e, Live); return; }
            if (Thumbs.Get(e, 1600, i => Dispatcher.BeginInvoke(() => Picture(i)), Live) is { } have)
            {
                if (_stage.ActualWidth > 0) Picture(have); else Loaded += (_, _) => Picture(have);
            }
        }
    }

    // Windows' own PDF pages, the first twenty.
    private async Task Pages(FileEntry e, Func<bool> live)
    {
        try
        {
            var pdf = await Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(await Windows.Storage.StorageFile.GetFileFromPathAsync(e.Path));
            var list = new StackPanel();
            for (uint i = 0; i < Math.Min(20, pdf.PageCount) && live(); i++)
            {
                using var page = pdf.GetPage(i);
                using var memory = new Windows.Storage.Streams.InMemoryRandomAccessStream();
                await page.RenderToStreamAsync(memory, new() { DestinationWidth = 1400 });
                if (!live()) return;
                var b = new System.Windows.Media.Imaging.BitmapImage();
                b.BeginInit();
                b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                b.StreamSource = memory.AsStreamForRead();
                b.EndInit();
                b.Freeze();
                list.Children.Add(new Image { Source = b, Stretch = Stretch.Uniform }.Gap(right: 14, bottom: 14));
                if (i > 0) continue;
                _stage.Children.Clear();
                _stage.Children.Add(new Border { MaxWidth = 820, Child = Look.Scroller(list) });
            }
        }
        catch (Exception x) { Log.Info($"files: PDF pages failed: {x.GetType().Name}"); } // the plain card stays
    }

    private void Play(FileEntry e, Func<bool> live, UIElement caption)
    {
        var media = _media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, Source = new Uri(e.Path), Stretch = Stretch.Uniform };
        var playing = true;
        media.MediaOpened += (_, _) =>
        {
            if (!live() || !media.HasVideo) return; // sound plays behind its card
            media.Clip = null;
            _stage.Children.Clear();
            _stage.Children.Add(media);
            _stage.Children.Add(caption);
        };
        media.MediaFailed += (_, _) => Log.Info("files: Windows can't play this one");
        media.MediaEnded += (_, _) => { media.Position = TimeSpan.Zero; media.Pause(); playing = false; };
        media.MouseLeftButtonDown += (_, k) => { k.Handled = true; if (playing) media.Pause(); else media.Play(); playing = !playing; };
        media.Opacity = 1;
        _stage.Children.Insert(0, media);
        media.Play();
    }

    private static Chip Off(Chip b, bool off) { b.IsEnabled = !off; return b; }
}
