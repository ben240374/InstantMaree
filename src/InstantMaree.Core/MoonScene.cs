namespace InstantMaree.Core;

/// <summary>Le ciel étoilé, l'ombre de la Lune et les petites icônes de phase.</summary>
public static class MoonScene
{
    /// <summary>
    /// Ombre à poser sur l'image de la pleine lune. Le bord est adouci par couches
    /// successives, et l'ombre reste un peu transparente, comme la lumière cendrée.
    /// Vue de l'hémisphère nord : la Lune croissante est éclairée à droite.
    /// </summary>
    public static IReadOnlyList<DialShape> Shadow(double angle, double x, double y, double radius)
    {
        double[] offsets = [-7, -4.5, -2, 0.5, 3, 5.5];
        var shapes = new List<DialShape>(offsets.Length);

        foreach (var offset in offsets)
        {
            // Le décalage éloigne ou rapproche la limite d'ombre, sans jamais changer de côté.
            var shifted = angle < 180
                ? Math.Clamp(angle + offset, 0, 180)
                : Math.Clamp(angle - offset, 180, 360);

            if (shifted != 180)
            {
                shapes.Add(Dark(shifted, x, y, radius, "#050A14", 0.31));
            }
        }

        return shapes;
    }

    /// <summary>Petite lune schématique pour les prochaines phases et le calendrier.</summary>
    public static IReadOnlyList<DialShape> Icon(MoonPhaseName phase, double x, double y, double radius)
    {
        var angle = (int)phase * 45.0;
        List<DialShape> shapes = [new DialDisc(x, y, radius, "#F2F6F8", null, "#F2F6F8")];

        if (phase != MoonPhaseName.FullMoon)
        {
            shapes.Add(Dark(angle, x, y, radius - Math.Max(1, radius * 0.06), "#1D3558", 1));
        }

        return shapes;
    }

    /// <summary>Fond étoilé. Le tirage est fixe : les étoiles ne bougent pas d'un affichage à l'autre.</summary>
    public static IReadOnlyList<DialShape> Stars(double width, double height)
    {
        string[] colors = ["#2F4A6B", "#4A6A8C", "#7F9DB8", "#C9DCE8"];
        var random = new Random(1969);
        var shapes = new List<DialShape>();

        for (var i = 0; i < 140; i++)
        {
            var color = colors[Math.Min(3, (int)(4 * Math.Pow(random.NextDouble(), 1.7)))];
            shapes.Add(new DialDisc(random.NextDouble() * width, random.NextDouble() * height,
                0.5 + 1.1 * Math.Pow(random.NextDouble(), 3), color, null, color));
        }

        return shapes;
    }

    private static DialSea Dark(double angle, double x, double y, double radius, string color, double opacity)
    {
        const int steps = 48;
        var waxing = angle < 180;
        var side = waxing ? -1 : 1;
        var terminator = (waxing ? 1 : -1) * Math.Cos(angle * Math.PI / 180);
        var points = new List<(double, double)>(2 * steps + 2);

        // Le bord sombre du disque, de haut en bas, puis retour le long de la limite d'ombre.
        for (var i = 0; i <= steps; i++)
        {
            var t = Math.PI * i / steps;
            points.Add((x + side * radius * Math.Sin(t), y - radius * Math.Cos(t)));
        }

        for (var i = steps; i >= 0; i--)
        {
            var t = Math.PI * i / steps;
            points.Add((x + terminator * radius * Math.Sin(t), y - radius * Math.Cos(t)));
        }

        return new DialSea(points, color, color, opacity, x, y, radius);
    }
}
