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
    private readonly HeightMethod _method;

    private TideClock(TideEvent previous, TideEvent next, TideEvent following, DateTimeOffset now, HeightMethod method)
    {
        _method = method;
        Previous = previous;
        Next = next;
        Following = following;
        Now = now;
        Progress = (now - previous.Time) / (next.Time - previous.Time);
        Height = TideHeights.Between(previous, next, Progress, method);

        var current = Marks(previous, next, now, method);
        var upcoming = Marks(next, following, now, method);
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
        ? TideHeights.RangeFraction(Progress, _method)
        : 1 - TideHeights.RangeFraction(Progress, _method);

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
    /// <param name="method">Calcul des hauteurs entre deux marées ; les heures n'en dépendent pas.</param>
    public static TideClock? At(IReadOnlyList<TideEvent> events, DateTimeOffset now, HeightMethod method = HeightMethod.Twelfths)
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
                ? new TideClock(previous, next, following, now, method)
                : null;
        }

        return null;
    }

    private static bool Follows(TideEvent a, TideEvent b) =>
        a.IsHigh != b.IsHigh && b.Time - a.Time < TimeSpan.FromHours(12);

    private static TideMark[] Marks(TideEvent from, TideEvent to, DateTimeOffset now, HeightMethod method)
    {
        var marks = new TideMark[TwelfthsRule.Parts - 1];

        for (var i = 1; i < TwelfthsRule.Parts; i++)
        {
            var progress = (double)i / TwelfthsRule.Parts;
            var time = from.Time + (to.Time - from.Time) * progress;
            marks[i - 1] = new TideMark(TwelfthsRule.Parts - i, time, TideHeights.Between(from, to, progress, method), time <= now);
        }

        return marks;
    }
}
