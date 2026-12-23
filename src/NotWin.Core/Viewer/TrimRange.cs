using System.Globalization;

namespace NotWin.Core.Viewer;

/// <summary>The part of a video that is kept, in seconds.</summary>
public sealed class TrimRange(double length)
{
    /// <summary>Shorter than this is no video.</summary>
    public const double Least = 0.2;

    public double Length { get; } = Math.Max(0, length);
    public double Start { get; private set; }
    public double End { get; private set; } = Math.Max(0, length);
    public double Kept => End - Start;
    public bool Whole => Start <= 0.0001 && End >= Length - 0.0001;
    public bool Possible => Length > Least;

    public void From(double s) { if (Possible && double.IsFinite(s)) Start = Math.Clamp(s, 0, End - Least); }
    public void To(double s) { if (Possible && double.IsFinite(s)) End = Math.Clamp(s, Start + Least, Length); }
    public bool Has(double s) => s >= Start - 0.05 && s < End - 0.02;

    /// <summary>"1:02.4"</summary>
    public static string Says(double s)
    {
        var tenths = (long)Math.Round(Math.Max(0, s) * 10);
        var (h, m, rest) = (tenths / 36000, tenths / 600 % 60, tenths % 600);
        return (h > 0 ? $"{h}:{m:00}" : $"{m}") + ":" + (rest / 10).ToString("00", CultureInfo.InvariantCulture) + "." + rest % 10;
    }
}
