using InstantMaree.Core;

namespace InstantMaree.App.Services;

/// <summary>Choix de l'utilisateur, gardés sur l'appareil.</summary>
public sealed class AppSettings
{
    private const string PortKey = "port";
    private const string FavoritesKey = "favorites";
    private const string WindUnitKey = "wind_unit";
    private const string ApiKeyKey = "api_maree_key";

    public TidePort Port
    {
        get => PortCatalog.Find(Preferences.Default.Get(PortKey, PortCatalog.DefaultPortId)) ?? PortCatalog.Default;
        set => Preferences.Default.Set(PortKey, value.Id);
    }

    public WindUnit WindUnit
    {
        get => Enum.TryParse<WindUnit>(Preferences.Default.Get(WindUnitKey, ""), out var unit) && Enum.IsDefined(unit) ? unit : WindUnit.Knots;
        set => Preferences.Default.Set(WindUnitKey, value.ToString());
    }

    public IReadOnlyList<TidePort> Favorites =>
        [.. FavoriteIds().Select(PortCatalog.Find).OfType<TidePort>()];

    public bool IsFavorite(TidePort port) => FavoriteIds().Contains(port.Id);

    public void ToggleFavorite(TidePort port)
    {
        var ids = FavoriteIds();

        if (!ids.Remove(port.Id))
        {
            ids.Add(port.Id);
        }

        Preferences.Default.Set(FavoritesKey, string.Join('|', ids));
    }

    /// <summary>La clé est chiffrée par le coffre d'Android ; illisible, elle est considérée comme absente.</summary>
    public static async Task<string?> ReadApiKeyAsync()
    {
        try
        {
            return await SecureStorage.Default.GetAsync(ApiKeyKey).ConfigureAwait(false);
        }
        catch (Exception)
        {
            SecureStorage.Default.Remove(ApiKeyKey);
            return null;
        }
    }

    public static async Task SaveApiKeyAsync(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            SecureStorage.Default.Remove(ApiKeyKey);
        }
        else
        {
            await SecureStorage.Default.SetAsync(ApiKeyKey, key.Trim());
        }
    }

    private static List<string> FavoriteIds() =>
        [.. Preferences.Default.Get(FavoritesKey, PortCatalog.DefaultPortId).Split('|', StringSplitOptions.RemoveEmptyEntries)];
}
