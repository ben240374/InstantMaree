namespace InstantMaree.Core;

public enum SpeedUnit
{
    Knots,
    KilometersPerHour,
    MilesPerHour,
}

/// <summary>Une position reçue du GPS.</summary>
/// <param name="Accuracy">Rayon d'incertitude en mètres.</param>
/// <param name="Speed">Vitesse sur le fond, en mètres par seconde.</param>
/// <param name="Course">Direction suivie, en degrés depuis le nord.</param>
public sealed record GpsFix(
    DateTimeOffset Time, double Latitude, double Longitude, double? Accuracy = null, double? Speed = null, double? Course = null);

/// <summary>Ce qu'une position a changé dans le tracé du trajet.</summary>
public enum TrackChange
{
    None,
    Point,
    Segment,

    /// <summary>Le tracé a été allégé : il faut le redessiner en entier.</summary>
    All,
}

/// <summary>
/// Vitesse, trajet et distance totale à partir des positions du GPS. Rien n'est compté
/// quand les positions s'interrompent : écran éteint, autre application ou signal perdu.
/// </summary>
public sealed class SpeedTracker(double trip = 0, double odometer = 0, double maximum = 0)
{
    /// <summary>Au-delà, la position est trop vague pour en tirer une vitesse ou une distance.</summary>
    public const double UsableAccuracy = 50;

    private const double GoodAccuracy = 20;

    /// <summary>Un demi-nœud : en dessous, c'est le GPS qui flotte, pas le bateau qui avance.</summary>
    private const double LeastSpeed = 0.5 * SpeedUnits.Knot;

    /// <summary>Plus rapide que 360 km/h : un saut du GPS.</summary>
    private const double MostSpeed = 100;

    private const double LeastStep = 5;
    private const int MostPoints = 3000;

    private static readonly TimeSpan MostGap = TimeSpan.FromSeconds(20);

    /// <summary>Court, car certains GPS cessent de donner la vitesse à l'arrêt.</summary>
    private static readonly TimeSpan SpeedKept = TimeSpan.FromSeconds(5);

    private readonly List<List<(double Latitude, double Longitude)>> _track = [];
    private GpsFix? _anchor;
    private GpsFix? _previous;
    private DateTimeOffset? _measuredAt;
    private int _points;

    /// <summary>Dernière position retenue.</summary>
    public GpsFix? Last { get; private set; }

    /// <summary>Vitesse en mètres par seconde ; null tant qu'elle n'est pas connue.</summary>
    public double? Speed { get; private set; }

    /// <summary>Direction suivie ; null à l'arrêt, où elle n'a pas de sens.</summary>
    public double? Course { get; private set; }

    /// <summary>Distance du trajet, en mètres.</summary>
    public double Trip { get; private set; } = trip;

    /// <summary>Distance totale, en mètres.</summary>
    public double Odometer { get; private set; } = odometer;

    /// <summary>Vitesse maximale du trajet, en mètres par seconde.</summary>
    public double Maximum { get; private set; } = maximum;

    public IReadOnlyList<IReadOnlyList<(double Latitude, double Longitude)>> Track => _track;

    public TrackChange Add(GpsFix fix)
    {
        if (Last is not null && fix.Time <= Last.Time)
        {
            return TrackChange.None;
        }

        if (fix.Accuracy > UsableAccuracy)
        {
            // Une position vague (réseau mobile) n'efface pas une bonne position toute récente.
            if (_previous is null || fix.Time - _previous.Time > MostGap)
            {
                (Last, Speed, Course) = (fix, null, null);
            }

            return TrackChange.None;
        }

        // Android mêle au GPS des positions du réseau, sans vitesse et moins justes : tant que
        // le GPS mesure la vitesse, elles feraient sauter le point et gonfleraient la distance.
        if (fix.Speed is null && _measuredAt is { } measured && fix.Time - measured <= SpeedKept)
        {
            return TrackChange.None;
        }

        if (fix.Speed is not null)
        {
            _measuredAt = fix.Time;
        }

        var before = _previous;
        var elapsed = before is null ? TimeSpan.MaxValue : fix.Time - before.Time;
        var moved = before is null ? 0 : Distance(before, fix);
        var follows = elapsed <= MostGap && moved / elapsed.TotalSeconds <= MostSpeed;

        (Last, _previous) = (fix, fix);

        var speed = fix.Speed ?? (follows ? moved / elapsed.TotalSeconds : null);
        Speed = speed is null ? null : speed < LeastSpeed ? 0 : speed;

        // Zéro tout rond est ce que donnent des appareils qui ne connaissent pas la direction.
        Course = Speed is not > 0 ? null
            : fix.Course is > 0 and var given ? given
            : follows && _anchor is not null && Distance(_anchor, fix) >= LeastStep ? Bearing(_anchor, fix)
            : Course;

        // Une vitesse déduite de deux positions est trop irrégulière pour faire un record.
        if (fix.Speed is not null && Speed > Maximum && Speed <= MostSpeed && !(fix.Accuracy > GoodAccuracy))
        {
            Maximum = Speed.Value;
        }

        if (!follows || _anchor is null)
        {
            _anchor = fix;
            _track.Add([(fix.Latitude, fix.Longitude)]);
            _points++;
            return TrackChange.Segment;
        }

        if (Speed is null or 0)
        {
            // À l'arrêt, le repère suit la dérive du GPS sans la compter.
            _anchor = fix;
            return TrackChange.None;
        }

        var step = Distance(_anchor, fix);

        if (step < Math.Max(LeastStep, (fix.Accuracy ?? 0) / 2))
        {
            return TrackChange.None;
        }

        Trip += step;
        Odometer += step;
        _anchor = fix;
        _track[^1].Add((fix.Latitude, fix.Longitude));

        if (++_points <= MostPoints)
        {
            return TrackChange.Point;
        }

        Thin();
        return TrackChange.All;
    }

