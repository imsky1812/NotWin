using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core;
using NotWin.Core.Notch;
using NotWin.Widgets;
using WpfDock = System.Windows.Controls.Dock;

namespace NotWin.Notch.Dashboard.Tiles;

/// <summary>
/// Notes tile (redesigned 2026-12-23 like the desktop <see cref="NotesWidget"/>): the shared list in the notch. 1×1 how
/// many are open, in dots; 2×1 the next open note large; 2×2 the list, open notes first, done ones ticked. A click opens
/// the shared <see cref="NotesChecklist"/> editor in an overlay, where items are added, toggled, edited and deleted; the
/// notch asks for the keyboard (<c>BeginTyping</c>) before focusing a box. The face redraws whenever the list changes
/// anywhere. The item text is never logged.
/// </summary>
public sealed class NotesTile : ITileView
{
    private readonly SharedNotes _notes;
    private readonly Func<IDashboardHost> _host;
    private Border? _tile;
    private TileSize _size;
    private NotesChecklist? _overlay;

    public NotesTile(SharedNotes notes, Func<IDashboardHost> host)
    {
        _notes = notes;
        _host = host;
        _notes.Changed += OnChanged;
    }

    public TileKind Kind => TileKind.Notes;

    public FrameworkElement Build(TileSize size)
    {
        _size = size;
        _tile = DashChrome.Card(Draw());
        _tile.Cursor = Cursors.Hand;
        _tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenEditor(); };
        return _tile;
    }

    private Face Draw()
    {
        var f = Face.Tile(_size);
        var open = _notes.Items.Where(n => !n.Done).ToList();
        var count = Math.Min(open.Count, 99).ToString(CultureInfo.InvariantCulture);
        var ink = open.Count > 0 ? DashChrome.AccentText : DashChrome.Dim;
        switch (_size)
        {
            case TileSize.One:
                f.Dots(count, 14, 15, 3.4, 1.1, ink);
                f.Label("To do", 14, 69, size: 10);
                f.Icon("notes", 57, 57, 15, DashChrome.Dim);
                break;
            case TileSize.Wide:
                f.Circle(18, 21.5, 4, null, open.Count > 0 ? DashChrome.Accent : DashChrome.Dim, 1.4);
                f.Label(open.Count > 0 ? "Next" : "Notes", 29, 25, size: 10);
                if (open.Count > 1) f.Label($"+{open.Count - 1}", 164, 25, DashChrome.Text, At.End, 10);
                if (open.Count > 0) f.Lines(open[0].Text.ReplaceLineEndings(" "), 14, 48, 152, 2, 15, 19);
                else f.Text(_notes.Items.Count == 0 ? "Tap to add a note" : "All done", 14, 51, 15, FontWeights.Medium, DashChrome.Dim);
                break;
            default:
                f.Text("Notes", 14, 29, 15, FontWeights.Medium);
                f.Dots(count, 164, 15, 2.2, 0.8, ink, At.End);
                var list = open.Concat(_notes.Items.Where(n => n.Done)).ToList();
                if (list.Count > 4) f.Label($"+{list.Count - 4} more", 164 - Face.DotsWidth(count, 2.2, 0.8) - 9, 28, null, At.End, 9);
                NotesWidget.Rows(f, list.Take(4), 14, 63.3, 32, 150, 12.5, true);
                if (list.Count == 0) { f.Rule(14, 43.5, 150, 6, 1.6); f.Text("Tap to add a note", 14, 66, 12.5, null, DashChrome.Dim); }
                break;
        }
        return f;
    }

    private void OpenEditor()
    {
        _overlay?.Detach();
        _overlay = new NotesChecklist(
            _notes,
            new NotesChecklistTheme
            {
                Text = DashChrome.Text, Dim = DashChrome.Dim, Red = DashChrome.Accent,
                Caret = DashChrome.Text, Selection = DashChrome.Frozen(0x55, 0x55, 0x55), Font = DashChrome.Font,
            },
            requestFocus: box =>
            {
                _host().BeginTyping();
                box.Dispatcher.BeginInvoke(() => { box.Focus(); Keyboard.Focus(box); }, DispatcherPriority.Input);
            },
            endTyping: () => _host().EndTyping());

        var root = new DockPanel();
        var back = new Theme.PlateRow { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(4, 0, 4, 8) };
        back.Children.Add(DashChrome.Body("‹  Notes", 15, FontWeights.Medium));
        back.MouseLeftButtonUp += (_, e) => { e.Handled = true; _host().CloseOverlay(); };
        System.Windows.Automation.AutomationProperties.SetName(back, "Back");
        DockPanel.SetDock(back, WpfDock.Top);
        root.Children.Add(back);
        root.Children.Add(new Border
        {
            Background = DashChrome.CardFill, BorderBrush = DashChrome.Edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(22), Padding = new Thickness(16, 12, 14, 12),
            Child = _overlay.Build(),
        });
        _host().ShowOverlay(root);
    }

    // Changed anywhere (the overlay here, the desktop widget, a sync): redraw the face.
    private void OnChanged(object? from)
    {
        if (_tile is not null) _tile.Child = Draw();
    }

    public void Opened() { }

    public void Closed() { }

    public void Dispose()
    {
        _overlay?.Detach();
        _notes.Changed -= OnChanged;
    }
}
