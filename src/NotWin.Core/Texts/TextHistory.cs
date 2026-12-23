namespace NotWin.Core.Texts;

/// <summary>Replace <see cref="Length"/> letters at <see cref="At"/> with <see cref="Put"/>, then the caret goes to <see cref="Caret"/>.</summary>
public sealed record TextEdit(int At, int Length, string Put, int Caret);

/// <summary>Undo and redo for an editor that only says what its text is now. Letters typed in one go are one step.</summary>
public sealed class TextHistory(string text)
{
    private sealed record Step(int At, string Gone, string Came, DateTime When);

    private const int Most = 1000;
    private readonly List<Step> _undo = [], _redo = [];

    public string Now { get; private set; } = text;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>The text after a change by the user.</summary>
    public void Note(string text, DateTime when)
    {
        if (text == Now) return;
        var (a, b) = (Now, text);
        var start = 0;
        while (start < a.Length && start < b.Length && a[start] == b[start]) start++;
        if (start > 0 && (start < a.Length && a[start] == '\n' || start < b.Length && b[start] == '\n') && (start < a.Length ? a[start - 1] : b[start - 1]) == '\r') start--; // never half a line end
        var end = 0;
        while (end < a.Length - start && end < b.Length - start && a[^(end + 1)] == b[^(end + 1)]) end++;
        if (end > 0 && end < Math.Max(a.Length, b.Length) - start && a[^end] == '\n') end--;
        var step = new Step(start, a[start..^end], b[start..^end], when);
        Now = text;
        _redo.Clear();
        if (_undo.Count > 0 && _undo[^1] is var last && (when - last.When).TotalSeconds < 1.5 && Joined(last, step) is { } one) _undo[^1] = one;
        else _undo.Add(step);
        if (_undo.Count > Most) _undo.RemoveAt(0);
    }

    // Typing on, or taking letters away one after the other; a new line starts a new step.
    private static Step? Joined(Step a, Step b)
    {
        if (b.Came.Contains('\n') || b.Gone.Contains('\n') || a.Came.Contains('\n') || a.Gone.Contains('\n')) return null;
        if (b.Gone.Length == 0 && b.Came.Length == 1 && b.At == a.At + a.Came.Length && a.Came.Length > 0 && !(b.Came[0] == ' ' && a.Came[^1] != ' ')) return a with { Came = a.Came + b.Came, When = b.When };
        if (b.Came.Length == 0 && b.Gone.Length == 1 && a.Came.Length == 0 && b.At == a.At - 1) return new(b.At, b.Gone + a.Gone, "", b.When);
        return null;
    }

    public TextEdit? Undo()
    {
        if (_undo.Count == 0) return null;
        var s = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(s);
        Now = Now[..s.At] + s.Gone + Now[(s.At + s.Came.Length)..];
        return new(s.At, s.Came.Length, s.Gone, s.At + s.Gone.Length);
    }

    public TextEdit? Redo()
    {
        if (_redo.Count == 0) return null;
        var s = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(s with { When = default });
        Now = Now[..s.At] + s.Came + Now[(s.At + s.Gone.Length)..];
        return new(s.At, s.Gone.Length, s.Came, s.At + s.Came.Length);
    }
}
