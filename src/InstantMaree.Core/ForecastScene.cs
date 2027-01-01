using System.Globalization;

namespace InstantMaree.Core;

/// <summary>Place d'un dessin du ciel, posé par l'écran sur le graphique.</summary>
public sealed record ForecastIcon(WeatherHour Hour, double X, double Y, bool IsPast);

/// <summary>Graphique de Météo : températures et risque de pluie, de trois heures plus tôt à vingt et une heures plus tard.</summary>
public static class ForecastScene
{
    public const int PastHours = 3;
    public const int NextHours = 21;
    public const double Height = 208;
    public const double IconSize = 28;

    private const int Step = 3;
    private const double Margin = 18;
    private const double CurveTop = 38;
    private const double CurveBottom = 84;
    private const double FillBottom = 104;
    private const double IconY = 126;
    private const double Ground = 186;
    private const double TallestRain = 34;

    /// <summary>Une variation d'un degré ne doit pas ressembler à une vague de froid.</summary>
    private const double LeastRange = 4;

    /// <summary>En dessous, le risque se voit à la barre sans être écrit.</summary>
    private const double WrittenRain = 30;

    private const string Card = "#1A2E4A";
    private const int Samples = 4;

    /// <summary>Demi-largeur d'une température à deux chiffres.</summary>
    private const double HalfText = 15;

    private static readonly (double Degrees, int R, int G, int B)[] Scale =
    [
        (0, 0x7C, 0x9C, 0xF5), (6, 0x5F, 0xA8, 0xF0), (12, 0x5F, 0xD3, 0xC8), (18, 0xC8, 0xD2, 0x6E), (24, 0xF7, 0xA8, 0x24), (32, 0xFF, 0x6A, 0x4D),
    ];

    /// <summary>Les heures montrées, autour de l'heure en cours.</summary>
    public static IReadOnlyList<WeatherHour> Shown(WeatherData weather, DateTimeOffset now) => weather.At(now) is { } current
        ? [.. weather.Hours.Where(hour => hour.Time >= current.Time.AddHours(-PastHours) && hour.Time <= current.Time.AddHours(NextHours))]
        : [];

    public static IReadOnlyList<ForecastIcon> Icons(WeatherData weather, DateTimeOffset now, double width)
    {
        var current = weather.At(now)?.Time;
        return [.. Shown(weather, now).Where(hour => IsMarked(hour, current!.Value))
            .Select(hour => new ForecastIcon(hour, X(hour.Time, current!.Value, width), IconY, hour.Time < current))];
    }

