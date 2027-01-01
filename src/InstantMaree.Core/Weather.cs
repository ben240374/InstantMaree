using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InstantMaree.Core;

/// <summary>Le temps, réduit aux images que l'application sait montrer.</summary>
public enum SkyState
{
    Clear,
    PartlyCloudy,
    Cloudy,
    Fog,
    Drizzle,
    Rain,
    Showers,
    Snow,
    Thunderstorm,
}

public enum WindUnit
{
    Knots,
    KilometersPerHour,
    Beaufort,
}

/// <summary>Une heure de prévision. Vent et rafales en nœuds, hauteurs en mètres, directions d'où vient le vent ou la houle.</summary>
/// <param name="Sea">Hauteur totale des vagues : houle et mer du vent réunies.</param>
public sealed record WeatherHour(
    DateTimeOffset Time,
    double Temperature,
    int Code,
    bool IsDay,
    double? RainChance,
    double Wind,
    double Gust,
    double WindDirection,
    double? Sea,
    double? Swell,
    double? SwellPeriod,
    double? SwellDirection)
{
    /// <summary>Codes de l'Organisation météorologique mondiale, tels que les donne Open-Meteo.</summary>
    public SkyState State => Code switch
    {
        0 or 1 => SkyState.Clear,
        2 => SkyState.PartlyCloudy,
        45 or 48 => SkyState.Fog,
        >= 51 and <= 57 => SkyState.Drizzle,
        >= 61 and <= 67 => SkyState.Rain,
        >= 71 and <= 77 or 85 or 86 => SkyState.Snow,
        >= 80 and <= 82 => SkyState.Showers,
        >= 95 => SkyState.Thunderstorm,
        _ => SkyState.Cloudy,
    };
}

/// <param name="Hours">Prévisions heure par heure, triées ; vide si rien n'est disponible.</param>
public sealed record WeatherData(IReadOnlyList<WeatherHour> Hours, DateTimeOffset FetchedAt, TideError Error)
{
    /// <summary>L'heure en cours, si elle est couverte.</summary>
    public WeatherHour? At(DateTimeOffset now) => Hours.LastOrDefault(hour => hour.Time <= now) is { } hour
        && now - hour.Time < TimeSpan.FromHours(1) ? hour : null;

    /// <summary>De l'heure en cours à trois jours plus tard.</summary>
    public IEnumerable<WeatherHour> Upcoming(DateTimeOffset now) => Hours.Where(hour =>
        hour.Time > now - TimeSpan.FromHours(1) && hour.Time < now + TimeSpan.FromHours(WeatherClient.Hours - 1));
}

/// <summary>Conversion et présentation du vent.</summary>
public static class Winds
{
    /// <summary>Premier nœud de chaque force, de 1 à 12.</summary>
    private static readonly int[] BeaufortFrom = [1, 4, 7, 11, 17, 22, 28, 34, 41, 48, 56, 64];

    public static int Convert(double knots, WindUnit unit) => unit switch
    {
        WindUnit.KilometersPerHour => (int)Math.Round(knots * 1.852),
        WindUnit.Beaufort => BeaufortFrom.Count(from => from <= Math.Round(knots)),
        _ => (int)Math.Round(knots),
    };

    /// <summary>Indice de 0 (nord) à 7 (nord-ouest).</summary>
    public static int CompassIndex(double degrees) => (int)Math.Round((degrees % 360 + 360) % 360 / 45) % 8;
}

/// <summary>
/// Client d'Open-Meteo, gratuit et sans clé pour un usage non commercial.
/// La houle vient du modèle EWAM du service météorologique allemand : sa maille de 5 km
/// rend mieux l'abri des côtes que les modèles mondiaux.
/// </summary>
public sealed class WeatherClient(HttpClient http)
{
    /// <summary>Trois jours, et de quoi couvrir encore l'heure en cours une fois la copie locale vieillie.</summary>
    public const int Hours = 72;

    private const int RequestedHours = Hours + 3;

    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(20);

    public async Task<List<WeatherHour>> GetAsync(double latitude, double longitude, CancellationToken cancellation = default)
    {
        var place = string.Create(CultureInfo.InvariantCulture,
            $"latitude={latitude:F4}&longitude={longitude:F4}&timeformat=unixtime&timezone=UTC&past_hours={ForecastScene.PastHours}&forecast_hours={RequestedHours}");

        var sea = SeaAsync(place, cancellation);
        var sky = ParseSky(await ReadAsync(
            "https://api.open-meteo.com/v1/forecast?" + place + "&wind_speed_unit=kn"
            + "&hourly=temperature_2m,precipitation_probability,weather_code,is_day,wind_speed_10m,wind_gusts_10m,wind_direction_10m",
            cancellation).ConfigureAwait(false));

        return Merge(sky, await sea.ConfigureAwait(false));
    }

    /// <summary>La houle est un plus : son absence ne doit pas priver du vent.</summary>
    private async Task<SeaHours?> SeaAsync(string place, CancellationToken cancellation)
    {
        try
        {
            return ParseSea(await ReadAsync(
                "https://marine-api.open-meteo.com/v1/marine?" + place
                + "&models=ewam&hourly=wave_height,swell_wave_height,swell_wave_period,swell_wave_direction",
                cancellation).ConfigureAwait(false));
        }
        catch (TideApiException)
        {
            return null;
        }
    }

    private async Task<string> ReadAsync(string address, CancellationToken cancellation)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(CallTimeout);

