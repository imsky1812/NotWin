using System.Globalization;
using NotWin.Core.Alarms;
using NotWin.Core.GoogleCalendar;

namespace NotWin.Core.Widgets;

// The maths behind the redesigned widget faces (user 2026-12-22, "NotWin widget redesign"): pure, so it can be tested.

/// <summary>Points evenly spaced around a rounded rectangle (the timer's and stopwatch's progress track).</summary>
public static class DotTrack
{
    /// <summary><paramref name="n"/> points clockwise from the top centre, relative to the rectangle's top left.</summary>
    public static IReadOnlyList<(double X, double Y)> Points(int n, double w, double h, double r)
    {
        r = Math.Clamp(r, 0, Math.Min(w, h) / 2);
        double arc = Math.PI * r / 2, a = w - 2 * r, b = h - 2 * r, length = 2 * a + 2 * b + 4 * arc;
        (double, double) Corner(double cx, double cy, double from, double u)
        {
            var t = r <= 0 ? 0 : from * Math.PI / 180 + u / r;
            return (cx + r * Math.Sin(t), cy - r * Math.Cos(t));
        }
        (double Length, Func<double, (double, double)> At)[] parts =
        [
            (a / 2, u => (w / 2 + u, 0)), (arc, u => Corner(w - r, r, 0, u)), (b, u => (w, r + u)), (arc, u => Corner(w - r, h - r, 90, u)),
            (a, u => (w - r - u, h)), (arc, u => Corner(r, h - r, 180, u)), (b, u => (0, h - r - u)), (arc, u => Corner(r, r, 270, u)),
            (a / 2, u => (r + u, 0)),
        ];
        var points = new List<(double X, double Y)>(n);
        for (var i = 0; i < n; i++)
        {
            var s = i * length / n;
            var k = 0;
            while (k < parts.Length - 1 && s > parts[k].Length + 1e-6) s -= parts[k++].Length;
            points.Add(parts[k].At(s));
        }
        return points;
    }
}

/// <summary>The forecast's days as columns of dots on one shared temperature scale.</summary>
public static class WeatherScale
{
    /// <summary>For each day the rows (0 = hottest) lit between its low and its high, <paramref name="rows"/> rows in all.</summary>
    public static IReadOnlyList<(int First, int Last)> Rows(IReadOnlyList<(int High, int Low)> days, int rows)
    {
        if (days.Count == 0) return [];
        int max = days.Max(d => Math.Max(d.High, d.Low)), min = days.Min(d => Math.Min(d.High, d.Low));
        return [.. days.Select(d => (Row(Math.Max(d.High, d.Low), max, min, rows), Row(Math.Min(d.High, d.Low), max, min, rows)))];
    }

    /// <summary>The row of one temperature on that scale (the "now" dot), kept inside it.</summary>
    public static int Row(int temp, int max, int min, int rows) =>
        max <= min ? 0 : Math.Clamp((int)Math.Round((max - temp) / (double)(max - min) * (rows - 1), MidpointRounding.AwayFromZero), 0, rows - 1);
}

/// <summary>Hours as a column of dots: one dot an hour until a day is longer than the column, then more hours a dot.</summary>
public static class HourScale
{
    public static int PerDot(IEnumerable<int> minutes, int rows) =>
        Math.Max(1, (int)Math.Ceiling(Math.Round(minutes.DefaultIfEmpty(0).Max() / 60.0) / rows));

    public static int Dots(int minutes, int perDot) => (int)Math.Round(minutes / 60.0 / perDot);

    /// <summary>"1H20 OVER AVG", "0H45 UNDER AVG"; null without an average.</summary>
    public static (string Text, bool Under)? Versus(int today, int average)
    {
        if (average <= 0) return null;
        var d = today - average;
        return (ScreenTimeLog.Format(Math.Abs(d)) + (d <= 0 ? " UNDER AVG" : " OVER AVG"), d <= 0);
    }
}

