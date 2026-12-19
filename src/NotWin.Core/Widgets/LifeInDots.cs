namespace NotWin.Core.Widgets;

/// <summary>
/// "Life in Dots" (Nothing Playground widget): how much of the year, month, day and hour has elapsed, each 0..1. Pure so
/// it can be tested; the widget renders each fraction as a row of dots.
/// </summary>
public static class LifeInDots
{
    /// <summary>The elapsed fraction of the current year / month / day / hour at <paramref name="now"/> (each 0..1).</summary>
    public static (double Year, double Month, double Day, double Hour) Fractions(DateTime now)
    {
        var yearStart = new DateTime(now.Year, 1, 1, 0, 0, 0, now.Kind);
        var year = Frac(now - yearStart, yearStart.AddYears(1) - yearStart);

        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, now.Kind);
        var month = Frac(now - monthStart, monthStart.AddMonths(1) - monthStart);

        var day = Frac(now - now.Date, TimeSpan.FromDays(1));

        var hourStart = now.Date.AddHours(now.Hour);
        var hour = Frac(now - hourStart, TimeSpan.FromHours(1));

        return (year, month, day, hour);
    }

    /// <summary>
    /// How many of <paramref name="total"/> dots are lit at <paramref name="fraction"/>. A just-started period lights at
    /// least one dot; a period only reads as full (all lit) when the fraction actually reaches 1.
    /// </summary>
    public static int Lit(double fraction, int total)
    {
        if (total <= 0) return 0;
        var f = Math.Clamp(fraction, 0, 1);
        if (f <= 0) return 0;
        if (f >= 1) return total;
        return Math.Clamp((int)Math.Ceiling(f * total), 1, total);
    }

    private static double Frac(TimeSpan elapsed, TimeSpan span) =>
        span <= TimeSpan.Zero ? 0 : Math.Clamp(elapsed.TotalSeconds / span.TotalSeconds, 0, 1);
}
