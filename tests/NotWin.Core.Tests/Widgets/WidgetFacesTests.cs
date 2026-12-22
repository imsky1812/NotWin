using NotWin.Core.Alarms;
using NotWin.Core.GoogleCalendar;
using NotWin.Core.Widgets;

namespace NotWin.Core.Tests.Widgets;

/// <summary>The maths of the redesigned widget faces (user 2026-12-22).</summary>
public sealed class WidgetFacesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 13, 40, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static CalEvent Ev(double inHours, double hours = 1, string title = "Plan") => new(title, Now.AddHours(inHours), Now.AddHours(inHours + hours), false);

    [Fact]
    public void Track_StartsTopCentre_GoesClockwise_EvenlySpaced()
    {
        var p = DotTrack.Points(100, 248, 200, 24);
        Assert.Equal(100, p.Count);
        Assert.Equal((124.0, 0.0), p[0]);
        Assert.True(p[1].X > p[0].X);
        Assert.All(p, q => { Assert.InRange(q.X, -0.01, 248.01); Assert.InRange(q.Y, -0.01, 200.01); });
        var steps = Enumerable.Range(0, 100).Select(i => Math.Sqrt(Math.Pow(p[(i + 1) % 100].X - p[i].X, 2) + Math.Pow(p[(i + 1) % 100].Y - p[i].Y, 2))).ToList();
        Assert.InRange(steps.Max() - steps.Min(), 0, 0.3);
    }

    [Fact]
    public void Track_FullyRound_IsACircle() =>
        Assert.All(DotTrack.Points(12, 100, 100, 50), q => Assert.Equal(50, Math.Sqrt(Math.Pow(q.X - 50, 2) + Math.Pow(q.Y - 50, 2)), 3));

    [Fact]
    public void WeatherRows_ShareOneScale()
    {
        Assert.Equal([(0, 4), (4, 7)], WeatherScale.Rows([(30, 22), (22, 16)], 8));
        Assert.Equal([(0, 0)], WeatherScale.Rows([(5, 5)], 8));
        Assert.Equal([(0, 7)], WeatherScale.Rows([(-2, -12)], 8));
        Assert.Empty(WeatherScale.Rows([], 8));
        Assert.Equal(7, WeatherScale.Row(-40, 30, 16, 8)); // now colder than any forecast low: stays on the scale
    }

    [Fact]
    public void Hours_OneDotEach_UntilADayIsTooLong()
    {
        Assert.Equal(1, HourScale.PerDot([300, 480], 8));
        Assert.Equal(2, HourScale.PerDot([300, 600], 8));
        Assert.Equal(1, HourScale.PerDot([], 8));
        Assert.Equal(5, HourScale.Dots(600, 2));
        Assert.Equal(("1H20 OVER AVG", false), HourScale.Versus(380, 300));
        Assert.Equal(("1H34 UNDER AVG", true), HourScale.Versus(222, 316));
        Assert.Null(HourScale.Versus(60, 0));
    }

    [Fact]
    public void Hero_CountsDown_ThenNamesTheTime()
    {
        Assert.Equal(new AgendaHero("IN", "20", "MIN", true), AgendaHero.For(Ev(1 / 3.0), Now, Utc));
        Assert.Equal(new AgendaHero("IN", "3", "HOURS", false), AgendaHero.For(Ev(3), Now, Utc));
        Assert.Equal(new AgendaHero("IN", "1", "HOUR", false), AgendaHero.For(Ev(1.2), Now, Utc));
        Assert.Equal(new AgendaHero("NOW", "30", "MIN LEFT", true), AgendaHero.For(Ev(-0.5), Now, Utc));
        Assert.Equal(new AgendaHero("NOW", "5", "H LEFT", true), AgendaHero.For(Ev(-1, 6), Now, Utc));
        Assert.Equal(new AgendaHero("TODAY", "20:40", "", false), AgendaHero.For(Ev(7), Now, Utc));
        Assert.Equal(new AgendaHero("TOMORROW", "13:40", "", false), AgendaHero.For(Ev(24), Now, Utc));
        Assert.Equal(new AgendaHero("FRI 25 DEC", "13:40", "", false), AgendaHero.For(Ev(72), Now, Utc));
        var trip = new CalEvent("Trip", Now.Date.AddDays(-1), Now.Date.AddDays(3), true);
        Assert.Equal(new AgendaHero("TODAY", "22", "ALL DAY", false), AgendaHero.For(trip, Now, Utc));
    }

    [Fact]
    public void Strip_ShowsNow_OrTheHourOfTheNextPlan()
    {
        var today = new DateOnly(2026, 12, 22);
        Assert.Equal((today, 13), DayStrip.Window(Ev(1), Now, Utc));
        Assert.Equal((today, 18), DayStrip.Window(Ev(8), Now, Utc)); // 21:40, clamped so the strip ends at midnight
        Assert.Equal((today.AddDays(1), 13), DayStrip.Window(Ev(24), Now, Utc));
    }

    [Fact]
    public void Strip_PutsOverlapsSideBySide_AndKeepsInside()
    {
        var blocks = DayStrip.Blocks([Ev(0.5, 1, "a"), Ev(1, 1, "b"), Ev(1.1, 1, "c"), Ev(5, 3, "d"), Ev(30, 1, "e"), Ev(-9, 2, "f")], new DateOnly(2026, 12, 22), 13, Utc);
        Assert.Equal(["a", "b", "d"], blocks.Select(b => b.Event.Title));
        Assert.Equal([(0, 2), (1, 2), (0, 1)], blocks.Select(b => (b.Lane, b.Lanes)));
        Assert.All(blocks, b => { Assert.InRange(b.From, 0, 6); Assert.InRange(b.To, b.From + 0.7, 6.001); });
    }

    [Theory]
    [InlineData(180, true)]
    [InlineData(113, true)]
    [InlineData(0, false)]
    [InlineData(300, false)]
    public void SunArc_North_GoesThroughSouth(double d, bool lit) => Assert.Equal(lit, SunArc.Contains(d, 113, 180, 247));

    [Theory]
    [InlineData(0, true)]
    [InlineData(300, true)]
    [InlineData(180, false)]
    public void SunArc_South_GoesThroughNorth(double d, bool lit) => Assert.Equal(lit, SunArc.Contains(d, 67, 0, 293));

    [Fact]
    public void EveryZone_HasACity_ThatFitsTheFace() =>
        Assert.All(WidgetChoices.Zones, z => Assert.InRange(ZoneCity.For(z)!.Value.Name.Length, 3, 11));

    [Fact]
    public void Map_HasLand_AndPlacesCities()
    {
        var dots = DotMap.Dots(126, 4.2);
        Assert.InRange(dots.Count, 60, 260);
        Assert.All(dots, d => Assert.InRange(d.X, 0, 126));
        var (x, y) = DotMap.At(139, 36, 126);
        Assert.InRange(dots.Min(d => Math.Abs(d.X - x) + Math.Abs(d.Y - y)), 0, 2 * 4.2); // Tokyo is within two dots of land
    }

    [Theory]
    [InlineData(@"C:\a\Invoice.pdf", "PDF", "Invoice")]
    [InlineData(@"C:\a\Board.excalidraw", "EXCA", "Board")]
    [InlineData(@"C:\a\LICENSE", "FILE", "LICENSE")]
    [InlineData(@"C:\a\.gitignore", "GITI", ".gitignore")]
    [InlineData(@"D:\", "FILE", @"D:\")]
    public void Files_TagAndName(string path, string tag, string name)
    {
        Assert.Equal(tag, FileFace.Tag(path));
        Assert.Equal(name, FileFace.Name(path));
    }

    [Theory]
    [InlineData(0, "0 KB")]
    [InlineData(1, "1 KB")]
    [InlineData(245_760, "240 KB")]
    [InlineData(1_048_000, "1.0 MB")]
    [InlineData(1_258_291, "1.2 MB")]
    [InlineData(88_080_384, "84 MB")]
    [InlineData(3_650_722_201, "3.4 GB")]
    public void Files_Size(long bytes, string text) => Assert.Equal(text, FileFace.Size(bytes));

    [Fact]
    public void Files_When()
    {
        var now = new DateTime(2026, 12, 22, 13, 40, 0);
        Assert.Equal("JUST NOW", FileFace.When(now.AddSeconds(30), now)); // a clock a little ahead
        Assert.Equal("12 MIN AGO", FileFace.When(now.AddMinutes(-12), now));
        Assert.Equal("3H AGO", FileFace.When(now.AddHours(-3), now));
        Assert.Equal("YESTERDAY", FileFace.When(now.AddDays(-1), now));
        Assert.Equal("SAT", FileFace.When(now.AddDays(-3), now));
        Assert.Equal("4 DEC", FileFace.When(now.AddDays(-18), now));
        Assert.Equal("22 DEC 2024", FileFace.When(now.AddYears(-2), now));
    }

    [Fact]
    public void Alarm_HoldsTheOneJustSwitchedOff()
    {
        var now = new DateTime(2026, 12, 22, 13, 40, 0);
        Alarm early = new("a", 7, 30, 0, true), late = new("b", 9, 0, 0, true);
        Assert.Equal("a", AlarmFace.Pick([late, early], now, null)?.Id);
        Assert.Equal("a", AlarmFace.Pick([late, early with { On = false }], now, "a")?.Id);
        Assert.Equal("b", AlarmFace.Pick([late, early with { On = false }], now, null)?.Id);
        Assert.Equal("a", AlarmFace.Pick([early with { On = false }], now, "gone")?.Id);
        Assert.Null(AlarmFace.Pick([], now, null));
    }

    [Theory]
    [InlineData(0.4, "IN 1 MIN")]
    [InlineData(25, "IN 25 MIN")]
    [InlineData(59.5, "IN 1H00")]
    [InlineData(1070, "IN 17H50")]
    [InlineData(2880, "IN 2 D")]
    public void Alarm_In(double minutes, string text)
    {
        var now = new DateTime(2026, 12, 22, 13, 40, 0);
        Assert.Equal(text, AlarmFace.In(now.AddMinutes(minutes), now));
    }
}
