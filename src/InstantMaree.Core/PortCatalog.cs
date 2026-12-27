using System.Globalization;
using System.Reflection;

namespace InstantMaree.Core;

/// <summary>Les ports proposés : quatre en Belgique, ceux d'api-maree.fr en France.</summary>
public static class PortCatalog
{
    public const string DefaultPortId = "be:oostende";

    private static readonly Dictionary<string, TidePort> ById;

    static PortCatalog()
    {
        All = Load();
        ById = All.ToDictionary(port => port.Id, StringComparer.Ordinal);
    }

    public static IReadOnlyList<TidePort> All { get; }

    public static TidePort? Find(string? id) => id is not null && ById.TryGetValue(id, out var port) ? port : null;

    public static TidePort Default => ById[DefaultPortId];

    private static List<TidePort> Load()
    {
        var ports = new List<TidePort>();

        foreach (var fields in EmbeddedCsv.Read("ports.csv"))
        {
            var country = fields[0] == "BE" ? TideCountry.Belgium : TideCountry.France;
            ports.Add(new TidePort((country == TideCountry.Belgium ? "be:" : "fr:") + fields[1], fields[2], country,
                double.Parse(fields[3], CultureInfo.InvariantCulture), double.Parse(fields[4], CultureInfo.InvariantCulture)));
        }

        return ports;
    }
}

/// <summary>Petits fichiers « champ;champ » embarqués dans l'assemblage ; « # » commence un commentaire.</summary>
internal static class EmbeddedCsv
{
    public static IEnumerable<string[]> Read(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Ressource absente : {name}");
        using var reader = new StreamReader(stream);

        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0 && line[0] != '#')
            {
                yield return line.Split(';');
            }
        }
    }
}
