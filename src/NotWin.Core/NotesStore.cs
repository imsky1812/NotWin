using System.Text;

namespace NotWin.Core;

/// <summary>
/// The Quick Notes checklist store (spec §6.4, list model 2026-12-05): <c>%AppData%\NotWin\notes.txt</c>, UTF-8,
/// written through a temp file and an atomic replace so a crash never leaves it half written. The file now holds the
/// JSON written by <see cref="NotesFormat"/>; a legacy plain-text note is migrated on read (one open item per line).
/// Sync still copies <c>notes.txt</c> byte-for-byte, so the format change is invisible to it. The text is never logged.
/// </summary>
public sealed class NotesStore(string directory)
{
    private const string FileName = "notes.txt";

    public IReadOnlyList<NoteItem> Load()
    {
        try
        {
            var path = Path.Combine(directory, FileName);
            return NotesFormat.Parse(File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public void Save(IReadOnlyList<NoteItem> items)
    {
        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, FileName);
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var w = new StreamWriter(fs, new UTF8Encoding(false)))
            {
                w.Write(NotesFormat.Serialize(items));
                w.Flush();
                fs.Flush(flushToDisk: true);
            }
            if (File.Exists(target)) File.Replace(temp, target, null);
            else File.Move(temp, target);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
