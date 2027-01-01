using System.Globalization;

namespace InstantMaree.Core;

/// <summary>Durées telles qu'elles s'affichent : « 4 h 18 », « 26 min », « + 33 s ».</summary>
public static class Durations
{
    /// <summary>Temps restant, arrondi à la minute supérieure pour ne jamais annoncer zéro trop tôt.</summary>
    public static string Until(TimeSpan time) => Minutes((int)Math.Ceiling(time.TotalMinutes));

    /// <summary>Temps écoulé, en minutes entières.</summary>
    public static string Since(TimeSpan time) => Minutes((int)Math.Floor(time.TotalMinutes));

    /// <summary>Durée entre deux heures affichées, à la minute.</summary>
    public static string Lasting(TimeSpan time) => Minutes((int)Math.Round(time.TotalMinutes));

    /// <summary>Écart signé, à la seconde.</summary>
    public static string Signed(TimeSpan time)
    {
        var seconds = (int)Math.Round(Math.Abs(time.TotalSeconds));
        var sign = seconds == 0 ? "" : time < TimeSpan.Zero ? "− " : "+ ";
        return sign + (seconds < 60
            ? $"{seconds} s"
            : string.Create(CultureInfo.InvariantCulture, $"{seconds / 60} min {seconds % 60:00} s"));
    }

    private static string Minutes(int minutes) => minutes < 60
        ? $"{minutes} min"
        : string.Create(CultureInfo.InvariantCulture, $"{minutes / 60} h {minutes % 60:00}");
}