/// <summary>The large number of "Up next": what it says above it, the digits, the unit, and whether it is soon (red).</summary>
public sealed record AgendaHero(string Head, string Digits, string Unit, bool Soon)
{
    public static AgendaHero For(CalEvent e, DateTimeOffset now, TimeZoneInfo zone)
    {
        var start = TimeZoneInfo.ConvertTime(e.Start, zone);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var day = DateOnly.FromDateTime(start.DateTime);
        if (!e.AllDay)
        {
            if (e.Start <= now && e.End > now)
            {
                var left = (int)Math.Ceiling((e.End - now).TotalMinutes);
                return left < 100 ? new("NOW", N(left), "MIN LEFT", true) : new("NOW", N((int)Math.Round(left / 60.0)), "H LEFT", true);
            }
            var until = e.Start - now;
            if (until > TimeSpan.Zero && until < TimeSpan.FromHours(1))
                return new("IN", N(Math.Clamp((int)Math.Ceiling(until.TotalMinutes), 1, 59)), "MIN", true);
            if (until > TimeSpan.Zero && until < TimeSpan.FromHours(6))
            {
                var h = (int)Math.Round(until.TotalHours);
                return new("IN", N(h), h == 1 ? "HOUR" : "HOURS", false);
            }
            return new(DayName(day, today), start.ToString("HH:mm", CultureInfo.InvariantCulture), "", false);
        }
        if (day <= today) return new("TODAY", N(today.Day), "ALL DAY", false);
        return new(day == today.AddDays(1) ? "TOMORROW" : day.ToString("dddd", CultureInfo.InvariantCulture).ToUpperInvariant(), N(day.Day), "ALL DAY", false);
    }

    private static string DayName(DateOnly day, DateOnly today) =>
        day == today ? "TODAY" : day == today.AddDays(1) ? "TOMORROW" : day.ToString("ddd d MMM", CultureInfo.InvariantCulture).ToUpperInvariant();

    private static string N(int v) => v.ToString(CultureInfo.InvariantCulture);
}

/// <summary>"Up next" 4×2: a six-hour strip of the day the next plan is on.</summary>
public static class DayStrip
{
    public const int Hours = 6;

    /// <summary>An event on the strip, in hours from its top; <paramref name="Lane"/> 0 or 1 of <paramref name="Lanes"/>.</summary>
    public sealed record Block(CalEvent Event, double From, double To, int Lane, int Lanes);

    /// <summary>The strip's day and first hour: now when the next plan is today, else the hour that plan starts.</summary>
    public static (DateOnly Day, int Hour) Window(CalEvent next, DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var start = TimeZoneInfo.ConvertTime(next.Start, zone);
        var at = start.Date <= local.Date ? local : start;
        if (start.Date == local.Date && !next.AllDay && start.Hour >= local.Hour + Hours) at = start; // later today: show it, not the empty hours
        return (DateOnly.FromDateTime(at.DateTime), Math.Min(at.Hour, 24 - Hours));
    }

    /// <summary>The timed events in the window, overlapping ones side by side (two at most; a third at once is left out).</summary>
    public static IReadOnlyList<Block> Blocks(IEnumerable<CalEvent> events, DateOnly day, int hour, TimeZoneInfo zone)
    {
        var found = new List<(CalEvent E, double From, double To, int Lane)>();
        var ends = new[] { 0.0, 0.0 };
        foreach (var e in events.Where(e => !e.AllDay).OrderBy(e => e.Start))
        {
            var from = (TimeZoneInfo.ConvertTime(e.Start, zone).DateTime - day.ToDateTime(new TimeOnly(hour, 0))).TotalHours;
            var to = Math.Max((TimeZoneInfo.ConvertTime(e.End, zone).DateTime - day.ToDateTime(new TimeOnly(hour, 0))).TotalHours, from + 0.75);
            if (to <= 0 || from >= Hours) continue;
            from = Math.Clamp(from, 0, Hours - 0.75);
            to = Math.Min(to, Hours);
            if (to - from < 0.75) to = from + 0.75;
            var lane = from >= ends[0] - 1e-6 ? 0 : from >= ends[1] - 1e-6 ? 1 : -1;
            if (lane < 0) continue;
            ends[lane] = to;
            found.Add((e, from, to, lane));
        }
        return [.. found.Select(f => new Block(f.E, f.From, f.To, f.Lane, found.Any(o => o.Lane != f.Lane && o.From < f.To && f.From < o.To) ? 2 : 1))];
    }
}

/// <summary>The part of the compass the sun crosses between sunrise and sunset.</summary>
public static class SunArc
{
    /// <summary>True when bearing <paramref name="d"/> lies on the way from <paramref name="rise"/> to <paramref name="set"/> that passes <paramref name="noon"/>.</summary>
    public static bool Contains(double d, double rise, double noon, double set) =>
        Clockwise(rise, noon) <= Clockwise(rise, set) ? Clockwise(rise, d) <= Clockwise(rise, set) : Clockwise(set, d) <= Clockwise(set, rise);

