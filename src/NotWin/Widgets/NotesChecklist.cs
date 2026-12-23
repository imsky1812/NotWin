using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using NotWin.Core;
using NotWin.Notch.Dashboard;
using WpfDock = System.Windows.Controls.Dock;

namespace NotWin.Widgets;

/// <summary>Brushes and font for a <see cref="NotesChecklist"/> — DashChrome in the notch, WidgetTheme on the desktop.</summary>
public sealed class NotesChecklistTheme
{
    public required Brush Text { get; init; }
    public required Brush Dim { get; init; }
    public required Brush Red { get; init; }
    public required Brush Caret { get; init; }
    public required Brush Selection { get; init; }
    public required FontFamily Font { get; init; }
}

/// <summary>
/// The Quick Notes checklist UI (2026-12-05), shared by the notch's Notes overlay and the desktop Notes editor popup:
/// one row per item — a ring (ticked when done), a dotted rule below, like the tiles; the ring toggles on click, the item text (edited in
/// place), and a delete chip — plus an "add" box at the bottom. Themed by the caller and given a focus strategy, since
/// the notch must ask for the keyboard (<c>BeginTyping</c>) before focusing a box while a desktop popup focuses
/// directly. Self-made changes update rows in place; a change from elsewhere (a sync) rebuilds unless a box is being
/// typed in. The item text is never logged.
/// </summary>
public sealed class NotesChecklist
{
    private sealed class Row
    {
        public required string Id;
        public required FrameworkElement Element;
        public required Border Dot;
        public required TextBox Box;
    }

    private readonly SharedNotes _notes;
    private readonly NotesChecklistTheme _t;
    private readonly Action<TextBox> _requestFocus;
    private readonly Action _endTyping;
    private readonly StackPanel _rowsPanel = new();
    private readonly List<Row> _rows = [];
    private TextBox? _addBox;
    private bool _quiet; // showing someone else's change, not the user's typing

    public NotesChecklist(
        SharedNotes notes, NotesChecklistTheme theme,
        Action<TextBox>? requestFocus = null, Action? endTyping = null)
    {
        _notes = notes;
        _t = theme;
        _requestFocus = requestFocus ?? (box => { box.Focus(); Keyboard.Focus(box); });
        _endTyping = endTyping ?? (() => { });
        _notes.Changed += OnChanged;
    }

    /// <summary>The texts shown in the rows now, top to bottom (tests / callers that mirror the list).</summary>
    public IReadOnlyList<string> RowTexts => _rows.Select(r => r.Box.Text).ToList();

    /// <summary>Builds the checklist: a scrolling list of rows above a fixed "add" box.</summary>
    public FrameworkElement Build()
    {
        var root = new DockPanel();
        var add = AddRow();
        DockPanel.SetDock(add, WpfDock.Bottom);
        root.Children.Add(add);
        BuildRows();
        var scroll = new ScrollViewer
        {
            Content = _rowsPanel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        if (Application.Current?.TryFindResource("ScrollBar.Thin") is Style thin) scroll.Resources[typeof(System.Windows.Controls.Primitives.ScrollBar)] = thin;
        root.Children.Add(scroll);
        return root;
    }

    /// <summary>Stops listening (call when the host popup / overlay closes).</summary>
    public void Detach() => _notes.Changed -= OnChanged;

    private void BuildRows()
    {
        _rowsPanel.Children.Clear();
        _rows.Clear();
        if (_notes.Items.Count == 0)
        {
            _rowsPanel.Children.Add(new TextBlock
            {
                Text = "No notes yet", FontFamily = _t.Font, FontSize = 13, Foreground = _t.Dim,
                Margin = new Thickness(2, 4, 0, 10),
            });
            return;
        }
        foreach (var item in _notes.Items) AddRowElement(item);
    }

    private void AddRowElement(NoteItem item)
    {
        var row = new DockPanel();

        var dot = new Border
        {
            Width = 14, Height = 14, CornerRadius = new CornerRadius(7), BorderBrush = _t.Dim, Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 11, 0),
        };
        DockPanel.SetDock(dot, WpfDock.Left);
        row.Children.Add(dot);

        var del = new TextBlock
        {
            Text = "✕", FontFamily = _t.Font, FontSize = 12, Foreground = _t.Dim, Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 2, 0),
        };
        del.MouseEnter += (_, _) => del.Foreground = _t.Text;
        del.MouseLeave += (_, _) => del.Foreground = _t.Dim;
        DockPanel.SetDock(del, WpfDock.Right);
        row.Children.Add(del);

        var box = new TextBox
        {
            Text = item.Text, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
            CaretBrush = _t.Caret, SelectionBrush = _t.Selection,
            FontFamily = _t.Font, FontSize = 13, Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center,
            AcceptsReturn = false, AcceptsTab = false, AllowDrop = false, TextWrapping = TextWrapping.Wrap,
        };
        row.Children.Add(box);
        System.Windows.Automation.AutomationProperties.SetName(box, "Note");
        Theme.Plate.SetPressable(del, true);
        System.Windows.Automation.AutomationProperties.SetName(del, "Remove this note");

