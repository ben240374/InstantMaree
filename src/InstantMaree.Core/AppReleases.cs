using System.Text.Json;
using System.Text.Json.Serialization;

namespace InstantMaree.Core;

/// <summary>Une version de l'application publiée sur GitHub.</summary>
/// <param name="IsTrial">Version d'essai : sa signature change à chaque fois, il faut désinstaller la précédente.</param>
/// <param name="Download">L'APK lui-même.</param>
public sealed record AppRelease(Version Version, bool IsTrial, Uri Download);

/// <summary>
/// Cherche une version plus récente sur GitHub. Une seule adresse est lue, celle du dépôt
/// de l'application, sans rien envoyer de l'utilisateur.
/// </summary>
public sealed class AppReleaseClient(HttpClient http)
{
    public const string Repository = "ben240374/InstantMaree";

    private const string ListUrl = $"https://api.github.com/repos/{Repository}/releases?per_page=20";
    private const string DownloadPrefix = $"/{Repository}/releases/download/";

    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(15);

    /// <summary>La version à proposer, ou null si celle-ci est à jour.</summary>
    public async Task<AppRelease?> FindNewerAsync(Version current, CancellationToken cancellation = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(CallTimeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, ListUrl);
        request.Headers.TryAddWithoutValidation("User-Agent", $"InstantMaree (+https://github.com/{Repository})");
        request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");

        using var response = await http.SendAsync(request, limit.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        return Newer(await response.Content.ReadAsStringAsync(limit.Token).ConfigureAwait(false), current);
    }

    /// <summary>Dès qu'une version définitive existe, les essais ne sont plus proposés.</summary>
    public static AppRelease? Newer(string json, Version current)
    {
        var releases = (JsonSerializer.Deserialize(json, ReleaseJson.Default.GitHubReleaseArray) ?? [])
            .Select(Read)
            .OfType<AppRelease>()
            .ToList();

        var offered = releases.Any(release => !release.IsTrial) ? releases.Where(release => !release.IsTrial) : releases;
        return offered.Where(release => release.Version > Complete(current)).MaxBy(release => release.Version);
    }

    private static AppRelease? Read(GitHubRelease release)
    {
        // « v1.4.0 » ou « v1.4.0-essai.12 » ; tout autre nom est ignoré.
        var tag = release.TagName ?? "";
        var dash = tag.IndexOf("-essai.", StringComparison.Ordinal);
        var number = dash < 0 ? tag : tag[..dash];

        if (release.Draft || !number.StartsWith('v') || !Version.TryParse(number[1..], out var version))
        {
            return null;
        }

        var apk = (release.Assets ?? [])
            .Where(asset => asset.Name?.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) == true)
            .Select(asset => Uri.TryCreate(asset.Address, UriKind.Absolute, out var address) ? address : null)
            .FirstOrDefault(address => address is { Scheme: "https", Host: "github.com" }
                && address.AbsolutePath.StartsWith(DownloadPrefix, StringComparison.OrdinalIgnoreCase));

        return apk is null ? null : new AppRelease(Complete(version), release.Prerelease || dash >= 0, apk);
    }

    /// <summary>« 1.4 » et « 1.4.0 » sont la même version.</summary>
    private static Version Complete(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));
}

internal sealed record GitHubRelease(
    [property: JsonPropertyName("tag_name")] string? TagName,
    [property: JsonPropertyName("draft")] bool Draft,
    [property: JsonPropertyName("prerelease")] bool Prerelease,
    [property: JsonPropertyName("assets")] GitHubAsset[]? Assets);

internal sealed record GitHubAsset(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("browser_download_url")] string? Address);

[JsonSerializable(typeof(GitHubRelease[]))]
internal sealed partial class ReleaseJson : JsonSerializerContext;
