using System.IO;
using System.Windows.Media;
using System.Windows.Threading;
using NotWin.Core;

namespace NotWin.Theme;

/// <summary>
/// The accent colour the user chose (red unless changed). Parts take it when they are made; after <see cref="Use"/> the
/// shell and the programs draw themselves again.
/// </summary>
public static class Accent
{
    private static AccentColour s_now = AccentColours.All[0];

    public static string Id => s_now.Id;
    public static Brush Fill { get; private set; } = Of(s_now.Fill);
    /// <summary>Under the pointer: a step lighter.</summary>
    public static Brush Hover { get; private set; } = Of(Mix(s_now.Fill, 0.12));
    /// <summary>Pale, for something quiet on the accent itself.</summary>
    public static Brush Pale { get; private set; } = Of(Mix(s_now.Fill, 0.68));
    public static Color FillColour => Rgb(s_now.Fill);
    public static Color DeepColour => Rgb(s_now.Deep);
    /// <summary>For small text: the fill itself is too dark to read on a dark card.</summary>
    public static Brush OnDark { get; private set; } = Of(s_now.OnDark);
    public static Brush OnLight { get; private set; } = Of(s_now.OnLight);

    /// <summary>True: it was another one before.</summary>
    public static bool Use(string? id)
    {
        var a = AccentColours.Of(id);
        if (a == s_now) return false;
        s_now = a;
        (Fill, Hover, Pale, OnDark, OnLight) = (Of(a.Fill), Of(Mix(a.Fill, 0.12)), Of(Mix(a.Fill, 0.68)), Of(a.OnDark), Of(a.OnLight));
        return true;
    }

    /// <summary>For NotWin's programs: takes the shell's choice now, and again whenever it is changed there. Keep what it returns.</summary>
    public static IDisposable? Follow(string dataFolder, Dispatcher ui, Action changed)
    {
        Use(AccentColours.InSettings(dataFolder));
        var soon = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(300) };
        soon.Tick += (_, _) => { soon.Stop(); if (AccentColours.InSettings(dataFolder) is { } id && Use(id)) changed(); };
        try
        {
            var watch = new FileSystemWatcher(dataFolder, "settings.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
            void Again() => ui.BeginInvoke(() => { soon.Stop(); soon.Start(); });
            watch.Changed += (_, _) => Again();
            watch.Created += (_, _) => Again();
            watch.Renamed += (_, _) => Again();
            watch.EnableRaisingEvents = true;
            return watch;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; } // no folder yet
    }

    private static uint Mix(uint rgb, double white)
    {
        uint Part(int shift) => (uint)Math.Round(((rgb >> shift) & 0xFF) + (255 - ((rgb >> shift) & 0xFF)) * white) << shift;
        return Part(16) | Part(8) | Part(0);
    }

    public static Color Rgb(uint v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);

    private static SolidColorBrush Of(uint v)
    {
        var b = new SolidColorBrush(Rgb(v));
        b.Freeze();
        return b;
    }
}
