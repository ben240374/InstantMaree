using System.Text.Json;

namespace InstantMaree.Core;

/// <param name="Events">Marées triées ; vide si rien n'est disponible.</param>
/// <param name="Error">Ce qui a empêché la mise à jour ; des marées en mémoire peuvent rester utilisables.</param>
public sealed record TideData(IReadOnlyList<TideEvent> Events, TideError Error);

/// <summary>
/// Fournit les marées d'un port : tables embarquées pour la Belgique, API pour la
/// France avec une copie locale de 30 jours qui prend le relais sans réseau.
/// </summary>
public sealed class TideRepository(
    FrenchTideClient client,
    Func<Task<string?>> readApiKey,
    string cacheFolder,
    TimeProvider clock)
{
    /// <summary>L'API accepte de J-30 à J+30 ; un jour de marge évite un refus autour de minuit.</summary>
    private const int DaysAhead = 29;

    private static readonly TimeSpan FreshFor = TimeSpan.FromHours(24);

    public async Task<TideData> GetAsync(TidePort port, bool forceRefresh = false, CancellationToken cancellation = default)
    {
        var now = clock.GetUtcNow();

        if (port.Country == TideCountry.Belgium)
        {
            return Checked(BelgianTides.For(port), TideError.None, now);
        }

        var cached = await ReadCacheAsync(port, cancellation).ConfigureAwait(false);
        var age = now - cached?.FetchedAt;

        if (!forceRefresh && cached is not null && age >= TimeSpan.Zero && age < FreshFor
            && TideClock.At(cached.Events, now) is not null)
        {
            return new TideData(cached.Events, TideError.None);
        }

        var error = TideError.None;
        var key = (await readApiKey().ConfigureAwait(false))?.Trim();

        if (string.IsNullOrEmpty(key))
        {
            error = TideError.MissingKey;
        }
        else
        {
            try
            {
                var today = DateOnly.FromDateTime(now.UtcDateTime);
                var events = await client.GetAsync(port.Id[3..], today.AddDays(-2), today.AddDays(DaysAhead), key, cancellation)
                    .ConfigureAwait(false);

                cached = new CachedTides(now, events);
                await WriteCacheAsync(port, cached, cancellation).ConfigureAwait(false);
            }
            catch (TideApiException exception)
            {
                error = exception.Error;
            }
        }

        return Checked(cached?.Events ?? [], error, now);
    }

    /// <summary>Signale des données qui ne couvrent plus l'instant présent, si rien de plus précis n'est connu.</summary>
    private static TideData Checked(IReadOnlyList<TideEvent> events, TideError error, DateTimeOffset now) =>
        new(events, error == TideError.None && TideClock.At(events, now) is null ? TideError.OutOfRange : error);

    private string PathFor(TidePort port) => Path.Combine(cacheFolder, port.Id[3..] + ".json");

    private async Task<CachedTides?> ReadCacheAsync(TidePort port, CancellationToken cancellation)
    {
        try
        {
            await using var file = File.OpenRead(PathFor(port));
            return await JsonSerializer.DeserializeAsync(file, TideJson.Default.CachedTides, cancellation).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException)
        {
            // Copie absente ou abîmée : on fera comme s'il n'y en avait pas.
            return null;
        }
    }

    private async Task WriteCacheAsync(TidePort port, CachedTides tides, CancellationToken cancellation)
    {
        try
        {
            Directory.CreateDirectory(cacheFolder);

            // Écriture à côté puis remplacement : une coupure ne laisse jamais un fichier à moitié écrit.
            var target = PathFor(port);
            var draft = $"{target}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllTextAsync(draft, JsonSerializer.Serialize(tides, TideJson.Default.CachedTides), cancellation)
                .ConfigureAwait(false);
            File.Move(draft, target, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Stockage plein : l'affichage du jour reste possible, seule la copie hors ligne manque.
        }
    }
}
