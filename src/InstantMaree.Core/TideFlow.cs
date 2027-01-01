namespace InstantMaree.Core;

/// <summary>Ce qui sépare deux marées : la mer monte ou descend, pendant un temps et d'une hauteur.</summary>
/// <param name="Duration">Écart entre les deux heures telles qu'elles s'affichent, à la minute.</param>
/// <param name="Range">Écart entre les deux hauteurs telles qu'elles s'affichent ; négatif quand la mer descend.</param>
public sealed record TideFlow(DateTimeOffset From, DateTimeOffset To, TimeSpan Duration, double Range, bool IsRising)
{
    public bool Includes(DateTimeOffset time) => From <= time && time < To;

    /// <summary>De cette marée à la suivante ; null si la suivante n'est pas connue.</summary>
    public static TideFlow? After(IReadOnlyList<TideEvent> events, TideEvent tide, int heightDecimals)
    {
        if (events.FirstOrDefault(e => e.Time > tide.Time) is not { } next
            || next.IsHigh == tide.IsHigh
            || next.Time - tide.Time >= TimeSpan.FromHours(12))
        {
            return null;
        }

        // Le lecteur refait le calcul avec ce qu'il voit : les arrondis doivent être les mêmes.
        return new TideFlow(
            tide.Time, next.Time, Minute(next.Time) - Minute(tide.Time),
            Math.Round(next.Height, heightDecimals) - Math.Round(tide.Height, heightDecimals), next.IsHigh);
    }

    private static DateTimeOffset Minute(DateTimeOffset time)
    {
        var rounded = time.AddSeconds(30);
        return rounded.AddTicks(-(rounded.Ticks % TimeSpan.TicksPerMinute));
    }
}
