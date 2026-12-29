using System.Globalization;

namespace InstantMaree.Core;

/// <summary>Coordonnées en degrés et minutes décimales, comme sur les cartes marines et la VHF.</summary>
public static class Coordinates
{
    /// <summary>« 47°28,924' N   3°07,051' W ». Les lettres sont internationales : W, jamais O.</summary>
    public static string Format(double latitude, double longitude, CultureInfo culture) =>
        $"{Part(latitude, 'N', 'S', culture)}   {Part(longitude, 'E', 'W', culture)}";

    private static string Part(double value, char positive, char negative, CultureInfo culture)
    {
        // Compter en millièmes de minute évite un « 59,9996 » affiché « 60,000 ».
        var thousandths = (long)Math.Round(Math.Abs(value) * 60_000);
        var minutes = (thousandths % 60_000 / 1000.0).ToString("00.000", culture);
        return $"{thousandths / 60_000}°{minutes}' {(value < 0 ? negative : positive)}";
    }
}
