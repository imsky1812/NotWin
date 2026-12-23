using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using NotWin.Core.Files;
using NotWin.Files.Shell;
using Path = System.IO.Path;

namespace NotWin.Files.Ui;

/// <summary>The pane on the right: what is selected, large, with its facts.</summary>
internal sealed class Preview : Grid
{
    public const double Wide = 318;
    private volatile int _generation;

    /// <param name="entry">Null: nothing or several.</param>
    public void Show(FileEntry? entry, int count, long bytes, DateTime now, Action expand)
    {
        var mine = ++_generation;
        bool Live() => mine == _generation;
        Children.Clear();
        var face = new Picture(24) { Height = Wide };
        var facts = new StackPanel { Margin = new(4, 12, 4, 0) };
        Children.Add(Look.Scroller(new StackPanel { Children = { face, facts } }, 100));
        if (entry is null)
        {
            var many = Look.Dots(Look.Count(count), 7, 2.4, count == 0 ? Look.Dim : null);
            many.HorizontalAlignment = HorizontalAlignment.Center;
            var line = Look.Words(count == 0 ? "Select a file to see it here" : count == 1 ? "item selected" : "items selected", ink: Look.Dim);
            line.HorizontalAlignment = HorizontalAlignment.Center;
            var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (count == 0) middle.Children.Add(Look.Icon("eye", 34, Look.Dim).Gap(bottom: 14)); else middle.Children.Add(many.Gap(bottom: 16));
            middle.Children.Add(line);
            face.Child = middle;
            if (count > 0) Fact(facts, "Size", FileText.Size(bytes));
            return;
        }

        var name = Look.Words(entry.Title, 18, strong: true);
        name.ToolTip = entry.Name;
        var kind = Look.Mono(Kind(entry));
        var go = Look.Round("expand", "Quick look (Space)", expand, 38, 16, Look.White, Look.Black);
        go.HorizontalAlignment = HorizontalAlignment.Right; go.VerticalAlignment = VerticalAlignment.Bottom;
        var scrim = new Border { CornerRadius = new(24) };
        var middlePart = new Grid { Margin = new(0, 0, 0, 40) };
        face.Child = new Grid { Children = { scrim, middlePart, new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { name, kind.Gap(top: 4) } }.Gap(18, 0, 66, 16), go.Gap(0, 0, 14, 14) } };
        middlePart.Children.Add(entry.IsFolder ? Look.Icon("folder", 96, Look.Dim, line: 0.7) : Look.Sheet34(entry.Tag, 2.6));

        void Fill(ImageSource i)
        {
            if (!Live()) return;
            middlePart.Children.Clear();
            face.Show(i);
            scrim.Background = Look.Scrim;
            name.Foreground = Look.White;
            kind.Foreground = Look.SoftWhite;
        }
        if (!entry.IsText && !entry.IsFolder && Thumbs.Get(entry, 640, i => Dispatcher.BeginInvoke(() => Fill(i)), Live) is { } have) Fill(have);
        if (entry.IsText && !entry.CloudOnly)
            _ = Task.Run(() => TextOf(entry.Path, 1500)).ContinueWith(t => Dispatcher.BeginInvoke(() =>
            {
                if (!Live() || t.Result is not { Length: > 0 } text) return;
                var words = Look.Mono(text, 10.5);
                words.TextTrimming = TextTrimming.None;
                words.TextWrapping = TextWrapping.Wrap;
                words.VerticalAlignment = VerticalAlignment.Top;
                middlePart.Children.Clear();
                middlePart.ClipToBounds = true;
                middlePart.Children.Add(words.Gap(18, 18, 14, 34));
            }), TaskScheduler.Default);

        if (!entry.IsFolder) Fact(facts, "Size", FileText.Size(entry.Size));
        var pixels = entry.IsPhoto && !entry.OnPhone ? Fact(facts, "Pixels", "") : null;
        if (entry.IsFolder)
        {
            var inside = Fact(facts, "Inside", "");
            _ = Task.Run(() => Listing.Inside(entry.Path).Count).ContinueWith(t => Dispatcher.BeginInvoke(() => inside.Text = FileText.Items(t.Result)), TaskScheduler.Default);
        }
        if (entry.From is not null) { Fact(facts, "Deleted", FileText.When(entry.Modified, now)); Fact(facts, "Was in", Places.Title(entry.From), entry.From); }
        else
        {
            if (entry.Modified != default) Fact(facts, "Modified", FileText.When(entry.Modified, now));
            if (entry.Created != default) Fact(facts, "Created", FileText.When(entry.Created, now));
            if (Path.GetDirectoryName(entry.Path) is { } dir) Fact(facts, "Where", Places.Title(dir), dir);
            if (entry.CloudOnly) Fact(facts, "Kept", "Online only");
        }
        if (pixels is not null)
            _ = Task.Run(() => Thumbs.Pixels(entry)).ContinueWith(t => Dispatcher.BeginInvoke(() => pixels.Text = t.Result is var (w, h) ? $"{w} × {h}" : "Unknown"), TaskScheduler.Default);
    }

    public static string Kind(FileEntry e) => e.IsFolder ? "Folder" : e.Type.Length == 0 ? "File"
        : e.IsPhoto ? e.Type + " image" : e.IsVideo ? e.Type + " video" : e.IsSound ? e.Type + " audio" : e.Type + " file";

    private static TextBlock Fact(StackPanel facts, string what, string value, string? tip = null)
    {
        var v = Look.Words(value);
        v.ToolTip = tip;
        v.TextAlignment = TextAlignment.Right;
        facts.Children.Add(Look.Columns("Auto 16 *", Look.Words(what, ink: Look.Dim), new Border(), v).Gap(top: 7, bottom: 7));
        return v;
    }

    /// <summary>The start of a text file; null if it can't be read or isn't text after all.</summary>
    public static string? TextOf(string path, int max)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(s);
            var b = new char[max];
            var text = new string(b, 0, r.ReadBlock(b, 0, max));
            return text.Contains('\0') ? null : text;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