    /// <summary>Plus de positions : la suivante ouvrira un nouveau tronçon, sans compter l'intervalle.</summary>
    public void Interrupt()
    {
        _anchor = _previous = null;
        _measuredAt = null;
        Speed = Course = null;
    }

    /// <summary>Efface le trajet et son maximum ; la distance totale reste.</summary>
    public void ResetTrip()
    {
        Trip = Maximum = 0;
        _track.Clear();
        _points = 0;
        _anchor = null;
    }

    /// <summary>Distance en mètres sur une sphère.</summary>
    public static double Distance(GpsFix from, GpsFix to)
    {
        var (lat1, lat2) = (Radians(from.Latitude), Radians(to.Latitude));
        var a = Math.Pow(Math.Sin((lat2 - lat1) / 2), 2)
            + Math.Cos(lat1) * Math.Cos(lat2) * Math.Pow(Math.Sin(Radians(to.Longitude - from.Longitude) / 2), 2);
        return 2 * 6_371_008.8 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    private static double Bearing(GpsFix from, GpsFix to)
    {
        var (lat1, lat2, turn) = (Radians(from.Latitude), Radians(to.Latitude), Radians(to.Longitude - from.Longitude));
        var degrees = Math.Atan2(
            Math.Sin(turn) * Math.Cos(lat2),
            Math.Cos(lat1) * Math.Sin(lat2) - Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(turn)) * 180 / Math.PI;
        return (degrees + 360) % 360;
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    /// <summary>Garde un point sur deux, et toujours le dernier de chaque tronçon.</summary>
    private void Thin()
    {
        for (var i = 0; i < _track.Count; i++)
        {
            var points = _track[i];
            _track[i] = [.. points.Where((_, index) => index % 2 == 0 || index == points.Count - 1)];
        }

        // Des centaines de tronçons d'un seul point ne se voient pas : ils partent aussi.
        _track.RemoveAll(points => points.Count < 2 && points != _track[^1]);
        _points = _track.Sum(points => points.Count);
    }
}

/// <summary>Conversions du compteur : vitesse et, avec elle, la distance qui va de pair.</summary>
public static class SpeedUnits
{
    /// <summary>Un nœud en mètres par seconde.</summary>
    public const double Knot = 1852.0 / 3600;

    public static double Speed(double metersPerSecond, SpeedUnit unit) => metersPerSecond * 3600 / Length(unit);

    public static double Distance(double meters, SpeedUnit unit) => meters / Length(unit);

    /// <summary>Fin de l'échelle du cadran, doublée tant que la vitesse la dépasse.</summary>
    public static int Scale(double speed, SpeedUnit unit)
    {
        var scale = unit switch
        {
            SpeedUnit.KilometersPerHour => 80,
            SpeedUnit.MilesPerHour => 50,
            _ => 40,
        };

        while (scale < speed && scale < 400)
        {
            scale *= 2;
        }

        return scale;
    }

    private static double Length(SpeedUnit unit) => unit switch
    {
        SpeedUnit.KilometersPerHour => 1000,
        SpeedUnit.MilesPerHour => 1609.344,
        _ => 1852,
    };
}
