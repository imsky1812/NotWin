using System.Text.Json;

namespace NotWin.Core;

/// <summary>
/// Reads and writes the Quick Notes checklist (2026-12-05) as JSON, and migrates a legacy plain-text note into items
/// (2026-12-05): a non-JSON file becomes one open item per non-empty line. Pure and unit-tested; <see cref="NotesStore"/>
/// does the file IO. Any malformed JSON degrades to the legacy path rather than throwing. The note text is never logged.
/// </summary>
public static class NotesFormat
{
    private sealed class Dto
    {
        public string? Id { get; set; }
        public string? Text { get; set; }
        public bool Done { get; set; }
    }

    private static readonly JsonSerializerOptions Opts = new() { PropertyNameCaseInsensitive = true };

    public static IReadOnlyList<NoteItem> Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return [];
        if (raw.TrimStart().StartsWith('['))
        {
            try
            {
                if (JsonSerializer.Deserialize<List<Dto>>(raw, Opts) is { } dtos)
                {
                    var list = new List<NoteItem>(dtos.Count);
                    foreach (var d in dtos)
                        list.Add(new NoteItem(string.IsNullOrWhiteSpace(d.Id) ? NewId() : d.Id!, d.Text ?? "", d.Done));
                    return list;
                }
            }
            catch (JsonException) { /* corrupt/partial file: fall through to the legacy path */ }
        }
        // Legacy plain-text note (or unparseable): one open item per non-empty line.
        var items = new List<NoteItem>();
        foreach (var line in raw.Replace("\r\n", "\n").Split('\n'))
        {
            var t = line.Trim();
            if (t.Length == 0) continue;
            items.Add(new NoteItem(NewId(), t, false));
        }
        return items;
    }

    public static string Serialize(IReadOnlyList<NoteItem> items) =>
        JsonSerializer.Serialize(items.Select(i => new Dto { Id = i.Id, Text = i.Text, Done = i.Done }).ToList(), Opts);

    public static string NewId() => Guid.NewGuid().ToString("N");
}