    private static double Clockwise(double from, double to) => ((to - from) % 360 + 360) % 360;
}

/// <summary>A city for each world-clock zone: its name on the face and its place on the dot map.</summary>
public static class ZoneCity
{
    private static readonly Dictionary<string, (string Name, double Lon, double Lat)> Cities = new()
    {
        ["Hawaiian Standard Time"] = ("HONOLULU", -158, 21), ["Alaskan Standard Time"] = ("ANCHORAGE", -150, 61),
        ["Pacific Standard Time"] = ("LOS ANGELES", -118, 34), ["Mountain Standard Time"] = ("DENVER", -105, 40),
        ["Central Standard Time"] = ("CHICAGO", -88, 42), ["Eastern Standard Time"] = ("NEW YORK", -74, 41),
        ["SA Eastern Standard Time"] = ("CAYENNE", -52, 5), ["UTC-02"] = ("UTC−2", -36, -54), ["Azores Standard Time"] = ("AZORES", -26, 38),
        ["UTC"] = ("UTC", 0, 51), ["GMT Standard Time"] = ("LONDON", 0, 51), ["W. Europe Standard Time"] = ("BERLIN", 13, 52),
        ["E. Europe Standard Time"] = ("CHISINAU", 29, 47), ["Arab Standard Time"] = ("RIYADH", 47, 25), ["Arabian Standard Time"] = ("DUBAI", 55, 25),
        ["Pakistan Standard Time"] = ("KARACHI", 67, 25), ["India Standard Time"] = ("NEW DELHI", 77, 29), ["Nepal Standard Time"] = ("KATHMANDU", 85, 28),
        ["Bangladesh Standard Time"] = ("DHAKA", 90, 24), ["SE Asia Standard Time"] = ("BANGKOK", 100, 14), ["China Standard Time"] = ("BEIJING", 116, 40),
        ["Tokyo Standard Time"] = ("TOKYO", 139, 36), ["Cen. Australia Standard Time"] = ("ADELAIDE", 139, -35),
        ["AUS Eastern Standard Time"] = ("SYDNEY", 151, -34), ["New Zealand Standard Time"] = ("AUCKLAND", 175, -37), ["Tonga Standard Time"] = ("NUKU'ALOFA", -175, -21),
    };

    /// <summary>The zone's city; null for a zone outside the widget's list.</summary>
    public static (string Name, double Lon, double Lat)? For(string zoneId) => Cities.TryGetValue(zoneId, out var c) ? c : null;
}

/// <summary>Rough continents sampled on a dot grid (drawn for NotWin; no map data is copied).</summary>
public static class DotMap
{
    private static readonly double[][] Land =
    [
        [-168, 66, -156, 71, -125, 70, -95, 73, -80, 73, -62, 60, -56, 52, -66, 44, -75, 36, -81, 26, -90, 30, -97, 26, -95, 18, -87, 21, -84, 10, -78, 8, -92, 14, -105, 20, -115, 31, -124, 40, -125, 49, -135, 58, -152, 59, -165, 60],
        [-55, 82, -20, 82, -22, 70, -43, 60, -54, 68],
        [-78, 9, -62, 10, -50, 0, -35, -7, -40, -22, -57, -37, -68, -54, -74, -50, -71, -20, -81, -5],
        [-17, 15, -6, 35, 10, 37, 32, 31, 43, 12, 51, 11, 40, -5, 35, -24, 20, -35, 12, -17, 9, 4, -8, 5],
        [-9, 37, -9, 43, -1, 46, 5, 53, 10, 58, 5, 61, 20, 70, 40, 67, 70, 72, 105, 77, 140, 73, 180, 68, 162, 58, 155, 52, 140, 54, 128, 40, 122, 38, 121, 30, 108, 20, 107, 10, 103, 2, 99, 10, 92, 21, 80, 8, 73, 20, 62, 25, 50, 29, 56, 20, 44, 13, 35, 29, 36, 36, 22, 37, 14, 44, 16, 38, 8, 44, 0, 38],
        [-10, 50, -5, 59, 2, 52], [129, 31, 141, 34, 146, 44, 138, 40],
        [114, -22, 131, -12, 142, -11, 153, -27, 147, -39, 131, -32, 115, -34], [95, 5, 106, -7, 120, -10, 141, -8, 140, -2, 118, 6, 108, 1],
    ];

    private const double Top = 78, Span = 134;

