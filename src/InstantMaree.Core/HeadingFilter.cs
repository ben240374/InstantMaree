namespace InstantMaree.Core;

/// <summary>
/// Direction donnée à la carte quand elle suit la marche. Le cap du GPS oscille de quelques
/// degrés à chaque seconde et ne veut plus rien dire à l'arrêt : il est lissé, puis figé.
/// </summary>
public sealed class HeadingFilter
{
    /// <summary>Un nœud : plus lentement, le cap est trop incertain pour tourner la carte.</summary>
    private const double LeastSpeed = SpeedUnits.Knot;

    /// <summary>Part de la nouvelle mesure, à raison d'une par seconde.</summary>
    private const double Weight = 0.4;

    /// <summary>Un écart plus petit ne justifie pas de faire bouger la carte.</summary>
    private const double LeastTurn = 2;

    private double _north;
    private double _east;

    /// <summary>Direction en degrés depuis le nord ; null tant que rien n'a bougé.</summary>
    public double? Heading { get; private set; }

    /// <summary>Vrai si la carte doit tourner.</summary>
    public bool Add(double? course, double? speed)
    {
        if (course is not { } degrees || !(speed >= LeastSpeed))
        {
            return false;
        }

        // La moyenne se fait sur les composantes : entre 359° et 1°, elle donne bien le nord.
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        var weight = Heading is null ? 1 : Weight;
        _north += weight * (cos - _north);
        _east += weight * (sin - _east);

        var heading = (Math.Atan2(_east, _north) * 180 / Math.PI + 360) % 360;

        if (Heading is { } shown && Math.Abs(Math.IEEERemainder(heading - shown, 360)) < LeastTurn)
        {
            return false;
        }

        Heading = heading;
        return true;
    }
}
