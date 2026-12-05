using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotWin.Core;
using NotWin.Core.Widgets;

namespace NotWin.Widgets;

/// <summary>
/// Fetches and caches site favicons for the bookmarks folder (user 2026-12-05, who chose online favicons). A bookmarked
/// host's icon is fetched once through a fallback chain — DuckDuckGo's icon service, then Google's, then the site's own
/// <c>/favicon.ico</c> — so a site missing from one source still resolves. The first response that decodes to a real
/// image is kept on disk under <c>%AppData%\NotWin\favicons</c> and in memory, frozen so it can cross threads. Only hosts
/// the user has bookmarked are ever requested; when every source fails the caller shows a letter tile. URLs are never logged.
/// </summary>
public sealed class FaviconCache
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };
    private readonly string _dir;
    private readonly Dictionary<string, ImageSource?> _mem = new(StringComparer.OrdinalIgnoreCase);

    public FaviconCache(string dataDir)
    {
        _dir = Path.Combine(dataDir, "favicons");
        try { Directory.CreateDirectory(_dir); }
        catch (Exception e) { Log.Info($"favicon dir failed: {e.GetType().Name}"); }
    }

    /// <summary>The favicon for a bookmark URL — from memory, disk, or the fetch chain; null when every source fails.</summary>
    public async Task<ImageSource?> GetAsync(string url)
    {
        var host = Bookmarks.Host(url);
        if (host.Length == 0) return null;
        if (_mem.TryGetValue(host, out var cached)) return cached;

        var file = Path.Combine(_dir, Safe(host) + ".img");
        var result = FromDisk(file);
        if (result is null)
        {
            foreach (var source in Sources(host))
            {
                var bytes = await Fetch(source).ConfigureAwait(false);
                if (bytes is null || Decode(bytes) is not { } img) continue;
                try { await File.WriteAllBytesAsync(file, bytes).ConfigureAwait(false); }
                catch (Exception e) { Log.Info($"favicon save failed: {e.GetType().Name}"); }
                result = img;
                break;
            }
        }
        _mem[host] = result; // cache misses too, so a dead host is not retried every redraw
        return result;
    }

    private static IEnumerable<string> Sources(string host) =>
    [
        $"https://icons.duckduckgo.com/ip3/{host}.ico",
        $"https://www.google.com/s2/favicons?sz=64&domain={host}",
        $"https://{host}/favicon.ico",
    ];

    private static async Task<byte[]?> Fetch(string url)
    {
        try
        {
            var bytes = await Http.GetByteArrayAsync(url).ConfigureAwait(false);
            return bytes.Length > 0 ? bytes : null;
        }
        catch (Exception e)
        {
            Log.Info($"favicon fetch failed: {e.GetType().Name}"); // never the URL
            return null;
        }
    }

    private ImageSource? FromDisk(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            if (Decode(File.ReadAllBytes(file)) is { } img) return img;
            File.Delete(file); // a stale/invalid cache entry: drop it so the chain runs again
        }
        catch (Exception e) { Log.Info($"favicon disk failed: {e.GetType().Name}"); }
        return null;
    }

    // Decodes bytes to a frozen image, or null when they are not a real image (an HTML error page, a 1×1 placeholder).
    private static ImageSource? Decode(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
            img.StreamSource = ms;
            img.EndInit();
            if (img.PixelWidth <= 1) return null;
            img.Freeze();
            return img;
        }
        catch (Exception e) { Log.Info($"favicon decode failed: {e.GetType().Name}"); return null; }
    }

    private static string Safe(string host) =>
        string.Concat(host.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' ? c : '_'));
}
