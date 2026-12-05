using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NotWin.Core;
using NotWin.Core.Widgets;
using NotWin.Notch.Dashboard;
using WpfDock = System.Windows.Controls.Dock;

namespace NotWin.Widgets;

/// <summary>
/// Quick Notes (2026-12-05): the shared checklist on the desktop. "NOTES" and a line per item — a status dot (red
/// open, unlit done) and the text, done rows dimmed; "TAP TO ADD A NOTE" when empty. A click opens
/// <see cref="NotesEditorPopup"/> next to the widget, where items are added, toggled, edited and deleted (desktop
/// widgets cannot take the keyboard). Redraws whenever the list changes anywhere. The item text is never logged.
/// </summary>
public sealed class NotesWidget : IDesktopWidget
{
    private readonly SharedNotes _notes;
    private Border? _host;
    private WidgetSize _size;
    private RectI _screen;
    private NotesEditorPopup? _popup;

    public NotesWidget(SharedNotes notes)
    {
        _notes = notes;
        _notes.Changed += OnChanged;
    }

    public WidgetKind Kind => WidgetKind.Notes;

    public FrameworkElement Build(WidgetSize size)
    {
        _size = size;
        _host = new Border { Background = Brushes.Transparent, Cursor = Cursors.Hand };
        _host.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenEditor(); };
        Fill();
        return _host;
    }

    public void Placed(RectI screen, RectI monitor) => _screen = screen;

    private void OnChanged(object? from) => Fill();

    private void Fill()
    {
        if (_host is null) return;
        var panel = new DockPanel();

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var pencil = TileChrome.Icon("pencil", 13, WidgetTheme.Dim);
        pencil.Margin = new Thickness(0, 0, 7, 0);
        pencil.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(pencil);
        var headLabel = WidgetTheme.Label("NOTES");
        headLabel.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(headLabel);
        DockPanel.SetDock(head, WpfDock.Top);
        panel.Children.Add(head);

        if (_notes.Items.Count == 0)
        {
            panel.Children.Add(WidgetTheme.Body("TAP TO ADD A NOTE", 16, FontWeights.Normal, WidgetTheme.Dim));
        }
        else
        {
            var rows = new StackPanel();
            var max = _size.H == 1 ? 3 : 8; // how many lines fit before the card clips
            foreach (var item in _notes.Items.Take(max)) rows.Children.Add(RowView(item));
            if (_notes.Items.Count > max)
                rows.Children.Add(WidgetTheme.Body($"+{_notes.Items.Count - max} more", 14, FontWeights.Normal, WidgetTheme.Dim));
            panel.Children.Add(rows);
        }

        _host.Child = new Border { ClipToBounds = true, Child = panel };
    }

    private static FrameworkElement RowView(NoteItem item)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
        var dot = new Border
        {
            Width = 13, Height = 13, CornerRadius = new CornerRadius(7),
            Background = item.Done ? WidgetTheme.Unlit : TileChrome.Red,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
        };
        DockPanel.SetDock(dot, WpfDock.Left);
        row.Children.Add(dot);
        var text = WidgetTheme.Body(item.Text, 16, FontWeights.Normal, item.Done ? WidgetTheme.Dim : WidgetTheme.Text);
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(text);
        return row;
    }

    private void OpenEditor()
    {
        _popup?.CloseIfOpen();
        _popup = new NotesEditorPopup(_notes);
        _popup.ShowNextTo(_screen);
    }

    public void Dispose()
    {
        _notes.Changed -= OnChanged;
        _popup?.CloseIfOpen();
    }
}

/// <summary>The Notes widget's editor: the shared <see cref="NotesChecklist"/> in the widgets' theme, in a popup.</summary>
public sealed class NotesEditorPopup : EditorPopupWindow
{
    private readonly NotesChecklist _checklist;

    public NotesEditorPopup(SharedNotes notes) : this(Build(notes)) { }

    private NotesEditorPopup((NotesChecklist list, FrameworkElement content) built) : base(built.content, 320, themed: true)
    {
        _checklist = built.list;
        Closed += (_, _) => _checklist.Detach();
    }

    /// <summary>The texts shown in the rows now (tests).</summary>
    public IReadOnlyList<string> RowTexts => _checklist.RowTexts;

    private static (NotesChecklist, FrameworkElement) Build(SharedNotes notes)
    {
        var list = new NotesChecklist(notes, new NotesChecklistTheme
        {
            Text = WidgetTheme.Text, Dim = WidgetTheme.Dim, Red = TileChrome.Red,
            Caret = WidgetTheme.Text, Selection = TileChrome.Frozen(0x88, 0x88, 0x88), Font = TileChrome.Font,
        });
        var panel = new DockPanel();
        var head = WidgetTheme.Label("NOTES · ESC TO CLOSE");
        head.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(head, WpfDock.Top);
        panel.Children.Add(head);
        var body = list.Build();
        body.MinHeight = 120;
        body.MaxHeight = 320;
        panel.Children.Add(body);
        return (list, panel);
    }
}
