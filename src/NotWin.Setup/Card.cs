using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace NotWin.Setup;

/// <summary>
/// Setup's window: NotWin.SetupCard.exe, unpacked from the payload before anything else into a folder of its own, since a
/// running program keeps its folder from being moved. Under Program Files, where only admins can write: this process is
/// elevated and must not start anything another program could have swapped. The lines both sides say are described in
/// NotWin's Startup/SetupCard.cs.
/// </summary>
public sealed class Card : IDisposable
{
    public static string Folder => Installer.InstallDir + ".card";
    private const string Exe = "NotWin.SetupCard.exe";
    private readonly Process _process;

    private Card(Process process) => _process = process;

    /// <summary>Null when it cannot be shown; setup then asks with plain message boxes.</summary>
    public static Card? Open(string setupExe, (long Offset, long Length) payload, string version, bool again, Action<string> log)
    {
        try
        {
            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            using (var file = File.OpenRead(setupExe))
            using (var part = new Part(file, payload.Offset, payload.Length)) Unpack(part, Folder);
            return Start(Path.Combine(Folder, Exe), version, again);
        }
        catch (Exception e)
        {
            log($"no card, asking plainly: {e.GetType().Name}: {e.Message}");
            Clean();
            return null;
        }
    }

    public static Card Start(string exe, string version, bool again)
    {
        var utf8 = new UTF8Encoding(false);
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, StandardInputEncoding = utf8, StandardOutputEncoding = utf8,
            WorkingDirectory = Path.GetDirectoryName(exe)!, ArgumentList = { version },
        };
        if (again) start.ArgumentList.Add("--again");
        var card = new Card(Process.Start(start)!);
        var ready = card._process.StandardOutput.ReadLineAsync();
        if (ready.Wait(TimeSpan.FromSeconds(30)) && ready.Result == "ready") return card;
        try { card._process.Kill(); } catch (Exception) { }
        card._process.Dispose();
        throw new InvalidOperationException("the card did not open");
    }

    /// <summary>What the card runs on: the app without its other programs, wallpapers and languages.</summary>
    public static bool Needs(string entry)
    {
        if (!entry.StartsWith("app/", StringComparison.Ordinal)) return false;
        var name = entry[4..];
        if (name.StartsWith("Startup/", StringComparison.Ordinal)) return true;
        if (name.Contains('/')) return false;
        return name.Equals(Exe, StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    public static void Unpack(Stream zip, string folder)
    {
        using var z = new ZipArchive(zip, ZipArchiveMode.Read);
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        foreach (var e in z.Entries)
        {
            var name = e.FullName.Replace('\\', '/');
            if (!Needs(name) || e.Name.Length == 0) continue;
            var to = Path.GetFullPath(Path.Combine(root, name[4..]));
            if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("the setup file is damaged");
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            e.ExtractToFile(to);
        }
    }

    /// <summary>Waits for the user's answer; false when the card was closed.</summary>
    public bool Agreed() => _process.StandardOutput.ReadLine() == "install";

    public void Step(double share, string says) => Say(string.Create(CultureInfo.InvariantCulture, $"step {share:0.##} {says}"));
    public void Done() => Say("done");
    public void Failed(string why) => Say("failed " + why);

    private void Say(string line)
    {
        // One line each. A card that is gone must not stop an install that is halfway.
        try { _process.StandardInput.WriteLine(line.ReplaceLineEndings(" ")); _process.StandardInput.Flush(); }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
    }

    /// <summary>Until the user closes the card.</summary>
    public void Dispose()
    {
        _process.WaitForExit();
        _process.Dispose();
    }

    public static void Clean()
    {
        for (var i = 0; i < 10 && Directory.Exists(Folder); i++)
        {
            try { Directory.Delete(Folder, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(300); }
        }
    }

    /// <summary>A piece of a file, read as a file of its own.</summary>
    public sealed class Part(Stream file, long offset, long length) : Stream
    {
        private long _at;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => _at; set => _at = value; }

        public override int Read(byte[] buffer, int start, int count)
        {
            if (_at >= length) return 0;
            file.Seek(offset + _at, SeekOrigin.Begin);
            var n = file.Read(buffer, start, (int)Math.Min(count, length - _at));
            _at += n;
            return n;
        }

        public override long Seek(long to, SeekOrigin from) => _at = from switch { SeekOrigin.Begin => to, SeekOrigin.Current => _at + to, _ => length + to };
        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int start, int count) => throw new NotSupportedException();
    }
}
