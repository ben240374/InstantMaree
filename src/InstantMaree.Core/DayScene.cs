using System.Globalization;

namespace InstantMaree.Core;

/// <summary>La courbe de la marée sur une journée.</summary>
public static class DayScene
{
    public static IReadOnlyList<DialShape> Build(
        IReadOnlyList<TideEvent> events, DateOnly date, DateTimeOffset now, double width, double height, TidePort port, CultureInfo culture)
    {
        const double marginX = 14, top = 44, bottom = 26;
        var shapes = new List<DialShape>();
        var zone = port.TimeZone;
        var from = TideDays.Midnight(date, zone);
        var to = TideDays.Midnight(date.AddDays(1), zone);
        var tides = TideDays.On(events, date, zone);

        if (tides.Count < 2 || width < 100 || height < 100)
        {
            return shapes;
        }

        var (lowest, highest) = (tides.Min(t => t.Height), tides.Max(t => t.Height));
        var range = Math.Max(0.1, highest - lowest);
        var (floor, ceiling) = (height - bottom, top);

        // Sous la basse mer, une bande d'eau reste visible.
        double X(DateTimeOffset time) => marginX + (time - from) / (to - from) * (width - 2 * marginX);
        double Y(double value) => floor - 40 - (value - lowest) / range * (floor - 40 - ceiling);

        var curve = new List<(double X, double Y)>();
        const int steps = 144;

        for (var i = 0; i <= steps; i++)
        {
            var time = from + (to - from) * ((double)i / steps);

            if (TideDays.HeightAt(events, time) is { } value)
            {
                curve.Add((X(time), Y(value)));
            }
        }

        if (curve.Count < 2)
        {
            return shapes;
        }

        // Le rognage circulaire de DialSea est neutralisé par un très grand rayon.
        List<(double, double)> water = [.. curve, (curve[^1].X, floor), (curve[0].X, floor)];
        shapes.Add(new DialSea(water, "#2A9AA8", "#0F4561", 1, width / 2, height / 2, width + height));

        for (var i = 1; i < curve.Count; i++)
        {
            shapes.Add(new DialLine(curve[i - 1].X, curve[i - 1].Y, curve[i].X, curve[i].Y, 2.5, "#8FE3DC"));
        }

        for (var hour = 0; hour <= 24; hour += 6)
        {
            var local = date.ToDateTime(TimeOnly.MinValue).AddHours(hour);
            var x = X(new DateTimeOffset(local, zone.GetUtcOffset(local)));
            shapes.Add(new DialLine(x, floor, x, floor + 4, 1.5, "#9FBBC8"));
            shapes.Add(new DialText($"{hour} h", Math.Clamp(x, 14, width - 16), height - 6, 11, "#9FBBC8", DialWeight.Medium));
        }

        // La ligne de l'instant passe sous les textes, son point au-dessus de la courbe.
        double? current = now >= from && now < to ? TideDays.HeightAt(events, now) : null;

        if (current is not null)
        {
            shapes.Add(new DialLine(X(now), 6, X(now), floor, 1.5, "#FFFFFF", 0.45));
        }

        foreach (var tide in tides)
        {
            var (x, y) = (X(tide.Time), Y(tide.Height));
            var textX = Math.Clamp(x, 24, width - 24);
            var color = tide.IsHigh ? "#F7A824" : "#FFFFFF";
            shapes.Add(new DialDisc(x, y, 4.5, color, null, color));

            var first = tide.IsHigh ? y - 26 : y + 19;
            shapes.Add(new DialText(DialScene.LocalHour(tide.Time, zone), textX, first, 14, color, DialWeight.Bold));
            shapes.Add(new DialText(tide.Height.ToString("F1", culture) + " m", textX, first + 14, 11, "#E3F3F4", DialWeight.Medium));
        }

        if (current is { } level)
        {
            shapes.Add(new DialDisc(X(now), Y(level), 6, "#FFFFFF", null, "#FFFFFF"));
            shapes.Add(new DialDisc(X(now), Y(level), 3, "#F7A824", null, "#F7A824"));
        }

        return shapes;
    }
}
