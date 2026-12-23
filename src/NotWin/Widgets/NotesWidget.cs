using System.Globalization;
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
/// Quick Notes (2026-12-05, redesigned 2026-12-22): the shared checklist on the desktop. 2×1 the next open note large;
/// 4×2 that note beside the rest of the list; 2×2 the list, open notes first, done ones ticked and struck through;
/// "TAP TO ADD A NOTE" when empty. A click opens <see cref="NotesEditorPopup"/> next to the widget, where items are
/// added, toggled, edited and deleted (desktop widgets cannot take the keyboard). Redraws whenever the list changes
/// anywhere. The item text is never logged.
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
        var f = Face.Card(_size);
        var open = _notes.Items.Where(n => !n.Done).ToList();
        var list = open.Concat(_notes.Items.Where(n => n.Done)).ToList();
        if (_size.W == 2 && _size.H == 2)
        {
            f.Text("Notes", 20, 40, 20, FontWeights.Medium);
            var count = open.Count.ToString(CultureInfo.InvariantCulture);
            f.Dots(count, 264, 21, 2.8, 1, open.Count > 0 ? WidgetTheme.AccentText : WidgetTheme.Dim, At.End);
            if (list.Count > 5) f.Label($"+{list.Count - 5} more", 264 - Face.DotsWidth(count, 2.8, 1) - 12, 40, null, At.End);
            Rows(f, list.Take(5), 20, 88, 42, 244, 15, true);
        }
        else if (_size.H == 1)
        {
            f.Circle(27, 31, 6.2, null, open.Count > 0 ? TileChrome.Accent : WidgetTheme.Dim, 1.8);
            f.Label(open.Count > 0 ? "Next" : "Notes", 44, 35);
            if (open.Count > 1) f.Label($"+{open.Count - 1}", 264, 35, WidgetTheme.Text, At.End, 12);
            if (open.Count > 0) f.Lines(open[0].Text, 20, 74, 244, 2, 24, 28);
        }
        else
        {
            f.Label(open.Count > 0 ? "Next" : "Notes", 24, 38, open.Count > 0 ? WidgetTheme.AccentText : null, size: 12);
            if (open.Count > 0)
            {
                var text = open[0].Text;
                if (text.Length <= 36) f.Lines(text, 22, 84, 250, 3, 40, 42);
                else f.Lines(text, 23, 74, 250, 5, 26, 30);
                list.Remove(open[0]);
            }
            if (open.Count > 1)
            {
                var more = (open.Count - 1).ToString(CultureInfo.InvariantCulture);
                f.Dots(more, 24, 234, 3, 1.1);
                f.Label("More open", 24 + Face.DotsWidth(more, 3, 1.1) + 9, 256, size: 12);
            }
            Rows(f, list.Take(5), 300, 47, 50, 256, 16, false);
        }
        if (_notes.Items.Count == 0) f.Text("TAP TO ADD A NOTE", _size.W == 4 ? 24 : 20, _size.H == 1 ? 74 : 96, 16, null, WidgetTheme.Dim);
        else if (open.Count == 0 && !(_size.W == 2 && _size.H == 2)) f.Text("All done", _size.W == 4 ? 22 : 20, _size.W == 4 ? 84 : 80, _size.W == 4 ? 40 : 24, FontWeights.Medium, WidgetTheme.Dim);
        _host.Child = f;
    }

    /// <summary>Checklist rows: a ring (ticked when done), the text, dotted rules between. Everything follows the text's size.</summary>
    internal static void Rows(Face f, IEnumerable<NoteItem> items, double x, double y, double pitch, double width, double size, bool ruleAbove)
    {
        var k = Math.Min(1, size / 15);
        var r = 7 * k;
        var first = true;
        foreach (var item in items)
        {
            if (ruleAbove || !first) f.Rule(x, y - pitch * 0.62, width, 6, 1.6);
            first = false;
            var mid = y - 5 * k;
            if (item.Done)
            {
                f.Circle(x + r, mid, r, f.Inks.Unlit);
                f.Line(x + 4 * k, mid, x + 6.4 * k, mid + 2.6 * k, f.Inks.Text, 1.6 * k);
                f.Line(x + 6.4 * k, mid + 2.6 * k, x + 10.4 * k, mid - 2.4 * k, f.Inks.Text, 1.6 * k);
            }
            else f.Circle(x + r, mid, r, null, f.Inks.Dim, 1.6 * k);
            var text = f.Text(item.Text.ReplaceLineEndings(" "), x + 24 * k, y, size, FontWeights.Medium, item.Done ? f.Inks.Dim : null, max: width - 24 * k);
            if (item.Done) text.TextDecorations = TextDecorations.Strikethrough;
            y += pitch;
        }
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
            Text = WidgetTheme.Text, Dim = WidgetTheme.Dim, Red = TileChrome.Accent,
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
