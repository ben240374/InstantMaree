namespace InstantMaree.Core;

public enum SpeedUnit
{
    Knots,
    KilometersPerHour,
    MilesPerHour,
}

/// <summary>Une position reçue du GPS.</summary>
/// <param name="Time">Sert à mesurer des durées : une horloge régulière, pas forcément à l'heure.</param>
/// <param name="Accuracy">Rayon d'incertitude en mètres.</param>
/// <param name="Speed">Vitesse sur le fond, en mètres par seconde.</param>
/// <param name="Course">Direction suivie, en degrés depuis le nord.</param>
/// <param name="SpeedAccuracy">Marge d'erreur de la vitesse, en mètres par seconde.</param>
/// <param name="IsDoubtful">Téléphone posé ou satellites mal reçus : la vitesse annoncée demande plus de preuves.</param>
public sealed record GpsFix(
    DateTimeOffset Time, double Latitude, double Longitude, double? Accuracy = null, double? Speed = null, double? Course = null,
    double? SpeedAccuracy = null, bool IsDoubtful = false);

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
/// À l'intérieur, un GPS annonce souvent une vitesse qui n'existe pas : elle n'est retenue que si
/// les positions ont avancé d'autant, à peu près droit et dans la direction annoncée.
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
    private const int SteadyFixes = 4;
    private const int MostPoints = 3000;

    /// <summary>Durée sur laquelle une vitesse se vérifie ; bien plus longue en cas de doute.</summary>
    private const double ProofSeconds = 2.5;
    private const double DoubtfulProofSeconds = 7;
    private const int ProofFixes = 4;

    /// <summary>En route, quelques positions de travers ne suffisent pas pour conclure à l'arrêt.</summary>
    private const int MostFailures = 3;

    private static readonly TimeSpan MostLate = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan MostGap = TimeSpan.FromSeconds(20);

    private readonly List<List<(double Latitude, double Longitude)>> _track = [];
    private GpsFix? _anchor;
    private GpsFix? _previous;
    private readonly List<GpsFix> _recent = [];
    private readonly List<GpsFix> _proof = [];
    private DateTimeOffset _countedAt = DateTimeOffset.MinValue;
    private bool _moving;
    private int _failures;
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
            if (Last.Time - fix.Time < MostLate)
            {
                return TrackChange.None;
            }

            // Bien trop ancienne pour être un simple désordre : l'horloge a reculé, tout repart d'ici.
            Interrupt();
            _countedAt = DateTimeOffset.MinValue;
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

        var before = _previous;
        var elapsed = before is null ? TimeSpan.MaxValue : fix.Time - before.Time;
        var moved = before is null ? 0 : Distance(before, fix);
        var follows = elapsed <= MostGap && moved / elapsed.TotalSeconds <= MostSpeed;

        (Last, _previous) = (fix, fix);

        // Certains GPS taisent la vitesse à l'arrêt : un écart dans la marge d'erreur vaut zéro.
        var speed = fix.Speed ?? (!follows ? null : moved < (fix.Accuracy ?? LeastStep) / 2 ? 0 : moved / elapsed.TotalSeconds);
        Speed = speed is null ? null : speed < LeastSpeed ? 0 : speed;

        if (!IsProven(fix, follows))
        {
            Speed = 0;
        }

        // Zéro tout rond est ce que donnent des appareils qui ne connaissent pas la direction.
        Course = Speed is not > 0 ? null
            : fix.Course is > 0 and var given ? given
            : follows && _anchor is not null && Distance(_anchor, fix) >= LeastStep ? Bearing(_anchor, fix)
            : Course;

        UpdateMaximum(fix, follows);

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
        _countedAt = fix.Time;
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
        _recent.Clear();
        _proof.Clear();
        _moving = false;
        Speed = Course = null;
    }

    /// <summary>Faux si la vitesse annoncée n'est pas confirmée par le chemin parcouru.</summary>
    private bool IsProven(GpsFix fix, bool follows)
    {
        if (!follows)
        {
            _proof.Clear();
            _moving = false;
        }

        _proof.Add(fix with { Speed = Speed });

        if (_proof.Count > 20)
        {
            _proof.RemoveAt(0);
        }

        if (Speed is not > 0)
        {
            _moving = false;
            return true;
        }

        // Une vitesse déduite des positions est déjà, par nature, le chemin parcouru.
        if (fix.Speed is null && !fix.IsDoubtful)
        {
            return true;
        }

        if (Proof(fix, IsDoubtful(fix)) is { } start)
        {
            if (!_moving)
            {
                // Le chemin fait pendant la vérification compte, mais jamais deux fois.
                _anchor = _proof.Skip(start).First(old => old.Time >= _countedAt || old == _proof[^1]);
            }

            _moving = true;
            _failures = 0;
        }
        else if (_moving && ++_failures >= MostFailures)
        {
            _moving = false;
        }

        return _moving;
    }

    private static bool IsDoubtful(GpsFix fix) =>
        fix.IsDoubtful || fix.SpeedAccuracy > Math.Max(0.8, 0.3 * (fix.Speed ?? 0));

    /// <summary>Rang de la position à partir de laquelle le déplacement confirme la vitesse, ou null.</summary>
    private int? Proof(GpsFix fix, bool doubtful)
    {
        var last = _proof.Count - 1;
        var start = last;
        var seconds = doubtful ? DoubtfulProofSeconds : ProofSeconds;

        while (start > 0 && (last - start + 1 < ProofFixes || (fix.Time - _proof[start].Time).TotalSeconds < seconds))
        {
            start--;
        }

        if (last - start + 1 < ProofFixes || (fix.Time - _proof[start].Time).TotalSeconds < seconds || fix.Speed < fix.SpeedAccuracy)
        {
            return null;
        }

        var (announced, path) = (0.0, 0.0);
        var (slowest, fastest) = (double.MaxValue, 0.0);

        for (var i = start; i <= last; i++)
        {
            var speed = _proof[i].Speed ?? 0;
            (slowest, fastest) = (Math.Min(slowest, speed), Math.Max(fastest, speed));

            if (i > start)
            {
                announced += (speed + (_proof[i - 1].Speed ?? 0)) / 2 * (_proof[i].Time - _proof[i - 1].Time).TotalSeconds;
                path += Distance(_proof[i - 1], _proof[i]);
            }
        }

        var straight = Distance(_proof[start], fix);
        var aside = fix.Course is > 0 and var course && straight > 2
            ? Math.Abs(Math.IEEERemainder(Bearing(_proof[start], fix) - course, 360))
            : 0;

        // Un demi-mètre de tolérance : à un nœud, le flottement du GPS compte autant que le chemin.
        var proven = doubtful
            ? straight + 0.5 >= 0.75 * announced && straight - 0.5 <= 1.35 * announced && aside <= 40
                && straight >= (_moving ? 0.7 : 0.9) * path && (_moving || slowest >= fastest / 2)
            : straight + 0.5 >= 0.7 * announced && straight + 0.5 >= 0.7 * path && aside <= 60 && (_moving || slowest > 0);

        return proven ? start : null;
    }

    /// <summary>
    /// Au démarrage, un GPS annonce parfois plusieurs nœuds alors que rien ne bouge. Un maximum
    /// doit donc tenir sur plusieurs positions, qui doivent aussi avoir vraiment avancé d'autant.
    /// Une vitesse déduite de deux positions, trop irrégulière, ne compte pas.
    /// </summary>
    private void UpdateMaximum(GpsFix fix, bool follows)
    {
        var usable = _moving && !IsDoubtful(fix) && fix.Speed is not null && !(fix.Accuracy > GoodAccuracy);

        if (!follows || !usable)
        {
            _recent.Clear();
        }

        if (!usable)
        {
            return;
        }

        _recent.Add(fix);

        if (_recent.Count < SteadyFixes)
        {
            return;
        }

        if (_recent.Count > SteadyFixes)
        {
            _recent.RemoveAt(0);
        }

        var steady = _recent.Min(recent => recent.Speed!.Value);
        var advanced = Distance(_recent[0], fix) / (fix.Time - _recent[0].Time).TotalSeconds;

        if (steady >= LeastSpeed && steady > Maximum && steady <= MostSpeed && advanced > steady / 2)
        {
            Maximum = steady;
        }
    }

    /// <summary>Efface le trajet et son maximum ; la distance totale reste.</summary>
    public void ResetTrip()
    {
        Trip = Maximum = 0;
        _track.Clear();
        _points = 0;
        _anchor = null;
        _recent.Clear();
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

    private static double Length(SpeedUnit unit) => unit switch
    {
        SpeedUnit.KilometersPerHour => 1000,
        SpeedUnit.MilesPerHour => 1609.344,
        _ => 1852,
    };
}
