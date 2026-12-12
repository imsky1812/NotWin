using System.Text.Json;

namespace NotWin.Core.Launcher;

/// <summary><c>%AppData%\NotWin\start-pins.json</c>: the ids of the apps the user pinned to Start. Ids are never logged.</summary>
public sealed class StartPinsStore(string directory)
{
    private const string FileName = "start-pins.json";

    public IReadOnlyList<string> Load()
    {
        try
        {
            var path = Path.Combine(directory, FileName);
            if (!File.Exists(path)) return [];
            return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path), JsonFile.Options) ?? [];
        }
        catch (Exception)
        {
            return [];
        }
    }

    public void Save(IReadOnlyList<string> ids)
    {
        try { JsonFile.WriteAtomic(directory, FileName, ids); }
        catch (Exception) { /* a transient IO error just means the pins are not persisted this time */ }
    }
}