        try
        {
            using var response = await http.GetAsync(new Uri(address), limit.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new TideApiException(TideError.Service, $"HTTP {(int)response.StatusCode}");
            }

            return await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or IOException)
        {
            throw new TideApiException(TideError.Network, "Service injoignable", exception);
        }
    }

    public static List<WeatherHour> Parse(string sky, string? sea) => Merge(ParseSky(sky), sea is null ? null : ParseSea(sea));

    private static SkyHours ParseSky(string json) => Read(json, WeatherJson.Default.SkyAnswer)?.Hourly
        ?? throw new TideApiException(TideError.Service, "Réponse incomplète");

    private static SeaHours? ParseSea(string json) => Read(json, WeatherJson.Default.SeaAnswer)?.Hourly;

    private static T? Read<T>(string json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> type)
    {
        try
        {
            return JsonSerializer.Deserialize(json, type);
        }
        catch (JsonException exception)
        {
            throw new TideApiException(TideError.Service, "Réponse illisible", exception);
        }
    }

    private static List<WeatherHour> Merge(SkyHours sky, SeaHours? sea)
    {
        var waves = new Dictionary<long, int>();

        for (var i = 0; i < (sea?.Time?.Length ?? 0); i++)
        {
            waves[sea!.Time![i]] = i;
        }

        var hours = new List<WeatherHour>();

        for (var i = 0; i < (sky.Time?.Length ?? 0); i++)
        {
            // Une heure sans température ni vent n'apprend rien : elle est passée.
            if (Value(sky.Temperature, i) is not { } temperature
                || Value(sky.Wind, i) is not { } wind
                || Value(sky.Gust, i) is not { } gust
                || Value(sky.Direction, i) is not { } direction
                || Value(sky.Code, i) is not { } code)
            {
                continue;
            }

            var time = sky.Time![i];
            int? wave = waves.TryGetValue(time, out var found) ? found : null;

            hours.Add(new WeatherHour(DateTimeOffset.FromUnixTimeSeconds(time), temperature, (int)code, Value(sky.IsDay, i) != 0,
                Value(sky.Rain, i), wind, gust, direction,
                Value(sea?.Height, wave), Value(sea?.Swell, wave), Value(sea?.Period, wave), Value(sea?.Direction, wave)));
        }

        return hours;
    }

    private static double? Value(double?[]? values, int? index) =>
        values is not null && index is { } i && i < values.Length ? values[i] : null;
}

/// <summary>Prévisions d'un port, gardées une heure ; hors ligne, la dernière copie sert tant qu'elle couvre l'instant présent.</summary>
public sealed class WeatherRepository(WeatherClient client, string cacheFolder, TimeProvider clock)
{
    private static readonly TimeSpan FreshFor = TimeSpan.FromHours(1);

    public async Task<WeatherData> GetAsync(TidePort port, CancellationToken cancellation = default)
    {
        var now = clock.GetUtcNow();
        var path = Path.Combine(cacheFolder, port.Id.Replace(':', '-') + ".json");
        var cached = await ReadAsync(path, cancellation).ConfigureAwait(false);

        if (cached is not null && now >= cached.FetchedAt && now - cached.FetchedAt < FreshFor && cached.At(now) is not null)
        {
            return cached;
        }

        try
        {
            var hours = await client.GetAsync(port.Latitude, port.Longitude, cancellation).ConfigureAwait(false);
            var data = new WeatherData(hours, now, hours.Count == 0 ? TideError.Service : TideError.None);
            await WriteAsync(path, data, cancellation).ConfigureAwait(false);
            return data;
        }
        catch (TideApiException exception)
        {
            return cached?.At(now) is not null
                ? cached with { Error = exception.Error }
                : new WeatherData([], now, exception.Error);
        }
    }

    private static async Task<WeatherData?> ReadAsync(string path, CancellationToken cancellation)
    {
        try
        {
            await using var file = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync(file, WeatherJson.Default.WeatherData, cancellation).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task WriteAsync(string path, WeatherData data, CancellationToken cancellation)
    {
        if (data.Error != TideError.None)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var draft = $"{path}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllTextAsync(draft, JsonSerializer.Serialize(data, WeatherJson.Default.WeatherData), cancellation).ConfigureAwait(false);
            File.Move(draft, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Sans copie, l'affichage du moment reste possible.
        }
    }
}

internal sealed record SkyAnswer(SkyHours? Hourly);

internal sealed record SkyHours(
    long[]? Time,
    [property: JsonPropertyName("temperature_2m")] double?[]? Temperature,
    [property: JsonPropertyName("precipitation_probability")] double?[]? Rain,
    [property: JsonPropertyName("weather_code")] double?[]? Code,
    [property: JsonPropertyName("is_day")] double?[]? IsDay,
    [property: JsonPropertyName("wind_speed_10m")] double?[]? Wind,
    [property: JsonPropertyName("wind_gusts_10m")] double?[]? Gust,
    [property: JsonPropertyName("wind_direction_10m")] double?[]? Direction);

internal sealed record SeaAnswer(SeaHours? Hourly);

internal sealed record SeaHours(
    long[]? Time,
    [property: JsonPropertyName("wave_height")] double?[]? Height,
    [property: JsonPropertyName("swell_wave_height")] double?[]? Swell,
    [property: JsonPropertyName("swell_wave_period")] double?[]? Period,
    [property: JsonPropertyName("swell_wave_direction")] double?[]? Direction);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, IgnoreReadOnlyProperties = true)]
[JsonSerializable(typeof(SkyAnswer))]
[JsonSerializable(typeof(SeaAnswer))]
[JsonSerializable(typeof(WeatherData))]
internal sealed partial class WeatherJson : JsonSerializerContext;
