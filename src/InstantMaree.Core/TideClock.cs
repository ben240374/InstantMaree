namespace InstantMaree.Core;

/// <summary>Un repère du cadran : son chiffre (5 à 1), son heure et sa hauteur estimée.</summary>
public sealed record TideMark(int Number, DateTimeOffset Time, double Height, bool IsPast);

/// <summary>
/// État complet du cadran à un instant donné.
/// Moitié droite : de la pleine mer (en haut) à la basse mer (en bas).
/// Moitié gauche : de la basse mer à la pleine mer.
/// </summary>
public sealed class TideClock
{
    private TideClock(TideEvent previous, TideEvent next, TideEvent following, DateTimeOffset now)
    {
        Previous = previous;
        Next = next;
        Following = following;
        Now = now;
        Progress = (now - previous.Time) / (next.Time - previous.Time);
        Height = TwelfthsRule.Height(previous, next, Progress);

        var current = Marks(previous, next, now);
        var upcoming = Marks(next, following, now);
        FallingMarks = IsRising ? upcoming : current;
        RisingMarks = IsRising ? current : upcoming;
    }

    public TideEvent Previous { get; }

    public TideEvent Next { get; }

    public TideEvent Following { get; }

    public DateTimeOffset Now { get; }

    public bool IsRising => Next.IsHigh;

    /// <summary>Progression entre la marée précédente et la suivante, de 0 à 1.</summary>
    public double Progress { get; }

    /// <summary>Hauteur estimée à cet instant, en mètres.</summary>
    public double Height { get; }

    /// <summary>Angle de l'aiguille en degrés, depuis le haut, dans le sens horaire.</summary>
    public double NeedleAngle => (IsRising ? 180 : 0) + Progress * 180;

    /// <summary>Niveau de la mer entre la basse mer (0) et la pleine mer (1).</summary>
    public double Level => IsRising
        ? TwelfthsRule.RangeFraction(Progress)
        : 1 - TwelfthsRule.RangeFraction(Progress);

    public TideEvent NextHigh => Next.IsHigh ? Next : Following;

    public TideEvent NextLow => Next.IsHigh ? Following : Next;

    public TimeSpan TimeToNext => Next.Time - Now;

    public IReadOnlyList<TideMark> FallingMarks { get; }

    public IReadOnlyList<TideMark> RisingMarks { get; }

    /// <summary>
    /// Calcule l'état du cadran, ou renvoie null si les marées connues n'encadrent
    /// pas l'instant demandé.
    /// </summary>
    /// <param name="events">Marées triées par heure.</param>
    public static TideClock? At(IReadOnlyList<TideEvent> events, DateTimeOffset now)
    {
        for (var i = 1; i < events.Count - 1; i++)
        {
            if (events[i].Time <= now)
            {
                continue;
            }

            var (previous, next, following) = (events[i - 1], events[i], events[i + 1]);

            // Un trou dans les données donnerait un cadran faux : mieux vaut ne rien afficher.
            return previous.Time <= now && Follows(previous, next) && Follows(next, following)
                ? new TideClock(previous, next, following, now)
                : null;
        }

        return null;
    }

    private static bool Follows(TideEvent a, TideEvent b) =>
        a.IsHigh != b.IsHigh && b.Time - a.Time < TimeSpan.FromHours(12);

    private static TideMark[] Marks(TideEvent from, TideEvent to, DateTimeOffset now)
    {
        var marks = new TideMark[TwelfthsRule.Parts - 1];

        for (var i = 1; i < TwelfthsRule.Parts; i++)
        {
            var progress = (double)i / TwelfthsRule.Parts;
            var time = from.Time + (to.Time - from.Time) * progress;
            marks[i - 1] = new TideMark(TwelfthsRule.Parts - i, time, TwelfthsRule.Height(from, to, progress), time <= now);
        }

        return marks;
    }
}
