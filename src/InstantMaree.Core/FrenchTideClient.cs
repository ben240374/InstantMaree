using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace InstantMaree.Core;

public enum TideError
{
    None,

    /// <summary>Port français choisi, mais aucune clé api-maree.fr n'est enregistrée.</summary>
    MissingKey,

    /// <summary>L'API refuse la clé.</summary>
    InvalidKey,

    /// <summary>Trop de demandes : le quota horaire du compte est atteint.</summary>
    Quota,

    /// <summary>Pas de réseau, ou délai dépassé.</summary>
    Network,

    /// <summary>Réponse inattendue du service.</summary>
    Service,

    /// <summary>Les données embarquées ou en mémoire ne couvrent pas la date du jour.</summary>
    OutOfRange,
}

public sealed class TideApiException(TideError error, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public TideError Error { get; } = error;
}

/// <summary>Client de https://api-maree.fr (pleines mers, basses mers, hauteurs, coefficients).</summary>
public sealed class FrenchTideClient(HttpClient http)
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(20);

    public async Task<List<TideEvent>> GetAsync(
        string siteId, DateOnly from, DateOnly to, string apiKey, CancellationToken cancellation = default)
    {
        // Heures demandées en UTC : aucune ambiguïté aux changements d'heure.
        var uri = string.Create(CultureInfo.InvariantCulture,
            $"https://api-maree.fr/tide-extrema?site={Uri.EscapeDataString(siteId)}&from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&tz=UTC");

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(CallTimeout);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);

            // La clé voyage dans l'en-tête, jamais dans l'adresse.
            if (!AuthenticationHeaderValue.TryParse($"Bearer {apiKey}", out var authorization))
            {
                throw new TideApiException(TideError.InvalidKey, "Clé mal formée");
            }

            request.Headers.Authorization = authorization;

            using var response = await http.SendAsync(request, limit.Token).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new TideApiException(ErrorFor(response.StatusCode, body), $"HTTP {(int)response.StatusCode}");
            }

            return Parse(body);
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

    /// <summary>Lit la réponse de /tide-extrema demandée en UTC.</summary>
    public static List<TideEvent> Parse(string json)
    {
        try
        {
            var answer = JsonSerializer.Deserialize(json, TideJson.Default.ExtremaAnswer);

            if (answer?.Data is null || answer.Timezone != "UTC")
            {
                throw new TideApiException(TideError.Service, "Réponse incomplète");
            }

            var events = new List<TideEvent>();

            foreach (var day in answer.Data)
            {
                foreach (var extremum in day.Extrema ?? [])
                {
                    var time = DateTimeOffset.ParseExact($"{day.Date} {extremum.Time}", "yyyy-MM-dd HH:mm",
                        CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

                    var isHigh = extremum.Type switch
                    {
                        "PM" => true,
                        "BM" => false,
                        _ => throw new FormatException($"Type de marée inconnu : {extremum.Type}"),
                    };

                    events.Add(new TideEvent(time, extremum.Height, isHigh, extremum.Coef));
                }
            }

            events.Sort((a, b) => a.Time.CompareTo(b.Time));
            return events;
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            throw new TideApiException(TideError.Service, "Réponse illisible", exception);
        }
    }

    private static TideError ErrorFor(HttpStatusCode status, string body) => status switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => TideError.InvalidKey,
        HttpStatusCode.TooManyRequests => TideError.Quota,
        _ when body.Contains("invalid_api_key", StringComparison.Ordinal) => TideError.InvalidKey,
        _ => TideError.Service,
    };
}

internal sealed record ExtremaAnswer(string? Timezone, List<ExtremaDay>? Data);

internal sealed record ExtremaDay(string Date, List<Extremum>? Extrema);

internal sealed record Extremum(string Type, string Time, double Height, int? Coef);

internal sealed record CachedTides(DateTimeOffset FetchedAt, List<TideEvent> Events);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ExtremaAnswer))]
[JsonSerializable(typeof(CachedTides))]
internal sealed partial class TideJson : JsonSerializerContext;
