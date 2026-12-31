using System.Globalization;

namespace InstantMaree.Core;

/// <summary>Ce que montre le demi-cadran, textes déjà traduits.</summary>
/// <param name="Speed">Vitesse dans l'unité choisie ; null tant que le GPS ne la donne pas.</param>
/// <param name="Scale">Fin de l'échelle.</param>
/// <param name="Limit">Vitesse limite à marquer, sur le cadran agrandi ; au-delà, l'arc devient rouge.</param>
/// <param name="Fill">Part du cadran remplie, pendant que l'arc glisse vers une nouvelle échelle ; sinon déduite de la vitesse.</param>
public sealed record SpeedReading(double? Speed, int Scale, string Unit, string Course, string Trip, string Odometer, string Maximum, CultureInfo Culture,
    double? Limit = null, double? Fill = null);

/// <summary>Demi-cadran de vitesse, posé au bas de l'écran. Cotes pour une largeur de 412, mises à l'échelle.</summary>
public static class SpeedScene
{
    public const double Ratio = 243.0 / 412;

    private const double DesignWidth = 412;
    private const double CenterX = 206;
    private const double CenterY = 238;
    private const double Radius = 194;
    private const double HalfSweep = 84;

    private const string White = "#FFFFFF";
    private const string Aqua = "#5FD3C8";
    private const string Orange = "#F7A824";
    private const string Red = "#FF5A4F";
    private const string Muted = "#9FBBC8";
    private const string Pale = "#CFE0E8";

    private static readonly (int R, int G, int B)[] Ring = [(0x5F, 0xD3, 0xC8), (0x3C, 0x6F, 0x7E), (0xF7, 0xA8, 0x24)];

    public static IReadOnlyList<DialShape> Build(SpeedReading reading, double width, double height)
    {
        var shapes = new List<DialShape>();
        var u = Math.Min(width / DesignWidth, height / (DesignWidth * Ratio));

        if (u <= 0)
        {
            return shapes;
        }

        var left = (width - DesignWidth * u) / 2;

        shapes.Add(new DialPolygon(
            [At(-90, Radius, 4), .. Enumerable.Range(-45, 91).Select(step => At(step * 2, Radius)), At(90, Radius, 4)], "#0F1E34", 0.95));

        for (var angle = -90; angle < 90; angle += 3)
        {
            Line(angle, Radius, angle + 3, Radius, 9, Blend((angle + 91.5) / 180));
        }

        var (major, parts) = Divisions(reading.Scale);

        for (var i = 0; i <= reading.Scale / major * parts; i++)
        {
            var value = (double)major * i / parts;
            var angle = Angle(value);
            var big = i % parts == 0;
            Line(angle, 182, angle, big ? 171 : 176, big ? 2.4 : 1.4, big ? White : "#7F9BB0");

            if (big)
            {
                var (x, y) = Design(angle, 157);
                Text(((int)value).ToString(CultureInfo.InvariantCulture), x, y + 4.5, 12.5, Pale, DialWeight.SemiBold);
            }
        }

        var fill = Math.Clamp(reading.Fill ?? (reading.Speed ?? 0) / reading.Scale, 0, 1);

        if (fill > 0)
        {
            var end = Angle(fill * reading.Scale);

            // La comparaison porte sur la valeur affichée : 6,04 se lit 6,0 et ne dépasse pas.
            var tooFast = reading.Limit is { } allowed && Math.Round(reading.Speed ?? 0, 1) > Math.Round(allowed, 1);

            for (var angle = -HalfSweep; angle < end; angle += 2)
            {
                Line(angle, 187, Math.Min(angle + 2, end), 187, 5, tooFast ? Red : Orange);
            }
        }

        if (reading.Limit is { } limit && limit <= reading.Scale)
        {
            Line(Angle(limit), 169, Angle(limit), 198, 4, Red);
        }

        var digits = reading.Speed is { } shown
            ? shown.ToString(shown < 99.95 ? "F1" : "F0", reading.Culture)
            : "–";

        Text(reading.Unit, CenterX, CenterY - 134, 14, Aqua, DialWeight.Bold);
        Text(digits, CenterX, CenterY - 70, 78, White, DialWeight.Bold);
        Text(reading.Course, CenterX, CenterY - 40, 14, Pale, DialWeight.SemiBold);
        Text("TRIP", CenterX - 88, CenterY - 23, 11, Aqua, DialWeight.Bold);
        Text(reading.Trip, CenterX - 88, CenterY - 5, 17, White, DialWeight.Bold);
        Text("ODO", CenterX + 88, CenterY - 23, 11, Aqua, DialWeight.Bold);
        Text(reading.Odometer, CenterX + 88, CenterY - 5, 17, White, DialWeight.Bold);
        Text(reading.Maximum, CenterX, CenterY - 7, 12, Muted, DialWeight.SemiBold);

        return shapes;

        double Angle(double value) => -HalfSweep + 2 * HalfSweep * value / reading.Scale;

        (double X, double Y) Design(double angle, double distance)
        {
            var radians = angle * Math.PI / 180;
            return (CenterX + distance * Math.Sin(radians), CenterY - distance * Math.Cos(radians));
        }

        (double X, double Y) At(double angle, double distance, double drop = 0)
        {
            var (x, y) = Design(angle, distance);
            return (left + x * u, (y + drop) * u);
        }

        void Line(double fromAngle, double from, double toAngle, double to, double thickness, string color)
        {
            var (x1, y1) = At(fromAngle, from);
            var (x2, y2) = At(toAngle, to);
            shapes.Add(new DialLine(x1, y1, x2, y2, thickness * u, color));
        }

        void Text(string value, double x, double y, double size, string color, DialWeight weight)
        {
            if (value.Length > 0)
            {
                shapes.Add(new DialText(value, left + x * u, y * u, size * u, color, weight));
            }
        }
    }

    /// <summary>Pas des chiffres et nombre d'intervalles entre deux, toujours sur des valeurs rondes.</summary>
    private static (int Major, int Parts) Divisions(int scale) => scale switch
    {
        5 => (1, 2),
        8 or 10 => (2, 2),
        15 => (3, 3),
        20 or 25 or 30 => (5, 5),
        40 or 50 => (10, 5),
        60 => (10, 2),
        75 => (15, 3),
        120 => (20, 4),
        150 => (30, 3),
        240 => (40, 4),
        300 => (50, 5),
        480 => (80, 4),
        _ => (scale / (scale % 50 == 0 ? 5 : 4), 4),
    };

    /// <summary>De l'aqua à l'orange, comme l'anneau de l'horloge.</summary>
    private static string Blend(double position)
    {
        var place = Math.Clamp(position, 0, 1) * (Ring.Length - 1);
        var index = Math.Min((int)place, Ring.Length - 2);
        var (from, to, part) = (Ring[index], Ring[index + 1], place - index);
        return string.Create(CultureInfo.InvariantCulture, $"#{Mix(from.R, to.R):X2}{Mix(from.G, to.G):X2}{Mix(from.B, to.B):X2}");

        int Mix(int a, int b) => (int)Math.Round(a + (b - a) * part);
    }
}
