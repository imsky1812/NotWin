namespace NotWin.Core.Files;

/// <summary>Where a tab is: a folder's path, or one of the explorer's own places.</summary>
public static class Places
{
    public const string Home = "notwin:home", Bin = "notwin:bin", Network = "notwin:network";

    /// <summary>Before a phone's or camera's name: "notwin:phone\Pixel 7\Internal storage\DCIM". It has no drive letter; the shell reads it.</summary>
    public const string Phone = "notwin:phone";

    public static bool IsPlace(string location) => location.StartsWith("notwin:", StringComparison.Ordinal) && !IsPhone(location);
    public static bool IsPhone(string location) => location.StartsWith(Phone + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>The phone itself: its storages are in it, but no file can be put there.</summary>
    public static bool IsWholePhone(string location) => IsPhone(location) && location.TrimEnd('\\').LastIndexOf('\\') == Phone.Length;

    /// <summary>The address as the user reads it.</summary>
    public static string Shown(string location) => IsPhone(location) ? location[(Phone.Length + 1)..] : location;

    public static string Title(string location) => location switch
    {
        Home => "Home", Bin => "Recycle Bin", Network => "Network",
        _ => location.TrimEnd('\\') is var p && p.EndsWith(':') ? "Drive " + p : p[(p.LastIndexOf('\\') + 1)..],
    };

    /// <summary>The path's steps from the drive or share down, each with the location a click goes to.</summary>
    public static IReadOnlyList<(string Name, string Location)> Crumbs(string location)
    {
        if (IsPlace(location)) return [(Title(location), location)];
        var crumbs = new List<(string, string)>();
        var unc = location.StartsWith(@"\\", StringComparison.Ordinal);
        if (unc) crumbs.Add(("Network", Network));
        var phone = IsPhone(location);
        var at = unc ? @"\\" : phone ? Phone : "";
        foreach (var part in Shown(location).Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            at = at.Length == 0 ? part + "\\" : at.EndsWith('\\') ? at + part : at + "\\" + part;
            crumbs.Add((part, at));
        }
        return crumbs;
    }

    /// <summary>One step up; null at the top.</summary>
    public static string? Up(string location)
    {
        if (location == Home) return null;
        if (IsPlace(location)) return Home;
        var crumbs = Crumbs(location);
        return crumbs.Count > 1 ? crumbs[^2].Location : Home;
    }

    public static bool Same(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or somewhere inside it.</summary>
    public static bool Within(string path, string folder) =>
        Same(path, folder) || path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A tab's back and forward.</summary>
public sealed class FileHistory(string start)
{
    private readonly List<string> _seen = [start];
    private int _at;

    public string Current => _seen[_at];
    public bool CanBack => _at > 0;
    public bool CanForward => _at < _seen.Count - 1;

    public void Go(string location)
    {
        if (Places.Same(location, Current)) return;
        _seen.RemoveRange(_at + 1, _seen.Count - _at - 1);
        _seen.Add(location);
        _at++;
    }

    public string Back() => _seen[_at = Math.Max(0, _at - 1)];
    public string Forward() => _seen[_at = Math.Min(_seen.Count - 1, _at + 1)];
}

public static class FileNames
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>"Name", then "Name (2)", "Name (3)"… The ending stays at the end.</summary>
    public static string Free(string name, bool folder, Func<string, bool> taken)
    {
        if (!taken(name)) return name;
        var ending = folder ? "" : Path.GetExtension(name);
        var stem = name[..(name.Length - ending.Length)];
        for (var n = 2; ; n++)
            if ($"{stem} ({n}){ending}" is var next && !taken(next)) return next;
    }

    /// <summary>Why Windows would refuse this name; null when it is fine.</summary>
    public static string? Problem(string name)
    {
        if (name.Trim().Length == 0) return "Type a name.";
        if (name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0) return "A name can't have \\ / : * ? \" < > |";
        if (name.Any(char.IsControl)) return "That name has a character Windows doesn't allow.";
        if (name.EndsWith(' ') || name.EndsWith('.')) return "A name can't end with a space or a dot.";
        if (Reserved.Contains(name.Split('.')[0].TrimEnd())) return "Windows keeps that name for itself.";
        return name.Length > 255 ? "That name is too long." : null;
    }
}
