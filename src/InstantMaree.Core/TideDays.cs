namespace InstantMaree.Core;

/// <summary>Les marées d'une journée, à l'heure du port.</summary>
/// <param name="Quarter">Phase principale de la Lune ce jour-là, s'il y en a une.</param>
public sealed record TideDay(DateOnly Date, IReadOnlyList<TideEvent> Events, MoonPhaseName? Quarter);

/// <summary>Découpe une suite de marées en journées.</summary>
public static class TideDays
{
    /// <summary>Coefficient à partir duquel une grande marée est signalée.</summary>
    public const int StrongCoefficient = 100;

    /// <summary>Longueur du calendrier, aujourd'hui compris.</summary>
    public const int CalendarLength = 30;

    /// <summary>Instant de minuit au port. Aucun changement d'heure n'a lieu à minuit en Belgique ni en France.</summary>
    public static DateTimeOffset Midnight(DateOnly date, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    /// <summary>Marées dont l'heure affichée, arrondie à la minute, tombe ce jour-là.</summary>
    public static IReadOnlyList<TideEvent> On(IReadOnlyList<TideEvent> events, DateOnly date, TimeZoneInfo zone)
    {
        var half = TimeSpan.FromSeconds(30);
        var from = Midnight(date, zone) - half;
        var to = Midnight(date.AddDays(1), zone) - half;
        return [.. events.Where(e => e.Time >= from && e.Time < to)];
    }

    /// <summary>
    /// Le calendrier à partir d'une date. Il s'arrête au premier jour sans donnée :
    /// un jour vide laisserait croire qu'il n'y a pas de marée.
    /// </summary>
    public static IReadOnlyList<TideDay> Calendar(IReadOnlyList<TideEvent> events, DateOnly first, TidePort port, int length = CalendarLength)
    {
        var zone = port.TimeZone;
        var quarters = Sky.Quarters(Midnight(first, zone), Midnight(first.AddDays(length), zone));
        var days = new List<TideDay>(length);

        for (var i = 0; i < length; i++)
        {
            var date = first.AddDays(i);
            var tides = On(events, date, zone);

            if (tides.Count == 0)
            {
                break;
            }

            days.Add(new TideDay(date, tides, quarters.FirstOrDefault(q => port.LocalDate(q.Time) == date)?.Phase));
        }

        return days;
    }

    /// <summary>
    /// Hauteur pour le tracé de la courbe, ou null hors des données. La règle des
    /// douzièmes est l'approximation par segments de cette sinusoïde.
    /// </summary>
    public static double? HeightAt(IReadOnlyList<TideEvent> events, DateTimeOffset time)
    {
        for (var i = 1; i < events.Count; i++)
        {
            var (a, b) = (events[i - 1], events[i]);

            if (a.Time <= time && time <= b.Time)
            {
                return a.IsHigh != b.IsHigh && b.Time - a.Time < TimeSpan.FromHours(12)
                    ? a.Height + (b.Height - a.Height) * (1 - Math.Cos(Math.PI * ((time - a.Time) / (b.Time - a.Time)))) / 2
                    : null;
            }
        }

        return null;
    }
}
