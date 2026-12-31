namespace InstantMaree.Core;

/// <summary>
/// Direction donnée à la carte. En marche, c'est le cap du GPS ; à l'arrêt, où le GPS n'en donne
/// aucun, c'est celle que montre la boussole de l'appareil. Les deux sont lissées.
/// </summary>
public sealed class HeadingFilter
{
    /// <summary>Le GPS prend la main à partir de cette vitesse…</summary>
    private const double Departure = 1.5 * SpeedUnits.Knot;

    /// <summary>… et la rend sous celle-ci : l'écart évite les va-et-vient.</summary>
    private const double Arrival = 0.8 * SpeedUnits.Knot;

    /// <summary>Part de la nouvelle mesure : une par seconde pour le GPS, dix pour la boussole.</summary>
    private const double CourseWeight = 0.4;
    private const double CompassWeight = 0.35;

    /// <summary>Un écart plus petit ne justifie pas de faire bouger la carte.</summary>
    private const double LeastTurn = 2;

    private double _north;
    private double _east;
    private bool _fresh = true;

    /// <summary>Direction en degrés depuis le nord ; null tant que rien ne l'indique.</summary>
    public double? Heading { get; private set; }

    /// <summary>Vrai quand la direction vient du GPS.</summary>
    public bool IsMoving { get; private set; }

    /// <summary>Position reçue du GPS. Vrai si la carte doit tourner.</summary>
    public bool Add(double? course, double? speed)
    {
        if (course is not { } degrees || !(speed >= (IsMoving ? Arrival : Departure)))
        {
            Rest();
            return false;
        }

        _fresh |= !IsMoving;
        IsMoving = true;
        return Turn(degrees, CourseWeight);
    }

    /// <summary>Mesure de la boussole, ignorée en marche. Vrai si la carte doit tourner.</summary>
    public bool AddCompass(double degrees) => !IsMoving && Turn(degrees, CompassWeight);

    /// <summary>Arrêt, ou GPS perdu : la boussole reprend la main.</summary>
    public void Rest()
    {
        _fresh |= IsMoving;
        IsMoving = false;
    }

    private bool Turn(double degrees, double weight)
    {
        // La moyenne se fait sur les composantes : entre 359° et 1°, elle donne bien le nord.
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        weight = _fresh ? 1 : weight;
        _fresh = false;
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
