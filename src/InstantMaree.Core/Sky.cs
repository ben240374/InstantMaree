using CosineKitty;

namespace InstantMaree.Core;

/// <summary>Les huit phases, dans l'ordre du cycle ; les paires sont les quatre phases principales.</summary>
public enum MoonPhaseName
{
    NewMoon,
    WaxingCrescent,
    FirstQuarter,
    WaxingGibbous,
    FullMoon,
    WaningGibbous,
    LastQuarter,
    WaningCrescent,
}

public sealed record MoonQuarter(MoonPhaseName Phase, DateTimeOffset Time);

/// <summary>La Lune et le Soleil vus d'un port, un jour donné. Une heure nulle : pas de lever ou de coucher ce jour-là.</summary>
/// <param name="Angle">Position dans le cycle, en degrés : 0 nouvelle lune, 180 pleine lune.</param>
/// <param name="Illumination">Part éclairée du disque, de 0 à 1.</param>
/// <param name="DayGain">Différence de durée du jour avec la veille ; négative quand les jours raccourcissent.</param>
public sealed record SkyDay(
    double Angle,
    double Illumination,
    MoonPhaseName Phase,
    DateTimeOffset? Moonrise,
    DateTimeOffset? Moonset,
    DateTimeOffset? Sunrise,
    DateTimeOffset? Sunset,
    TimeSpan? DayLength,
    TimeSpan? DayGain,
    IReadOnlyList<MoonQuarter> NextQuarters);

/// <summary>Calculs astronomiques, faits sur l'appareil par Astronomy Engine : ni réseau, ni service.</summary>
public static class Sky
{
    public static SkyDay At(DateTimeOffset now, double latitude, double longitude, TimeZoneInfo zone)
    {
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var from = TideDays.Midnight(date, zone);
        var to = TideDays.Midnight(date.AddDays(1), zone);
        var observer = new Observer(latitude, longitude, 0);
        var angle = Astronomy.MoonPhase(Time(now));

        // Le jour d'une phase principale porte son nom ; entre deux, c'est un croissant ou une gibbeuse.
        var quarters = Quarters(from, to);
        var phase = quarters.Count > 0 ? quarters[0].Phase : (MoonPhaseName)(2 * ((int)(angle / 90) % 4) + 1);

        var sunrise = Find(Body.Sun, Direction.Rise);
        var sunset = Find(Body.Sun, Direction.Set);
        var length = sunset - sunrise;

        return new SkyDay(
            angle,
            Astronomy.Illumination(Body.Moon, Time(now)).phase_fraction,
            phase,
            Find(Body.Moon, Direction.Rise),
            Find(Body.Moon, Direction.Set),
            sunrise,
            sunset,
            length,
            length - LengthOn(date.AddDays(-1)),
            [.. Following(now).Take(4)]);

        TimeSpan? LengthOn(DateOnly day)
        {
            var start = Time(TideDays.Midnight(day, zone));
            return Astronomy.SearchRiseSet(Body.Sun, observer, Direction.Rise, start, 1, 0) is { } rise
                && Astronomy.SearchRiseSet(Body.Sun, observer, Direction.Set, start, 1, 0) is { } set
                    ? Instant(set) - Instant(rise)
                    : null;
        }

        DateTimeOffset? Find(Body body, Direction direction) =>
            Astronomy.SearchRiseSet(body, observer, direction, Time(from), (to - from).TotalDays, 0) is { } found
            && Instant(found) is var time && time < to
                ? time
                : null;
    }

    /// <summary>Le Soleil est couché : son bord supérieur est sous l'horizon, réfraction comprise.</summary>
    public static bool IsNight(DateTimeOffset now, double latitude, double longitude)
    {
        var (time, observer) = (Time(now), new Observer(latitude, longitude, 0));
        var sun = Astronomy.Equator(Body.Sun, time, observer, EquatorEpoch.OfDate, Aberration.Corrected);
        return Astronomy.Horizon(time, observer, sun.ra, sun.dec, Refraction.None).altitude < -0.833;
    }

    /// <summary>Phases principales comprises dans une période.</summary>
    public static IReadOnlyList<MoonQuarter> Quarters(DateTimeOffset from, DateTimeOffset to) =>
        [.. Following(from).TakeWhile(quarter => quarter.Time < to)];

    private static IEnumerable<MoonQuarter> Following(DateTimeOffset from)
    {
        for (var found = Astronomy.SearchMoonQuarter(Time(from)); ; found = Astronomy.NextMoonQuarter(found))
        {
            yield return new MoonQuarter((MoonPhaseName)(2 * found.quarter), Instant(found.time));
        }
    }

    private static AstroTime Time(DateTimeOffset instant) => new(instant.UtcDateTime);

    private static DateTimeOffset Instant(AstroTime time) => new(time.ToUtcDateTime(), TimeSpan.Zero);
}
