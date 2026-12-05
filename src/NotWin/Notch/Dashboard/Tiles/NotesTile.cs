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
/// Notes tile (Quick Notes checklist, 2026-12-05): the shared list in the notch. 1×1 is an icon + label; 2×1 and 2×2
/// show the items read-only — a status dot (red open, unlit done) and the text, done rows dimmed. A click opens the
/// shared <see cref="NotesChecklist"/> editor in an overlay, where items are added, toggled, edited and deleted; the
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
        _tile = DashChrome.Tile(Face(size), center: size == TileSize.One);
        _tile.Cursor = Cursors.Hand;
        _tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenEditor(); };
        return _tile;
    }

    private FrameworkElement Face(TileSize size)
    {
        if (size == TileSize.One)
        {
            var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var icon = DashChrome.Icon("notes", 20);
            icon.Margin = new Thickness(0, 0, 0, 6);
            stack.Children.Add(icon);
            var label = DashChrome.Label("Notes");
            label.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(label);
            return stack;
        }

        var panel = new DockPanel();
        var header = DashChrome.Header("notes", "Notes");
        DockPanel.SetDock(header, WpfDock.Top);
        panel.Children.Add(header);

        if (_notes.Items.Count == 0)
        {
            var empty = DashChrome.Body("Tap to add a note", 13, FontWeights.Normal, DashChrome.Dim);
            empty.Margin = new Thickness(2, 8, 0, 0);
            panel.Children.Add(empty);
            return panel;
        }

        var rows = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        var max = size == TileSize.Big ? 6 : 2;
        foreach (var item in _notes.Items.Take(max)) rows.Children.Add(RowView(item));
        if (_notes.Items.Count > max)
            rows.Children.Add(DashChrome.Body($"+{_notes.Items.Count - max} more", 12, FontWeights.Normal, DashChrome.Dim));
        panel.Children.Add(new Border { ClipToBounds = true, Child = rows });
        return panel;
    }

    private static FrameworkElement RowView(NoteItem item)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var dot = new Border
        {
            Width = 11, Height = 11, CornerRadius = new CornerRadius(6),
            Background = item.Done ? DashChrome.Frozen(0x55, 0x55, 0x55) : DashChrome.Red,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0),
        };
        DockPanel.SetDock(dot, WpfDock.Left);
        row.Children.Add(dot);
        var text = DashChrome.Body(item.Text, 13, FontWeights.Normal, item.Done ? DashChrome.Dim : DashChrome.Text);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(text);
        return row;
    }

    private void OpenEditor()
    {
        _overlay?.Detach();
        _overlay = new NotesChecklist(
            _notes,
            new NotesChecklistTheme
            {
                Text = DashChrome.Text, Dim = DashChrome.Dim, Red = DashChrome.Red,
                Caret = DashChrome.Text, Selection = DashChrome.Frozen(0x55, 0x55, 0x55), Font = DashChrome.Font,
            },
            requestFocus: box =>
            {
                _host().BeginTyping();
                box.Dispatcher.BeginInvoke(() => { box.Focus(); Keyboard.Focus(box); }, DispatcherPriority.Input);
            },
            endTyping: () => _host().EndTyping());

        var root = new DockPanel();
        var back = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(4, 0, 4, 8) };
        back.Children.Add(DashChrome.Body("‹  Notes", 13, FontWeights.SemiBold));
        back.MouseLeftButtonUp += (_, e) => { e.Handled = true; _host().CloseOverlay(); };
        DockPanel.SetDock(back, WpfDock.Top);
        root.Children.Add(back);
        root.Children.Add(new Border
        {
            Background = DashChrome.TileBrush, CornerRadius = new CornerRadius(22), Padding = new Thickness(14, 10, 14, 10),
            Child = _overlay.Build(),
        });
        _host().ShowOverlay(root);
    }

    // Changed anywhere (the overlay here, the desktop widget, a sync): redraw the face.
    private void OnChanged(object? from)
    {
        if (_tile is not null) _tile.Child = Face(_size);
    }

    public void Opened() { }

    public void Closed() { }

    public void Dispose()
    {
        _overlay?.Detach();
        _notes.Changed -= OnChanged;
    }
}