        var line = new Line
        {
            X2 = 1, Stretch = Stretch.Fill, Stroke = _t.Dim, Opacity = 0.45, StrokeThickness = 1.5, StrokeDashArray = [0, 4], StrokeDashCap = PenLineCap.Round,
            Margin = new Thickness(2, 7, 2, 7),
        };
        var r = new Row { Id = item.Id, Element = new StackPanel { Children = { row, line } }, Dot = dot, Box = box };
        Mark(r, item.Done);
        _rows.Add(r);

        dot.MouseLeftButtonUp += (_, e) => { e.Handled = true; Toggle(r); };
        del.MouseLeftButtonUp += (_, e) => { e.Handled = true; Remove(r); };
        WireBox(box, () => CommitRow(r));

        _rowsPanel.Children.Add(r.Element);
    }

    private void Mark(Row r, bool done)
    {
        System.Windows.Automation.AutomationProperties.SetName(r.Dot, done ? "Done" : "Not done");
        r.Dot.BorderThickness = new Thickness(done ? 0 : 1.5);
        r.Dot.Background = done ? new SolidColorBrush(((SolidColorBrush)_t.Dim).Color) { Opacity = 0.35 } : Brushes.Transparent; // see-through still takes clicks
        r.Dot.Child = !done ? null : new Polyline
        {
            Points = [new(4, 7), new(6.4, 9.6), new(10.2, 4.6)], Stroke = _t.Text, StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        };
        r.Box.Foreground = done ? _t.Dim : _t.Text;
        r.Box.TextDecorations = done ? TextDecorations.Strikethrough : null;
    }

    private FrameworkElement AddRow()
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var plus = new Border
        {
            Width = 14, Height = 14, CornerRadius = new CornerRadius(7), BorderBrush = _t.Red,
            BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 11, 0),
        };
        DockPanel.SetDock(plus, WpfDock.Left);
        row.Children.Add(plus);

        _addBox = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = _t.Text,
            CaretBrush = _t.Caret, SelectionBrush = _t.Selection, FontFamily = _t.Font, FontSize = 13,
            Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center,
            AcceptsReturn = false, AcceptsTab = false, AllowDrop = false,
        };
        System.Windows.Automation.AutomationProperties.SetName(_addBox, "Add a note");
        var placeholder = new TextBlock
        {
            Text = "Add a note", FontFamily = _t.Font, FontSize = 13, Foreground = _t.Dim, IsHitTestVisible = false,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1, 0, 0, 0),
        };
        _addBox.TextChanged += (_, _) => placeholder.Visibility = _addBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _addBox.PreviewKeyDown += (_, e) => { if (e.Key == Key.Return) { e.Handled = true; CommitAdd(); } };
        _addBox.PreviewMouseLeftButtonDown += (_, _) => Focus(_addBox);
        _addBox.LostKeyboardFocus += (_, e) => { if (e.NewFocus is not TextBox) _endTyping(); };
        row.Children.Add(new Grid { Children = { _addBox, placeholder } });
        return row;
    }

    private void WireBox(TextBox box, Action commit)
    {
        box.PreviewMouseLeftButtonDown += (_, _) => Focus(box);
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Return) { e.Handled = true; commit(); if (_addBox is not null) Focus(_addBox); }
        };
        box.LostKeyboardFocus += (_, e) =>
        {
            commit();
            if (e.NewFocus is not TextBox) _endTyping();
        };
    }

    // The notch never takes focus on its own: the caller's requestFocus asks for the keyboard first.
    private void Focus(TextBox box)
    {
        if (box.IsKeyboardFocused) return;
        _requestFocus(box);
    }

    private void Toggle(Row r)
    {
        _notes.Toggle(r.Id, this);
        var item = _notes.Items.FirstOrDefault(i => i.Id == r.Id);
        if (item is null) return;
        Mark(r, item.Done);
    }

    private void Remove(Row r)
    {
        _notes.Remove(r.Id, this);
        DropRow(r);
    }

    private void CommitRow(Row r)
    {
        if (_quiet) return;
        var text = r.Box.Text.Trim();
        if (text.Length == 0) { _notes.SetText(r.Id, text, this); DropRow(r); return; }
        _notes.SetText(r.Id, text, this);
    }

    private void CommitAdd()
    {
        if (_addBox is null) return;
        var item = _notes.Add(_addBox.Text, this);
        if (item is null) return;
        _addBox.Text = "";
        if (_rows.Count == 0) _rowsPanel.Children.Clear(); // drop the "No notes yet" placeholder
        AddRowElement(item);
    }

    private void DropRow(Row r)
    {
        _rowsPanel.Children.Remove(r.Element);
        _rows.Remove(r);
        if (_rows.Count == 0) BuildRows(); // show the empty placeholder again
    }

    // A change from elsewhere (the other surface, a sync): reflect it, unless the user is typing here.
    private void OnChanged(object? from)
    {
        if (ReferenceEquals(from, this)) return;
        if (_rows.Any(r => r.Box.IsKeyboardFocused) || _addBox?.IsKeyboardFocused == true) return;
        _quiet = true;
        try { BuildRows(); }
        finally { _quiet = false; }
    }
}