    /// <param name="nowLabel">« Maint. », déjà traduit.</param>
    public static IReadOnlyList<DialShape> Build(WeatherData? weather, DateTimeOffset now, double width, TimeZoneInfo zone, string nowLabel)
    {
        var shapes = new List<DialShape>();

        if (weather is null || width < 200 || Shown(weather, now) is not { Count: >= 2 } hours)
        {
            return shapes;
        }

        var current = weather.At(now)!;
        var (coldest, warmest) = (hours.Min(h => h.Temperature), hours.Max(h => h.Temperature));
        var middle = (coldest + warmest) / 2;
        var range = Math.Max(LeastRange, warmest - coldest);

        var curve = new List<(double X, double Degrees)>();

        double Place(WeatherHour hour) => X(hour.Time, current.Time, width);
        double Y(double degrees) => (CurveTop + CurveBottom) / 2 - (degrees - middle) / range * (CurveBottom - CurveTop);

        // Écart entre deux points calculés : un trait qui commence hors du chiffre peut encore y entrer.
        var between = (width - 2 * Margin) / (PastHours + NextHours) / Samples;

        // Le chiffre se pose au-dessus de tout ce que la courbe fait sous lui, même si elle grimpe d'un coup.
        double Crest(double x) => curve.Where(point => Math.Abs(point.X - x) <= HalfText + between).Min(point => Y(point.Degrees));

        // La courbe passe par chaque heure ; entre deux, elle s'arrondit sans dépasser les valeurs voisines.
        for (var i = 0; i < hours.Count - 1; i++)
        {
            var (before, from, to, after) = (hours[Math.Max(i - 1, 0)], hours[i], hours[i + 1], hours[Math.Min(i + 2, hours.Count - 1)]);

            for (var s = 0; s < Samples; s++)
            {
                var t = (double)s / Samples;
                curve.Add((Place(from) + t * (Place(to) - Place(from)),
                    Smooth(before.Temperature, from.Temperature, to.Temperature, after.Temperature, t)));
            }
        }

        curve.Add((Place(hours[^1]), hours[^1].Temperature));

        for (var i = 0; i < curve.Count - 1; i++)
        {
            var (a, b) = (curve[i], curve[i + 1]);

            // Un léger recouvrement évite les fentes entre deux tranches.
            var right = Math.Min(b.X + 0.6, curve[^1].X);
            shapes.Add(new DialSea([(a.X, Y(a.Degrees)), (right, Y(b.Degrees)), (right, FillBottom), (a.X, FillBottom)],
                Faded(Color((a.Degrees + b.Degrees) / 2)), Card, 1, width / 2, Height / 2, width + Height));
        }

        for (var i = 0; i < curve.Count - 1; i++)
        {
            var (a, b) = (curve[i], curve[i + 1]);
            shapes.Add(new DialLine(a.X, Y(a.Degrees), b.X, Y(b.Degrees), 4, Hex(Color((a.Degrees + b.Degrees) / 2))));
        }

        shapes.Add(new DialLine(Margin / 2, Ground + 0.5, width - Margin / 2, Ground + 0.5, 1, "#35506F"));

        foreach (var hour in hours)
        {
            if (Rain(hour) is > 1 and var tall)
            {
                var x = Place(hour);
                shapes.Add(new DialPolygon([(x - 4.2, Ground), (x - 4.2, Ground - tall), (x + 4.2, Ground - tall), (x + 4.2, Ground)],
                    "#5BA9E6", 0.45 + 0.5 * tall / TallestRain));
            }
        }

        // Ce qui est passé s'efface ; l'instant présent se détache.
        var nowX = Place(current);

        if (hours[0].Time < current.Time)
        {
            shapes.Add(new DialPolygon([(0, 0), (nowX - 4.5, 0), (nowX - 4.5, Ground), (0, Ground)], Card, 0.55));
        }

        foreach (var hour in hours.Where(hour => IsMarked(hour, current.Time)))
        {
            var x = Place(hour);
            var isNow = hour.Time == current.Time;
            var opacity = hour.Time < current.Time ? 0.45 : 1;
            shapes.Add(new DialText($"{Math.Round(hour.Temperature) + 0.0:F0}°", x, Crest(x) - 11, 14, "#FFFFFF", DialWeight.Bold, opacity));
            shapes.Add(new DialText(
                isNow ? nowLabel : $"{TimeZoneInfo.ConvertTime(hour.Time, zone).Hour} h", x, Height - 7, 11, isNow ? "#5FD3C8" : "#9FBBC8", DialWeight.SemiBold, opacity));

            if (hour.RainChance is >= WrittenRain and var chance)
            {
                // Au-dessus de sa barre et de ses voisines, pour rester lisible.
                var tallest = hours.Where(other => (other.Time - hour.Time).Duration() <= TimeSpan.FromHours(1)).Max(Rain);
                shapes.Add(new DialText(string.Create(CultureInfo.InvariantCulture, $"{chance:F0} %"),
                    Math.Clamp(x, 16, width - 16), Ground - tallest - 3, 9.5, "#8CC8F0", DialWeight.SemiBold, opacity));
            }
        }

        for (var y = Y(current.Temperature) + 9; y < FillBottom; y += 6)
        {
            shapes.Add(new DialLine(nowX, y, nowX, Math.Min(y + 2, FillBottom), 1.5, "#FFFFFF", 0.8));
        }

        shapes.Add(new DialDisc(nowX, Y(current.Temperature), 6.5, "#F7A824", null, "#F7A824"));
        shapes.Add(new DialDisc(nowX, Y(current.Temperature), 4, "#FFFFFF", null, "#FFFFFF"));
        return shapes;
    }

    /// <summary>Toujours la même couleur pour la même température : bleu s'il fait froid, orange s'il fait chaud.</summary>
    public static (int R, int G, int B) Color(double degrees)
    {
        if (degrees <= Scale[0].Degrees)
        {
            return (Scale[0].R, Scale[0].G, Scale[0].B);
        }

        for (var i = 1; i < Scale.Length; i++)
        {
            var (from, to) = (Scale[i - 1], Scale[i]);

            if (degrees <= to.Degrees)
            {
                var part = (degrees - from.Degrees) / (to.Degrees - from.Degrees);
                return (Mix(from.R, to.R, part), Mix(from.G, to.G, part), Mix(from.B, to.B, part));
            }
        }

        return (Scale[^1].R, Scale[^1].G, Scale[^1].B);
    }

    private static double Rain(WeatherHour hour) => Math.Clamp(hour.RainChance ?? 0, 0, 100) / 100 * TallestRain;

    private static bool IsMarked(WeatherHour hour, DateTimeOffset current) => (int)Math.Round((hour.Time - current).TotalHours) % Step == 0;

    private static double X(DateTimeOffset time, DateTimeOffset current, double width) =>
        Margin + ((time - current).TotalHours + PastHours) / (PastHours + NextHours) * (width - 2 * Margin);

    private static double Smooth(double before, double from, double to, double after, double t)
    {
        var (t2, t3) = (t * t, t * t * t);
        var value = from + (to - before) / 2 * t
            + (before - 2.5 * from + 2 * to - after / 2) * t2
            + (1.5 * (from - to) + (after - before) / 2) * t3;
        return Math.Clamp(value, Math.Min(from, to) - 0.3, Math.Max(from, to) + 0.3);
    }

    private static string Hex((int R, int G, int B) color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>La couleur posée sur le fond de la carte : une vraie transparence serait appliquée deux fois par Android.</summary>
    private static string Faded((int R, int G, int B) color) =>
        Hex((Mix(0x1A, color.R, 0.5), Mix(0x2E, color.G, 0.5), Mix(0x4A, color.B, 0.5)));

    private static int Mix(int from, int to, double part) => (int)Math.Round(from + (to - from) * part);
}