    /// <summary>Land dots for a map <paramref name="width"/> wide with dots <paramref name="pitch"/> apart, from its top left.</summary>
    public static IReadOnlyList<(double X, double Y)> Dots(double width, double pitch)
    {
        var k = 360 / width;
        var dots = new List<(double, double)>();
        for (var i = 0; i * pitch < width; i++)
            for (var j = 0; j * pitch * k < Span; j++)
                if (Land.Any(p => Inside(-180 + (i + 0.5) * pitch * k, Top - j * pitch * k, p))) dots.Add((i * pitch, j * pitch));
        return dots;
    }

    /// <summary>Where a place is on that map.</summary>
    public static (double X, double Y) At(double lon, double lat, double width) => ((lon + 180) * width / 360, (Top - lat) * width / 360);

    private static bool Inside(double x, double y, double[] p)
    {
        var inside = false;
        for (int i = 0, j = p.Length - 2; i < p.Length; j = i, i += 2)
            if (p[i + 1] > y != p[j + 1] > y && x < (p[j] - p[i]) * (y - p[i + 1]) / (p[j + 1] - p[i + 1]) + p[i]) inside = !inside;
        return inside;
    }
}

/// <summary>The Files widget's rows: a short type tag and how long ago the file changed.</summary>
public static class FileFace
{
    /// <summary>"PDF", "XLSX"; "FILE" without an extension, at most four letters.</summary>
    public static string Tag(string path)
    {
        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        return ext.Length == 0 ? "FILE" : ext.Length > 4 ? ext[..4] : ext;
    }

    /// <summary>The name without its extension (a folder's or drive's name as it is).</summary>
    public static string Name(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var name = Path.GetFileNameWithoutExtension(trimmed);
        return name.Length > 0 ? name : Path.GetFileName(trimmed) is { Length: > 0 } f ? f : path;
    }

    /// <summary>"0 KB", "240 KB", "1.2 MB", "3.4 GB".</summary>
    public static string Size(long bytes)
    {
        double v = Math.Max(0, bytes) / 1024.0;
        if (v < 999.5) return string.Create(CultureInfo.InvariantCulture, $"{Math.Ceiling(v):0} KB");
        v /= 1024;
        var unit = v < 999.5 ? "MB" : "GB";
        if (unit == "GB") v /= 1024;
        return string.Create(CultureInfo.InvariantCulture, $"{v.ToString(v < 9.95 ? "0.0" : "0", CultureInfo.InvariantCulture)} {unit}");
    }

    /// <summary>"JUST NOW", "12 MIN AGO", "3H AGO", "YESTERDAY", "MON", "18 DEC", "18 DEC 2024".</summary>
    public static string When(DateTime changed, DateTime now)
    {
        var ago = now - changed;
        if (ago < TimeSpan.FromMinutes(1)) return "JUST NOW";
        if (ago < TimeSpan.FromHours(1)) return $"{(int)ago.TotalMinutes} MIN AGO";
        if (changed.Date == now.Date) return $"{(int)ago.TotalHours}H AGO";
        if (changed.Date == now.Date.AddDays(-1)) return "YESTERDAY";
        var format = changed.Date > now.Date.AddDays(-7) ? "ddd" : changed.Year == now.Year ? "d MMM" : "d MMM yyyy";
        return changed.ToString(format, CultureInfo.InvariantCulture).ToUpperInvariant();
    }
}

/// <summary>Which alarm the Alarm widget shows.</summary>
public static class AlarmFace
{
    /// <summary>
    /// The alarm just switched off on the widget (<paramref name="held"/>), so it can be switched on again; else the one
    /// that rings next; else the first one, off. Null without alarms.
    /// </summary>
    public static Alarm? Pick(IReadOnlyList<Alarm> all, DateTime now, string? held) =>
        all.FirstOrDefault(a => a.Id == held) ?? AlarmRules.Next(all, now)?.Alarm ?? all.FirstOrDefault();

    /// <summary>"IN 25 MIN", "IN 17H50", "IN 2 D".</summary>
    public static string In(DateTime at, DateTime now)
    {
        var t = TimeSpan.FromMinutes(Math.Ceiling((at - now).TotalMinutes));
        return t < TimeSpan.FromHours(1) ? $"IN {Math.Max(1, t.Minutes)} MIN" : t < TimeSpan.FromHours(24) ? $"IN {t.Hours}H{t.Minutes:00}" : $"IN {(int)Math.Round(t.TotalDays)} D";
    }
}
