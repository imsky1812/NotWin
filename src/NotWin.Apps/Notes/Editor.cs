using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace NotWin.Apps.Notes;

/// <summary>A text box as Notepad needs it: plain text with \r\n line ends, counted in letters. Undo is Notepad's own.</summary>
internal abstract class Editor
{
    public abstract TextBoxBase Box { get; }
    public abstract string Text { get; }
    public abstract int Start { get; }
    public abstract int Length { get; }

    /// <summary>The user changed the text, or <see cref="Replace"/> did.</summary>
    public event Action? Changed;
    public event Action? Moved;
    protected void OnChanged() => Changed?.Invoke();
    protected void OnMoved() => Moved?.Invoke();

    public abstract void Select(int start, int length);
    public abstract void Replace(int start, int length, string with);
    public abstract void Dress(FontFamily font, double zoom, bool wrap);
    public abstract SpellingError? Misspelt();

    public string Selected => Text.Substring(Start, Length);
    public void Insert(string text) { var at = Start; Replace(at, Length, text); Select(at + text.Length, 0); }

    private static readonly ControlTemplate Shape = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="TextBoxBase" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <ScrollViewer x:Name="PART_ContentHost" Focusable="False" />
        </ControlTemplate>
        """);

    protected static void Plain(TextBoxBase b)
    {
        b.Template = Shape;
        b.AcceptsReturn = b.AcceptsTab = true;
        b.IsUndoEnabled = false;
        (b.Background, b.BorderThickness, b.FocusVisualStyle) = (Look.Clear, new(0), null);
        (b.Foreground, b.CaretBrush, b.SelectionBrush, b.SelectionOpacity) = (Look.Text, Look.Accent, Look.Text, .26); // it is drawn over the letters
        b.IsInactiveSelectionHighlightEnabled = true; // what was found is seen while the search field has the caret
        b.Resources[SystemColors.InactiveSelectionHighlightBrushKey] = Look.Text;
        b.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        b.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        if (Application.Current?.TryFindResource("ScrollBar.Thin") is Style thin) b.Resources[typeof(ScrollBar)] = thin;
        System.Windows.Automation.AutomationProperties.SetName(b, "Text");
    }
}

/// <summary>For big files, code and long lines.</summary>
internal sealed class PlainEditor : Editor
{
    private readonly TextBox _box = new();
    public override TextBoxBase Box => _box;
    public override string Text => _box.Text;
    public override int Start => _box.SelectionStart;
    public override int Length => _box.SelectionLength;

    public PlainEditor(string text)
    {
        Plain(_box);
        _box.Text = text;
        _box.Padding = new(38, 34, 20, 20);
        _box.TextChanged += (_, _) => OnChanged();
        _box.SelectionChanged += (_, _) => OnMoved();
    }

    public override void Select(int start, int length)
    {
        _box.Select(start, length);
        if (_box.IsLoaded && _box.GetLineIndexFromCharacterIndex(start) is >= 0 and var line) _box.ScrollToLine(line);
    }

    public override void Replace(int start, int length, string with)
    {
        _box.Select(start, length);
        _box.SelectedText = with;
    }

    public override void Dress(FontFamily font, double zoom, bool wrap)
    {
        (_box.FontFamily, _box.FontSize) = (font, 15 * zoom);
        _box.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
    }

    public override SpellingError? Misspelt() => _box.GetSpellingError(_box.CaretIndex);
}

/// <summary>For notes: the first line stands as a title and a line ending in ":" as a heading. The text stays plain.</summary>
internal sealed class NoteEditor : Editor
{
    public const int Most = 60_000;
    private const double Wide = 640;
    private readonly RichTextBox _box = new();
    private double _zoom = 1;
    private string? _text;
    private bool _dressing;

    public override TextBoxBase Box => _box;
    public override string Text => _text ??= Read();
    public override int Start => At(_box.Selection.Start);
    public override int Length => At(_box.Selection.End) - Start;

    public NoteEditor(string text)
    {
        Plain(_box);
        _box.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        _box.Document = new FlowDocument();
        _box.Document.Blocks.AddRange(Lines(text));
        // Nothing here has looks of its own: no bold, no lists, no pasted fonts.
        foreach (var c in new[]
        {
            EditingCommands.ToggleBold, EditingCommands.ToggleItalic, EditingCommands.ToggleUnderline, EditingCommands.ToggleBullets, EditingCommands.ToggleNumbering, EditingCommands.ToggleSubscript, EditingCommands.ToggleSuperscript,
            EditingCommands.AlignCenter, EditingCommands.AlignJustify, EditingCommands.AlignLeft, EditingCommands.AlignRight, EditingCommands.IncreaseFontSize, EditingCommands.DecreaseFontSize, EditingCommands.IncreaseIndentation, EditingCommands.DecreaseIndentation,
        }) _box.CommandBindings.Add(new(c, (_, _) => { }, (_, e) => { e.CanExecute = true; e.Handled = true; }));
        // A line break inside a paragraph, and a tab that would indent it: both as in any text file.
        _box.CommandBindings.Add(new(EditingCommands.EnterLineBreak, (_, _) => EditingCommands.EnterParagraphBreak.Execute(null, _box)));
        _box.CommandBindings.Add(new(EditingCommands.TabForward, (_, _) => Insert("\t")));
        _box.CommandBindings.Add(new(EditingCommands.TabBackward, (_, _) => { }));
        _box.TextChanged += (_, _) =>
        {
            if (_dressing) return;
            _text = null;
            Style();
            OnChanged();
        };
        _box.SelectionChanged += (_, _) => OnMoved();
        _box.SizeChanged += (_, _) => Sides();
    }

    private static IEnumerable<Paragraph> Lines(string text) => text.Split("\r\n").Select(l => new Paragraph(new Run(l)) { Margin = new(0) });

    private static string Of(Paragraph p) => p.Inlines.Count == 1 && p.Inlines.FirstInline is Run r ? r.Text : new TextRange(p.ContentStart, p.ContentEnd).Text;

    private string Read()
    {
        var s = new StringBuilder();
        foreach (var b in _box.Document.Blocks)
        {
            if (b != _box.Document.Blocks.FirstBlock) s.Append("\r\n");
            if (b is Paragraph p) s.Append(Of(p));
        }
        return s.ToString();
    }

    private int At(TextPointer to)
    {
        var n = 0;
        foreach (var b in _box.Document.Blocks)
        {
            if (b is not Paragraph p) continue;
            if (to.CompareTo(p.ContentEnd) <= 0) return to.CompareTo(p.ContentStart) <= 0 ? n : n + new TextRange(p.ContentStart, to).Text.Length;
            n += Of(p).Length + 2;
        }
        return Math.Max(0, n - 2);
    }

    private (Paragraph P, int Offset) Line(int at)
    {
        Paragraph last = null!;
        foreach (var p in _box.Document.Blocks.OfType<Paragraph>())
        {
            var n = Of(p).Length;
            last = p;
            if (at <= n + 1 || p == _box.Document.Blocks.LastBlock) return (p, Math.Clamp(at, 0, n));
            at -= n + 2;
        }
        return (last, 0);
    }

    private TextPointer Pointer(int at)
    {
        var (p, left) = Line(at);
        for (var t = p.ContentStart; t is not null && t.CompareTo(p.ContentEnd) < 0; t = t.GetNextContextPosition(LogicalDirection.Forward))
        {
            if (t.GetPointerContext(LogicalDirection.Forward) != TextPointerContext.Text) continue;
            var n = t.GetTextRunLength(LogicalDirection.Forward);
            if (left <= n) return t.GetPositionAtOffset(left)!;
            left -= n;
        }
        return p.ContentEnd;
    }

    public override void Select(int start, int length)
    {
        _box.Selection.Select(Pointer(start), Pointer(start + length));
        (_box.Selection.Start.Parent as FrameworkContentElement)?.BringIntoView();
    }

    public override void Replace(int start, int length, string with)
    {
        var (first, from) = Line(start);
        var (last, to) = Line(start + length);
        var blocks = _box.Document.Blocks;
        _dressing = true;
        try
        {
            var made = Lines(Of(first)[..from] + with.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n") + Of(last)[to..]).ToList();
            foreach (var p in made) blocks.InsertBefore(first, p);
            for (Block? b = first; b is not null;)
            {
                var next = b == last ? null : b.NextBlock;
                blocks.Remove(b);
                b = next;
            }
        }
        finally { _dressing = false; }
        _text = null;
        Style();
        Select(start + with.Length, 0);
        OnChanged();
    }

    public override void Dress(FontFamily font, double zoom, bool wrap)
    {
        _zoom = zoom;
        (_box.Document.FontFamily, _box.Document.FontSize) = (font, 18 * zoom);
        _box.Document.Foreground = Look.Text;
        _box.Document.TextAlignment = TextAlignment.Left;
        Style();
        Sides();
    }

    private void Style()
    {
        var was = _dressing;
        _dressing = true;
        foreach (var p in _box.Document.Blocks.OfType<Paragraph>())
        {
            var title = p == _box.Document.Blocks.FirstBlock;
            var words = Of(p);
            var (size, line, weight, below) = title && words.Length <= 120 ? (50 * _zoom, 58 * _zoom, FontWeights.Medium, 8 * _zoom)
                : (18 * _zoom, 29 * _zoom, words.Length is > 1 and < 80 && words[^1] == ':' ? FontWeights.SemiBold : FontWeights.Normal, 0);
            if (p.FontSize != size) p.FontSize = size;
            if (p.LineHeight != line) p.LineHeight = line;
            if (p.FontWeight != weight) p.FontWeight = weight;
            if (p.Margin.Bottom != below) p.Margin = new(0, 0, 0, below);
        }
        _dressing = was;
    }

    private void Sides()
    {
        var side = Math.Max(28, (_box.ActualWidth - Wide * Math.Max(1, _zoom)) / 2);
        _box.Document.PagePadding = new(side, 58, side, 30);
    }

    public override SpellingError? Misspelt() => _box.GetSpellingError(_box.CaretPosition);
}
