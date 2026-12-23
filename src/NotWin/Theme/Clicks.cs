using System.IO;
using System.Media;

namespace NotWin.Theme;

/// <summary>A quiet click when a switch is moved or the timer is started or stopped. Off unless the user wants it.</summary>
internal static class Clicks
{
    public static bool On { get; set; }

    private static SoundPlayer? s_up, s_down;

    /// <summary>The higher one for on, the lower one for off.</summary>
    public static void Play(bool up)
    {
        if (!On) return;
        try { (up ? s_up ??= Load(true) : s_down ??= Load(false)).Play(); }
        catch (Exception e) { Log.Error("click failed", e); On = false; } // no sound device: not again until it is switched on again
    }

    private static SoundPlayer Load(bool up)
    {
        var p = new SoundPlayer(new MemoryStream(Wave(up ? 2300 : 1500)));
        p.Load();
        return p;
    }

    /// <summary>18 ms, 16 bit, one channel: a tone that dies away at once, like a small mechanical switch.</summary>
    internal static byte[] Wave(double pitch)
    {
        const int Rate = 44100, Count = Rate * 18 / 1000;
        using var to = new MemoryStream();
        using var w = new BinaryWriter(to);
        w.Write("RIFF"u8); w.Write(36 + Count * 2); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(Count * 2);
        for (var i = 0; i < Count; i++)
        {
            var t = i / (double)Rate;
            var fade = Math.Min(1, i / 20.0) * Math.Exp(-t / 0.0028); // it starts softly: a hard edge would crack
            w.Write((short)(short.MaxValue * 0.16 * fade * (Math.Sin(2 * Math.PI * pitch * t) + 0.35 * Math.Sin(2 * Math.PI * pitch * 2.7 * t))));
        }
        w.Flush();
        return to.ToArray();
    }
}
