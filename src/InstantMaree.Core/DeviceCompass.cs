namespace InstantMaree.Core;

/// <summary>Direction vers laquelle l'appareil est tenu.</summary>
public static class DeviceCompass
{
    /// <summary>
    /// Direction en degrés depuis le nord magnétique, d'après la matrice de rotation d'Android
    /// (neuf valeurs, de l'appareil vers est, nord, haut). À plat, c'est le haut de l'écran qui
    /// compte ; debout, ce que l'on a devant soi. Entre les deux, les deux indications concordent :
    /// leur somme reste donc juste quelle que soit l'inclinaison.
    /// </summary>
    /// <param name="matrix">Matrice de rotation, ligne par ligne.</param>
    /// <param name="quarterTurns">Quarts de tour de l'écran : 0 debout, 1 et 3 couché, 2 à l'envers.</param>
    public static double? Heading(ReadOnlySpan<float> matrix, int quarterTurns)
    {
        var (column, sign) = quarterTurns switch { 1 => (0, 1), 2 => (1, -1), 3 => (0, -1), _ => (1, 1) };
        double east = sign * matrix[column] - matrix[2];
        double north = sign * matrix[3 + column] - matrix[5];

        return Math.Abs(east) + Math.Abs(north) < 0.01 ? null : (Math.Atan2(east, north) * 180 / Math.PI + 360) % 360;
    }
}
