namespace InstantMaree.Core;

/// <summary>
/// Règle des douzièmes. La durée entre deux marées est coupée en six parts égales
/// (les « heures-marée ») ; la mer y varie de 1, 2, 3, 3, 2 puis 1 douzième du marnage.
/// </summary>
public static class TwelfthsRule
{
    public const int Parts = 6;

    /// <summary>Douzièmes cumulés à la fin de chaque part.</summary>
    private static readonly int[] Cumulated = [0, 1, 3, 6, 9, 11, 12];

    /// <summary>Part du marnage parcourue (0 à 1) pour une progression dans le temps (0 à 1).</summary>
    public static double RangeFraction(double progress)
    {
        var position = Math.Clamp(progress, 0, 1) * Parts;
        var part = Math.Min((int)position, Parts - 1);
        var inside = position - part;
        return (Cumulated[part] + inside * (Cumulated[part + 1] - Cumulated[part])) / 12.0;
    }

    /// <summary>Hauteur estimée entre deux marées.</summary>
    public static double Height(TideEvent from, TideEvent to, double progress) =>
        from.Height + (to.Height - from.Height) * RangeFraction(progress);
}
