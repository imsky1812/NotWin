using System.IO;
using NotWin.Core.Texts;

namespace NotWin.Apps.Notes;

/// <summary>One tab: a file, or a note that was never saved.</summary>
internal sealed class Page
{
    public string? Path { get; private set; }
    public TextForm Form { get; set; } = TextForm.New;
    public string Text { get; set; } = "";
    public int Caret { get; set; }
    public TextHistory History { get; private set; } = new("");

    /// <summary>What the file holds; null: not on the disk.</summary>
    private string? _saved;
    private TextForm _savedForm = TextForm.New;
    private DateTime _stamp;

    public string Name => Path is { } p ? System.IO.Path.GetExtension(p).Equals(".txt", StringComparison.OrdinalIgnoreCase) ? System.IO.Path.GetFileNameWithoutExtension(p) : System.IO.Path.GetFileName(p) : TextFacts.Title(Text) is { Length: > 0 } t ? t : "Untitled";
    public bool Unsaved => _saved is null ? Text.Length > 0 || Path is not null : Text != _saved || Form != _savedForm;

    /// <summary>Notes and Markdown are read as a page; anything else as it is.</summary>
    public bool IsNote => Text.Length <= NoteEditor.Most && (Path is null || System.IO.Path.GetExtension(Path).ToLowerInvariant() is ".txt" or ".md" or "") && !Text.Contains('\0');

    public static Page Read(string path)
    {
        var p = new Page { Path = path };
        p.Reload();
        return p;
    }

    /// <summary>For a name that does not exist yet: saved there the first time.</summary>
    public static Page New(string? path = null) => new() { Path = path };

    public static Page Again(string? path, string text, TextForm form, int caret)
    {
        var p = new Page { Path = path, Form = form, Text = text, Caret = caret, History = new(text) };
        if (path is null) return p;
        try { (p._saved, p._savedForm) = TextFile.Read(Bytes(path)); p._stamp = File.GetLastWriteTimeUtc(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return p;
    }

    public void Reload()
    {
        var stamp = File.GetLastWriteTimeUtc(Path!);
        (Text, Form) = TextFile.Read(Bytes(Path!));
        (_saved, _savedForm, _stamp, History) = (Text, Form, stamp, new(Text));
    }

    private static byte[] Bytes(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (s.Length > 100_000_000) throw new IOException("too large");
        var b = new byte[s.Length];
        s.ReadExactly(b);
        return b;
    }

    public void Save(string path)
    {
        var b = TextFile.Write(Text, Form);
        using (var s = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read)) { s.SetLength(b.Length); s.Position = 0; s.Write(b); } // room is made first: a full disk is noticed before anything is lost
        (Path, _saved, _savedForm, _stamp) = (path, Text, Form, File.GetLastWriteTimeUtc(path));
    }

    /// <summary>Another program wrote the file since it was read here.</summary>
    public bool ChangedOutside()
    {
        if (Path is null || _saved is null || !File.Exists(Path)) return false;
        var now = File.GetLastWriteTimeUtc(Path);
        if (now == _stamp) return false;
        _stamp = now; // asked once
        return true;
    }
}
