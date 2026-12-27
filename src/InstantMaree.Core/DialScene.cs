using System.Globalization;

namespace InstantMaree.Core;

public enum DialWeight
{
    Medium,
    SemiBold,
    Bold,
}

/// <summary>Les éléments à dessiner, dans l'ordre. L'application les trace, les tests les vérifient.</summary>
public abstract record DialShape;

/// <summary>Disque plein ; dégradé de Top à Bottom, en diagonale si Diagonal.</summary>
public sealed record DialDisc(double X, double Y, double Radius, string Top, string? Middle, string Bottom, bool Diagonal = false) : DialShape;

/// <summary>Mer : contour à remplir, limité au disque (ClipX, ClipY, ClipRadius).</summary>
public sealed record DialSea(IReadOnlyList<(double X, double Y)> Points, string Top, string Bottom, double Opacity,
    double ClipX, double ClipY, double ClipRadius) : DialShape;

public sealed record DialLine(double X1, double Y1, double X2, double Y2, double Width, string Color, double Opacity = 1) : DialShape;

/// <summary>Texte centré sur X ; Y est la ligne de base.</summary>
public sealed record DialText(string Value, double X, double Y, double Size, string Color, DialWeight Weight, double Opacity = 1) : DialShape;

/// <summary>Textes du cadran, déjà traduits.</summary>
public sealed record DialLabels(string HighTide, string LowTide, string Coefficient, CultureInfo Culture);

/// <summary>Géométrie du cadran. Les cotes sont exprimées pour un rayon de 480 puis mises à l'échelle.</summary>
public static class DialScene
{
    private const string Navy = "#0B1626";
    private const string Orange = "#F7A824";
    private const string LightOrange = "#FFD48A";
    private const string White = "#FFFFFF";
    private const string Pale = "#E3F3F4";

    private const double DesignRadius = 480;
    private const double RimWidth = 22;
    private const double SeaTravel = 230;

    public static IReadOnlyList<DialShape> Build(
        TideClock? clock, double width, double height, TimeZoneInfo zone, int heightDecimals, DialLabels labels)
    {
        var shapes = new List<DialShape>();
        var outer = Math.Min(width, height) / 2 - 2;

        if (outer <= 0)
        {
            return shapes;
        }

        var u = outer / (DesignRadius + RimWidth);
        var radius = DesignRadius * u;
        var (cx, cy) = (width / 2, height / 2);

        shapes.Add(new DialDisc(cx, cy, outer, "#5FD3C8", "#2A5D73", Orange, Diagonal: true));
        shapes.Add(new DialDisc(cx, cy, radius + 6 * u, Navy, null, Navy));
        shapes.Add(new DialDisc(cx, cy, radius, "#1D3558", null, "#2B5478"));

        var level = cy + (0.5 - (clock?.Level ?? 0.5)) * 2 * SeaTravel * u;
        shapes.Add(Sea(level - 10 * u, 11 * u, 1.2, "#3FA9B5", "#3FA9B5", 0.35));
        shapes.Add(Sea(level, 13 * u, 0, "#1F7F92", "#0C3550", 1));

        for (var angle = 0; angle < 360; angle += 5)
        {
            if (angle % 180 == 0)
            {
                Tick(angle, 470, 446, 8, Orange, 1);
            }
            else if (angle % 30 == 0)
            {
                Tick(angle, 470, 446, 5, White, 1);
            }
            else
            {
                Tick(angle, 468, 458, 2, White, 0.28);
            }
        }

        if (clock is null)
        {
            return shapes;
        }

        AddMarks(clock.FallingMarks, 30);
        AddMarks(clock.RisingMarks, 210);

        var high = clock.NextHigh;
        var highDetail = Meters(high.Height, heightDecimals);

        if (high.Coefficient is { } coefficient)
        {
            highDetail += string.Create(labels.Culture, $" · {labels.Coefficient} {coefficient}");
        }

        Text(labels.HighTide, 0, -400, 29, White, DialWeight.SemiBold);
        Text(Hour(high.Time), 0, -338, 64, Orange, DialWeight.Bold);
        Text(highDetail, 0, -298, 27, Pale, DialWeight.Medium);

        Text(labels.LowTide, 0, 322, 29, White, DialWeight.SemiBold);
        Text(Hour(clock.NextLow.Time), 0, 384, 64, Orange, DialWeight.Bold);
        Text(Meters(clock.NextLow.Height, heightDecimals), 0, 424, 27, Pale, DialWeight.Medium);

        // L'aiguille : une ombre légère, puis le trait et l'axe.
        var (tipX, tipY) = At(clock.NeedleAngle, 285);
        var (tailX, tailY) = At(clock.NeedleAngle + 180, 58);
        shapes.Add(new DialLine(tailX, tailY + 5 * u, tipX, tipY + 5 * u, 17 * u, "#000000", 0.22));
        shapes.Add(new DialLine(tailX, tailY, tipX, tipY, 13 * u, White));
        shapes.Add(new DialDisc(cx, cy, 24 * u, White, null, White));
        shapes.Add(new DialDisc(cx, cy, 11 * u, Orange, null, Orange));

        return shapes;

        (double X, double Y) At(double degrees, double distance)
        {
            var radians = degrees * Math.PI / 180;
            return (cx + distance * u * Math.Sin(radians), cy - distance * u * Math.Cos(radians));
        }

        void Tick(double angle, double from, double to, double thickness, string color, double opacity)
        {
            var (x1, y1) = At(angle, from);
            var (x2, y2) = At(angle, to);
            shapes.Add(new DialLine(x1, y1, x2, y2, thickness * u, color, opacity));
        }

        void Text(string value, double x, double y, double size, string color, DialWeight weight, double opacity = 1) =>
            shapes.Add(new DialText(value, cx + x * u, cy + y * u, size * u, color, weight, opacity));

        void AddMarks(IReadOnlyList<TideMark> marks, double firstAngle)
        {
            for (var i = 0; i < marks.Count; i++)
            {
                var mark = marks[i];
                var (px, py) = At(firstAngle + 30 * i, 368);
                var (x, y) = ((px - cx) / u, (py - cy) / u);
                var opacity = mark.IsPast ? 0.55 : 1;

                Text(mark.Number.ToString(CultureInfo.InvariantCulture), x, y - 8, 50, White, DialWeight.SemiBold, opacity);
                Text(Hour(mark.Time), x, y + 27, 31, LightOrange, DialWeight.SemiBold, opacity);
                Text(Meters(mark.Height, 1), x, y + 56, 22, "#D5EEF0", DialWeight.Medium, opacity);
            }
        }

        DialSea Sea(double y, double amplitude, double phase, string top, string bottom, double opacity)
        {
            const int steps = 60;
            var points = new List<(double, double)>(steps + 3);

            for (var i = 0; i <= steps; i++)
            {
                points.Add((cx - radius + 2 * radius * i / steps, y + amplitude * Math.Sin(phase + 4 * Math.PI * i / steps)));
            }

            points.Add((cx + radius, cy + radius));
            points.Add((cx - radius, cy + radius));
            return new DialSea(points, top, bottom, opacity, cx, cy, radius);
        }

        string Hour(DateTimeOffset time) => LocalHour(time, zone);

        string Meters(double value, int decimals) => value.ToString("F" + decimals, labels.Culture) + " m";
    }

    /// <summary>Heure du port, arrondie à la minute la plus proche.</summary>
    public static string LocalHour(DateTimeOffset time, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(time.AddSeconds(30), zone).ToString("HH:mm", CultureInfo.InvariantCulture);
}
