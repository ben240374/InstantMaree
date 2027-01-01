using InstantMaree.Core;

namespace InstantMaree.App.Services;

/// <summary>Choix de l'utilisateur, gardés sur l'appareil.</summary>
public sealed class AppSettings
{
    private const string PortKey = "port";
    private const string FavoritesKey = "favorites";
    private const string WindUnitKey = "wind_unit";
    private const string HeightMethodKey = "height_method";
    private const string SpeedUnitKey = "speed_unit";
    private const string DialLevelKey = "speed_dial_level";
    private const string SpeedLimitKey = "speed_limit";
    private const string HeadingUpKey = "speed_heading_up";
    private const string SeamarksKey = "speed_seamarks";
    private const string TripKey = "speed_trip";
    private const string OdometerKey = "speed_odometer";
    private const string MaximumKey = "speed_maximum";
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

    public SpeedUnit SpeedUnit
    {
        get => Enum.TryParse<SpeedUnit>(Preferences.Default.Get(SpeedUnitKey, ""), out var unit) && Enum.IsDefined(unit) ? unit : SpeedUnit.Knots;
        set => Preferences.Default.Set(SpeedUnitKey, value.ToString());
    }

    /// <summary>Calcul de la hauteur sur l'horloge.</summary>
    public HeightMethod HeightMethod
    {
        get => Enum.TryParse<HeightMethod>(Preferences.Default.Get(HeightMethodKey, ""), out var method) && Enum.IsDefined(method) ? method : HeightMethod.Twelfths;
        set => Preferences.Default.Set(HeightMethodKey, value.ToString());
    }

    /// <summary>Cran sous lequel le compteur s'agrandit ; voir <see cref="SpeedDial.Limit"/>.</summary>
    public int DialLevel
    {
        get => Math.Clamp(Preferences.Default.Get(DialLevelKey, 1), 0, SpeedDial.Levels - 1);
        set => Preferences.Default.Set(DialLevelKey, value);
    }

    /// <summary>Vitesse limite marquée sur le cadran agrandi, en km/h quelle que soit l'unité affichée ; zéro pour aucune.</summary>
    public double SpeedLimit
    {
        get => Math.Max(0, Preferences.Default.Get(SpeedLimitKey, SpeedDial.UsualLimit));
        set => Preferences.Default.Set(SpeedLimitKey, value);
    }

    /// <summary>Carte du compteur : marine, avec balises et bouées, ou terrestre.</summary>
    public bool Seamarks
    {
        get => Preferences.Default.Get(SeamarksKey, true);
        set => Preferences.Default.Set(SeamarksKey, value);
    }

    /// <summary>En haut de la carte du compteur : la direction (cap en marche, boussole à l'arrêt), ou sinon le nord.</summary>
    public bool HeadingUp
    {
        get => Preferences.Default.Get(HeadingUpKey, true);
        set => Preferences.Default.Set(HeadingUpKey, value);
    }

    /// <summary>Le compteur reprend là où il en était.</summary>
    public static SpeedTracker ReadTracker() => new(
        Preferences.Default.Get(TripKey, 0.0),
        Preferences.Default.Get(OdometerKey, 0.0),
        Preferences.Default.Get(MaximumKey, 0.0));

    public static void SaveTracker(SpeedTracker tracker)
    {
        Preferences.Default.Set(TripKey, tracker.Trip);
        Preferences.Default.Set(OdometerKey, tracker.Odometer);
        Preferences.Default.Set(MaximumKey, tracker.Maximum);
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
