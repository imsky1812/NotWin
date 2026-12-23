namespace NotWin.Core.Tasks;

/// <summary>Kept on this PC only; never synced or logged.</summary>
public static class AppUseStore
{
    public const string FileName = "appuse.json";

    public static bool Exists(string dataDir) => File.Exists(Path.Combine(dataDir, FileName));

    public static AppUseFile? Load(string dataDir)
    {
        try
        {
            var path = Path.Combine(dataDir, FileName);
            return File.Exists(path) ? System.Text.Json.JsonSerializer.Deserialize<AppUseFile>(File.ReadAllBytes(path), JsonFile.Options) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return null; }
    }

    public static void Save(string dataDir, AppUseFile file) => JsonFile.WriteAtomic(dataDir, FileName, file);

    /// <summary>The shell sees that it is gone and begins again.</summary>
    public static void Forget(string dataDir) { try { File.Delete(Path.Combine(dataDir, FileName)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
}
