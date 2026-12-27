using System.Globalization;
using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;

namespace InstantMaree.App.Views;

/// <summary>
/// La position du port : une carte OpenStreetMap dans l'application, et Google Maps
/// d'un appui. La carte intégrée de Google exigerait une clé et un compte de
/// facturation ; ses adresses « api=1 », elles, sont prévues pour un usage sans clé.
/// </summary>
public partial class MapView : TabView
{
    private TidePort? _shown;

    public MapView(MainViewModel main)
        : base(main)
    {
        InitializeComponent();
        Map.UserAgent = $"InstantMaree/{AppInfo.Current.VersionString} (Android; +https://github.com/ben240374/InstantMaree)";
    }

    private string Position => string.Create(CultureInfo.InvariantCulture, $"{Main.Port.Latitude:F5},{Main.Port.Longitude:F5}");

    public override async void Reload()
    {
        var port = Main.Port;
        PortLabel.Text = port.Name;
        PositionLabel.Text = $"{Degrees(port.Latitude, 'N', 'S')}  {Degrees(port.Longitude, 'E', 'W')}";

        if (_shown == port)
        {
            return;
        }

        _shown = port;

        try
        {
            await using var stream = await FileSystem.OpenAppPackageFileAsync("carte.html");
            using var reader = new StreamReader(stream);
            var html = await reader.ReadToEndAsync();

            if (_shown == port)
            {
                Map.Source = new HtmlWebViewSource
                {
                    Html = html
                        .Replace("__LATITUDE__", port.Latitude.ToString(CultureInfo.InvariantCulture))
                        .Replace("__LONGITUDE__", port.Longitude.ToString(CultureInfo.InvariantCulture)),
                };
            }
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }

    /// <summary>Degrés et minutes décimales, comme sur une carte marine.</summary>
    private static string Degrees(double value, char positive, char negative)
    {
        var tenths = (int)Math.Round(Math.Abs(value) * 60_000);
        return string.Create(Localizer.Culture, $"{tenths / 60_000}° {tenths % 60_000 / 1000.0:00.000}' {(value < 0 ? negative : positive)}");
    }

    /// <summary>Un lien de la carte (mention OpenStreetMap) s'ouvre dans le navigateur.</summary>
    private async void OnNavigating(object? sender, WebNavigatingEventArgs e)
    {
        if (e.Url.StartsWith("https://", StringComparison.Ordinal))
        {
            e.Cancel = true;
            await OpenAsync(e.Url);
        }
    }

    private async void OnGoogle(object? sender, EventArgs e) =>
        await OpenAsync($"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(Position)}");

    private async void OnDirections(object? sender, EventArgs e) =>
        await OpenAsync($"https://www.google.com/maps/dir/?api=1&destination={Uri.EscapeDataString(Position)}");

    private static async Task OpenAsync(string address)
    {
        try
        {
            await Launcher.Default.OpenAsync(address);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }
}
