namespace InstantMaree.Core;

/// <summary>
/// Choisit l'échelle du compteur. Sous une vitesse réglable, le cadran s'agrandit pour bien
/// lire les allures de port ; au-dessus, il reprend son échelle habituelle.
/// </summary>
public sealed class SpeedDial
{
    /// <summary>Le réglage est un cran, commun aux unités : 0 pour « jamais », puis ces vitesses.</summary>
    public const int Levels = 5;

    /// <summary>Marge avant de revenir en arrière, pour que le cadran ne change pas sans arrêt autour d'un seuil.</summary>
    private const double Back = 0.9;

    private const int Largest = 400;

    private (SpeedUnit Unit, int Level)? _choice;
    private int _wide;

    /// <summary>Le cadran agrandi est affiché.</summary>
    public bool IsEnlarged { get; private set; }

    /// <summary>Vitesse sous laquelle le cadran s'agrandit ; null pour « jamais ».</summary>
    public static int? Limit(SpeedUnit unit, int level)
    {
        int[] limits = unit switch
        {
            SpeedUnit.KilometersPerHour => [10, 15, 20, 30],
            SpeedUnit.MilesPerHour => [5, 10, 15, 20],
            _ => [5, 8, 10, 15],
        };

        return level >= 1 && level <= limits.Length ? limits[level - 1] : null;
    }

    /// <summary>Limite courante dans les ports : 3 nœuds, ou 6 km/h.</summary>
    public static double PortLimit(SpeedUnit unit) => unit switch
    {
        SpeedUnit.KilometersPerHour => 6,
        SpeedUnit.MilesPerHour => 6 / 1.609344,
        _ => 3,
    };

    /// <summary>Fin de l'échelle pour cette vitesse ; sans vitesse connue, le cadran ne bouge pas.</summary>
    public int Scale(double? speed, SpeedUnit unit, int level)
    {
        var limit = Limit(unit, level);
        var usual = unit switch
        {
            SpeedUnit.KilometersPerHour => 80,
            SpeedUnit.MilesPerHour => 50,
            _ => 40,
        };

        if (_choice != (unit, level))
        {
            _choice = (unit, level);
            _wide = usual;
            IsEnlarged = limit is not null && !(speed >= limit);
        }
        else if (limit is not null && speed is not null)
        {
            IsEnlarged = speed < (IsEnlarged ? limit : limit * Back);
        }

        while (_wide < speed && _wide < Largest)
        {
            _wide *= 2;
        }

        while (_wide > usual && speed < _wide / 2 * Back)
        {
            _wide /= 2;
        }

        return IsEnlarged ? limit!.Value : _wide;
    }
}
