using System.Globalization;

namespace InstantMaree.Core;

/// <summary>Le saint ou la fête du jour, d'après le calendrier français usuel.</summary>
public static class Saints
{
    private static readonly Lazy<Dictionary<int, string[]>> Months = new(() => EmbeddedCsv.Read("saints.csv")
        .ToDictionary(fields => int.Parse(fields[0], CultureInfo.InvariantCulture), fields => fields[1..]));

    public static string On(DateOnly date) => Months.Value[date.Month][date.Day - 1];
}
