namespace InstantMaree.Core;

/// <summary>Façon d'estimer la hauteur de la mer entre deux marées.</summary>
public enum HeightMethod
{
    Twelfths,
    Sine,
}

/// <summary>Les deux méthodes, derrière une même écriture.</summary>
public static class TideHeights
{
    /// <summary>Part du marnage parcourue (0 à 1) pour une progression dans le temps (0 à 1).</summary>
    public static double RangeFraction(double progress, HeightMethod method) => method == HeightMethod.Sine
        ? (1 - Math.Cos(Math.PI * Math.Clamp(progress, 0, 1))) / 2
        : TwelfthsRule.RangeFraction(progress);

    /// <summary>Hauteur estimée entre deux marées.</summary>
    public static double Between(TideEvent from, TideEvent to, double progress, HeightMethod method) =>
        from.Height + (to.Height - from.Height) * RangeFraction(progress, method);
}
