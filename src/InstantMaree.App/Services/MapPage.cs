using System.Globalization;
using InstantMaree.Core;

namespace InstantMaree.App.Services;

/// <summary>Une page de carte : Leaflet, commun à toutes, puis le script propre à la page.</summary>
public static class MapPage
{
    /// <summary>openstreetmap.org demande aux applications de se nommer.</summary>
    public static string UserAgent { get; } =
        $"InstantMaree/{AppInfo.Current.VersionString} (Android; +https://github.com/ben240374/InstantMaree)";

    public static async Task<HtmlWebViewSource> LoadAsync(string page, TidePort port)
    {
        var html = await ReadAsync("leaflet.html") + await ReadAsync(page);

        return new HtmlWebViewSource
        {
            Html = html
                .Replace("__LATITUDE__", port.Latitude.ToString(CultureInfo.InvariantCulture))
                .Replace("__LONGITUDE__", port.Longitude.ToString(CultureInfo.InvariantCulture)),
        };
    }

    private static async Task<string> ReadAsync(string name)
    {
        await using var stream = await FileSystem.OpenAppPackageFileAsync(name);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }
}
