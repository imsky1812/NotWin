using System.IO;
using System.Windows;
using System.Windows.Controls;
using NotWin.Core.Files;

namespace NotWin.Files.Ui;

/// <summary>The rail on the left: places, pinned folders, drives, the bin.</summary>
internal sealed class SideRail(FilesEnv env, FilesView view) : DockPanel
{
    public void Show(string current, IReadOnlyList<DriveCard> drives, int binned)
    {
        Children.Clear();
        Margin = new(14, 20, 10, 12);
        var brand = Look.Row(Look.Mark(18), Look.Words("Files", 17, strong: true).Gap(left: 11)).Gap(12, 2, 0, 20);
        SetDock(brand, System.Windows.Controls.Dock.Top);
        Children.Add(brand);

        var foot = new StackPanel();
        SetDock(foot, System.Windows.Controls.Dock.Bottom);
        foreach (var d in drives.Where(d => !d.Main)) foot.Children.Add(Item(d.Icon, d.Name, d.Root, current, d.Letter, d));
        foot.Children.Add(Item("net", "Network", Places.Network, current));
        foot.Children.Add(Item("bin", "Recycle Bin", Places.Bin, current, binned > 0 ? Look.Count(binned) : ""));
        if (current != Places.Home && drives.FirstOrDefault(d => d.Main) is { } main) foot.Children.Add(Drive(main));
        Children.Add(foot);

        var list = new StackPanel();
        list.Children.Add(Item("home", "Home", Places.Home, current));
        foreach (var f in env.Folders) list.Children.Add(Item(f.Icon, f.Name, f.Path, current));
        if (env.State.Pinned.Count > 0)
        {
            list.Children.Add(Look.Mono("Pinned").Gap(12, 16, 0, 6));
            foreach (var p in env.State.Pinned) list.Children.Add(Item("folder", Places.Title(p), p, current));
        }
        Children.Add(Look.Scroller(list, 12));
    }

    private Chip Item(string icon, string name, string location, string current, string end = "", DriveCard? drive = null)
    {
        var on = Places.Same(location, current) || drive is { Kind: DriveKind.Phone } && Places.Within(current, location);
        var ink = on ? Look.Ink : Look.Text;
        var words = Look.Words(name, 13.5, ink, on);
        var item = new Chip
        {
            Height = 36, Radius = new(18), Padding = new(13, 0, 13, 0), Margin = new(0, 0, 0, 2), HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Rest = on ? Look.Text : Look.Clear, Content = Look.Columns("17 12 * Auto", Look.Icon(icon, 17, ink), new Border(), words, Look.Mono(end, ink: on ? Look.Ink : Look.Dim)),
        };
        System.Windows.Automation.AutomationProperties.SetName(item, name);
        if (drive is { Kind: DriveKind.Removable })
        {
            // Its letter turns into "Eject" under the mouse.
            var line = (Grid)item.Content;
            var letter = (FrameworkElement)line.Children[^1];
            letter.HorizontalAlignment = HorizontalAlignment.Right;
            var eject = Look.Round("eject", "Eject", () => view.Eject(drive), 26, 14, ink: ink);
            eject.HorizontalAlignment = HorizontalAlignment.Right;
            eject.Margin = new(0, 0, -7, 0);
            Grid.SetColumn(eject, Grid.GetColumn(letter));
            line.Children.Add(eject);
            void Show(bool over) { eject.Opacity = over ? 1 : 0; letter.Opacity = over ? 0 : 1; }
            Show(false);
            item.MouseEnter += (_, _) => Show(true);
            item.MouseLeave += (_, _) => Show(eject.IsKeyboardFocused);
            eject.GotKeyboardFocus += (_, _) => Show(true);
            eject.LostKeyboardFocus += (_, _) => Show(item.IsMouseOver);
        }
        item.Click += (_, e) => { if (e.OriginalSource == item) view.OpenPlace(location); };
        view.MiddleOpens(item, location);
        item.MouseRightButtonUp += (_, e) => { e.Handled = true; view.PlaceMenu(location, e.GetPosition(view), drive); };
        if (location == Places.Bin) view.TakesDrops(item, () => Places.Bin);
        else if (!Places.IsPlace(location) && !Places.IsWholePhone(location)) view.TakesDrops(item, () => location);
        return item;
    }

    private Border Drive(DriveCard d)
    {
        var card = new Border
        {
            CornerRadius = new(20), Background = Look.Sheet, Padding = new(14), Margin = new(0, 10, 0, 0), Cursor = System.Windows.Input.Cursors.Hand,
            Child = new StackPanel { Children =
            {
                Look.Columns("* Auto", Look.Words(d.Name, strong: true), Look.Mono(d.Letter)),
                new DotField(25, 2, 6.6, 3.4, true) { Share = d.Total > 0 ? 1 - (double)d.Free / d.Total : 0, HorizontalAlignment = HorizontalAlignment.Left }.Gap(top: 11, bottom: 9),
                Look.Mono(FileText.Size(d.Free) + " free"),
            } },
        };
        view.Opens(card, d.Root);
        return card;
    }
}
