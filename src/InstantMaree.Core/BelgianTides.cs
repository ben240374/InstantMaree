using System.Globalization;

namespace InstantMaree.Core;

/// <summary>
/// Tables officielles de la côte belge, embarquées dans l'application.
/// Source : MDK - afdeling Kust - Vlaamse Hydrografie (Getijtafels).
/// Le fichier est produit par tools/extraire_tables_belges.py, une fois par an.
/// </summary>
public static class BelgianTides
{
    private static readonly Lazy<Dictionary<string, List<TideEvent>>> Tables = new(Load);

    public static IReadOnlyList<TideEvent> For(TidePort port) =>
        Tables.Value.TryGetValue(port.Id, out var events) ? events : [];

    private static Dictionary<string, List<TideEvent>> Load()
    {
        var tables = new Dictionary<string, List<TideEvent>>(StringComparer.Ordinal);

        foreach (var fields in EmbeddedCsv.Read("belgique.csv"))
        {
            var id = "be:" + fields[0];

            if (!tables.TryGetValue(id, out var events))
            {
                tables[id] = events = [];
            }

            var time = DateTimeOffset.ParseExact(fields[1], "yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
            var height = int.Parse(fields[3], CultureInfo.InvariantCulture) / 10.0;
            events.Add(new TideEvent(time, height, fields[2] == "H"));
        }

        return tables;
    }
}
