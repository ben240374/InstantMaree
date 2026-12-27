namespace InstantMaree.Core;

/// <summary>Une pleine mer ou une basse mer.</summary>
/// <param name="Time">Instant de la marée, toujours en UTC.</param>
/// <param name="Height">Hauteur d'eau en mètres, au-dessus du zéro du port.</param>
/// <param name="IsHigh">Vrai pour une pleine mer.</param>
/// <param name="Coefficient">Coefficient de marée : pleines mers françaises seulement.</param>
public sealed record TideEvent(DateTimeOffset Time, double Height, bool IsHigh, int? Coefficient = null);

public enum TideCountry
{
    Belgium,
    France,
}

/// <param name="Id">Identifiant unique ; pour la France, c'est celui d'api-maree.fr.</param>
public sealed record TidePort(string Id, string Name, TideCountry Country, double Latitude, double Longitude)
{
    /// <summary>Les tables belges sont publiées au décimètre, l'API française au millimètre.</summary>
    public int HeightDecimals => Country == TideCountry.Belgium ? 1 : 2;

    public TimeZoneInfo TimeZone => TimeZoneInfo.FindSystemTimeZoneById(
        Country == TideCountry.Belgium ? "Europe/Brussels" : "Europe/Paris");

    /// <summary>Date du jour au port.</summary>
    public DateOnly LocalDate(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, TimeZone).DateTime);
}
