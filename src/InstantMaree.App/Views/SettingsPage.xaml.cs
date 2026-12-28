using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;

namespace InstantMaree.App.Views;

public partial class SettingsPage : ContentPage
{
    private const string RepositoryUrl = "https://github.com/ben240374/InstantMaree";
    private const string DonationUrl = "https://ko-fi.com/bnoitdev";
    private const string KeyUrl = "https://api-maree.fr/register";
    private const string Mail = "bno.it.dev@gmail.com";

    private readonly TideRepository _tides;
    private readonly MainViewModel _main;
    private readonly AppSettings _settings;
    private bool _fillingUnits;

    public SettingsPage(TideRepository tides, MainViewModel main, AppSettings settings)
    {
        InitializeComponent();
        _tides = tides;
        _main = main;
        _settings = settings;

        Languages.ItemsSource = Localizer.Languages.Select(language => language.Name).ToList();
        Languages.SelectedIndex = Localizer.Languages.ToList().IndexOf(Localizer.Current);
        ShowUnits();
        ShowVersion();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (string.IsNullOrEmpty(ApiKey.Text))
        {
            ApiKey.Text = await AppSettings.ReadApiKeyAsync() ?? "";
        }
    }

    private void ShowVersion() => AppVersion.Text = $"{Localizer.Get("Version")} {AppInfo.Current.VersionString}";

    /// <summary>Les noms des unités suivent la langue : la liste est refaite, sans toucher au choix.</summary>
    private void ShowUnits()
    {
        _fillingUnits = true;
        Units.ItemsSource = Enum.GetValues<WindUnit>().Select(Localizer.UnitName).ToList();
        Units.SelectedIndex = (int)_settings.WindUnit;
        _fillingUnits = false;
    }

    private void OnUnit(object? sender, EventArgs e)
    {
        if (!_fillingUnits && Units.SelectedIndex >= 0)
        {
            _settings.WindUnit = (WindUnit)Units.SelectedIndex;
        }
    }

    private void OnLanguage(object? sender, EventArgs e)
    {
        if (Languages.SelectedIndex >= 0)
        {
            Localizer.Select(Localizer.Languages[Languages.SelectedIndex]);
            KeyStatus.IsVisible = false;
            ShowUnits();
            ShowVersion();
        }
    }

    /// <summary>Enregistre la clé, puis demande de vraies marées pour la vérifier.</summary>
    private async void OnSaveKey(object? sender, EventArgs e)
    {
        if (!SaveKey.IsEnabled)
        {
            return;
        }

        SaveKey.IsEnabled = false;

        try
        {
            await AppSettings.SaveApiKeyAsync(ApiKey.Text);

            if (string.IsNullOrWhiteSpace(ApiKey.Text))
            {
                Report("KeyRemoved", ok: true);
                return;
            }

            Report("KeyTesting", ok: true);
            var port = _main.Port.Country == TideCountry.France ? _main.Port : PortCatalog.Find("fr:saint-malo")!;
            var data = await _tides.GetAsync(port, forceRefresh: true);
            Report(data.Error == TideError.None ? "KeyOk" : "Err" + data.Error, ok: data.Error == TideError.None);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            Report("ErrService", ok: false);
        }
        finally
        {
            SaveKey.IsEnabled = true;
        }
    }

    private void Report(string key, bool ok)
    {
        KeyStatus.Text = Localizer.Get(key);
        KeyStatus.TextColor = Color.FromArgb(ok ? "#5FD3C8" : "#F7A824");
        KeyStatus.IsVisible = true;
    }

    private async void OnGetKey(object? sender, EventArgs e) => await OpenAsync(KeyUrl);

    private async void OnSupport(object? sender, EventArgs e) => await OpenAsync(DonationUrl);

    private async void OnSourceCode(object? sender, EventArgs e) => await OpenAsync(RepositoryUrl);

    private async void OnMail(object? sender, TappedEventArgs e) => await OpenAsync("mailto:" + Mail);

    private static async Task OpenAsync(string address)
    {
        try
        {
            await Launcher.Default.OpenAsync(address);
        }
        catch (Exception exception)
        {
            // Aucun navigateur ou aucune messagerie sur l'appareil.
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }
}
