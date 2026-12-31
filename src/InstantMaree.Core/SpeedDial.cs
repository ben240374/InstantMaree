namespace InstantMaree.Core;

/// <summary>
/// Choisit l'échelle du compteur. Sous une vitesse réglable, le cadran s'agrandit pour bien
/// lire les allures de port ; au-dessus, il reprend son échelle habituelle.
/// </summary>
public sealed class SpeedDial
{
    /// <summary>Le réglage est un cran, commun aux unités : 0 pour « jamais », puis ces vitesses.</summary>
    public const int Levels = 6;

    /// <summary>Limite de départ, en km/h : celle de beaucoup de ports, aussi écrite 3 nœuds.</summary>
    public const double UsualLimit = 6;

    /// <summary>Marge avant de revenir en arrière, pour que le cadran ne change pas sans arrêt autour d'un seuil.</summary>
    private const double Back = 0.9;

    private (SpeedUnit Unit, int Level)? _choice;
    private int _step;

    /// <summary>Le cadran agrandi est affiché.</summary>
    public bool IsEnlarged { get; private set; }

    /// <summary>Vitesse sous laquelle le cadran s'agrandit ; null pour « jamais ».</summary>
    public static int? Limit(SpeedUnit unit, int level)
    {
        int[] limits = unit switch
        {
            SpeedUnit.KilometersPerHour => [10, 15, 20, 30, 40],
            SpeedUnit.MilesPerHour => [5, 10, 15, 20, 25],
            _ => [5, 8, 10, 15, 20],
        };

        return level >= 1 && level <= limits.Length ? limits[level - 1] : null;
    }

    /// <summary>
    /// Vitesse limite, gardée en km/h, ramenée à un nombre entier de l'unité choisie. Elle ne dépasse
    /// jamais la fin du cadran agrandi, seul à la montrer. Zéro : pas de limite.
    /// </summary>
    public static int SpeedLimit(double kilometersPerHour, SpeedUnit unit, int level)
    {
        var value = (int)Math.Round(SpeedUnits.Speed(kilometersPerHour / 3.6, unit), MidpointRounding.AwayFromZero);
        return Math.Clamp(value, 0, Limit(unit, level) ?? int.MaxValue);
    }

    /// <summary>L'inverse : une vitesse de l'unité choisie, en km/h.</summary>
    public static double ToKilometersPerHour(double speed, SpeedUnit unit) => speed / SpeedUnits.Speed(1 / 3.6, unit);

    /// <summary>Échelles du cadran normal, de la plus courante à la plus grande.</summary>
    private static int[] Scales(SpeedUnit unit) => unit switch
    {
        SpeedUnit.KilometersPerHour => [80, 120, 160, 240, 320, 480],
        SpeedUnit.MilesPerHour => [50, 75, 100, 150, 200, 300],
        _ => [40, 60, 80, 120, 160, 240],
    };

    /// <summary>Fin de l'échelle pour cette vitesse ; sans vitesse connue, le cadran ne bouge pas.</summary>
    public int Scale(double? speed, SpeedUnit unit, int level)
    {
        var limit = Limit(unit, level);
        var scales = Scales(unit);

        if (_choice != (unit, level))
        {
            _choice = (unit, level);
            _step = 0;
            IsEnlarged = limit is not null && !(speed >= limit);
        }
        else if (limit is not null && speed is not null)
        {
            IsEnlarged = speed < (IsEnlarged ? limit : limit * Back);
        }

        while (_step < scales.Length - 1 && speed > scales[_step])
        {
            _step++;
        }

        while (_step > 0 && speed < scales[_step - 1] * Back)
        {
            _step--;
        }

        return IsEnlarged ? limit!.Value : scales[_step];
    }
}
