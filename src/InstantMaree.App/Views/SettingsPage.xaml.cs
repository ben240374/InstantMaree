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
    private readonly UpdateChecker _updates;
    private bool _fillingUnits;
    private bool _fillingLimit;

    public SettingsPage(TideRepository tides, MainViewModel main, AppSettings settings, UpdateChecker updates)
    {
        InitializeComponent();
        _tides = tides;
        _main = main;
        _settings = settings;
        _updates = updates;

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
        SpeedUnits.ItemsSource = Enum.GetValues<SpeedUnit>().Select(Localizer.UnitName).ToList();
        SpeedUnits.SelectedIndex = (int)_settings.SpeedUnit;
        ShowDialLimits();
        SpeedMaps.ItemsSource = new List<string> { Localizer.Get("MapSea"), Localizer.Get("MapLand") };
        SpeedMaps.SelectedIndex = _settings.Seamarks ? 0 : 1;
        MapTops.ItemsSource = new List<string> { Localizer.Get("TopNorth"), Localizer.Get("TopHeading") };
        MapTops.SelectedIndex = _settings.HeadingUp ? 1 : 0;
        HeightMethods.ItemsSource = Enum.GetValues<HeightMethod>().Select(method => Localizer.Get("Method" + method)).ToList();
        HeightMethods.SelectedIndex = (int)_settings.HeightMethod;
        ShowMethodNote();
        _fillingUnits = false;
    }

    private void OnUnit(object? sender, EventArgs e)
    {
        if (!_fillingUnits && Units.SelectedIndex >= 0)
        {
            _settings.WindUnit = (WindUnit)Units.SelectedIndex;
        }
    }

    private void OnSpeedUnit(object? sender, EventArgs e)
    {
        if (!_fillingUnits && SpeedUnits.SelectedIndex >= 0)
        {
            _settings.SpeedUnit = (SpeedUnit)SpeedUnits.SelectedIndex;
            _fillingUnits = true;
            ShowDialLimits();
            _fillingUnits = false;
        }
    }

    /// <summary>« Jamais », puis des vitesses dans l'unité choisie.</summary>
    private void ShowDialLimits()
    {
        var unit = _settings.SpeedUnit;
        DialLimits.ItemsSource = Enumerable.Range(0, SpeedDial.Levels)
            .Select(level => SpeedDial.Limit(unit, level) is { } limit ? $"{limit} {Localizer.UnitName(unit).ToLower(Localizer.Culture)}" : Localizer.Get("Never"))
            .ToList();
        DialLimits.SelectedIndex = _settings.DialLevel;
        ShowLimit();
    }

    /// <summary>L'ascenseur s'arrête à la fin du cadran agrandi, seul à montrer la limite ; sans lui, il est grisé.</summary>
    private void ShowLimit()
    {
        var (unit, level) = (_settings.SpeedUnit, _settings.DialLevel);
        var highest = SpeedDial.Limit(unit, level);
        var limit = SpeedDial.SpeedLimit(_settings.SpeedLimit, unit, level);

        _fillingLimit = true;
        LimitSlider.Maximum = highest ?? Math.Max(limit, 1);
        LimitSlider.Value = limit;
        _fillingLimit = false;

        LimitPanel.IsEnabled = highest is not null;
        LimitPanel.Opacity = highest is not null ? 1 : 0.4;
        WriteLimit(limit);
    }

    private void WriteLimit(int limit)
    {
        LimitValue.Text = limit == 0
            ? Localizer.Get("SpeedLimitNone")
            : $"{limit} {Localizer.UnitName(_settings.SpeedUnit).ToLower(Localizer.Culture)}";
        SemanticProperties.SetDescription(LimitSlider, $"{Localizer.Get("SpeedLimit")}, {LimitValue.Text}");
    }

    private void SaveLimit(int limit)
    {
        var (unit, level) = (_settings.SpeedUnit, _settings.DialLevel);

        // Une valeur inchangée garde sa précision : 6 km/h, lus 3 nœuds, restent 6 km/h.
        if (limit != SpeedDial.SpeedLimit(_settings.SpeedLimit, unit, level))
        {
            _settings.SpeedLimit = SpeedDial.ToKilometersPerHour(limit, unit);
        }
    }

    private void OnLimit(object? sender, ValueChangedEventArgs e)
    {
        if (!_fillingLimit)
        {
            var limit = (int)Math.Round(e.NewValue);
            SaveLimit(limit);
            WriteLimit(limit);
        }
    }

    /// <summary>Le curseur lâché se pose sur la valeur entière affichée.</summary>
    private void OnLimitDragged(object? sender, EventArgs e) => ShowLimit();

    private void OnLimitLess(object? sender, EventArgs e) => StepLimit(-1);

    private void OnLimitMore(object? sender, EventArgs e) => StepLimit(1);

    private void StepLimit(int step)
    {
        var (unit, level) = (_settings.SpeedUnit, _settings.DialLevel);

        if (SpeedDial.Limit(unit, level) is { } highest)
        {
            SaveLimit(Math.Clamp(SpeedDial.SpeedLimit(_settings.SpeedLimit, unit, level) + step, 0, highest));
            ShowLimit();
        }
    }

    private void OnDialLimit(object? sender, EventArgs e)
    {
        if (!_fillingUnits && DialLimits.SelectedIndex >= 0)
        {
            _settings.DialLevel = DialLimits.SelectedIndex;

            // Un cadran plus petit ramène la limite à sa fin, pour de bon.
            if (SpeedDial.Limit(_settings.SpeedUnit, _settings.DialLevel) is { } highest
                && SpeedDial.SpeedLimit(_settings.SpeedLimit, _settings.SpeedUnit, 0) > highest)
            {
                _settings.SpeedLimit = SpeedDial.ToKilometersPerHour(highest, _settings.SpeedUnit);
            }

            ShowLimit();
        }
    }

    private void OnHeightMethod(object? sender, EventArgs e)
    {
        if (!_fillingUnits && HeightMethods.SelectedIndex >= 0)
        {
            _settings.HeightMethod = (HeightMethod)HeightMethods.SelectedIndex;
            ShowMethodNote();
        }
    }

    private void ShowMethodNote() => MethodNote.Text = Localizer.Get("Method" + _settings.HeightMethod + "Note");

    private void OnMapTop(object? sender, EventArgs e)
    {
        if (!_fillingUnits && MapTops.SelectedIndex >= 0)
        {
            _settings.HeadingUp = MapTops.SelectedIndex == 1;
        }
    }

    private void OnSpeedMap(object? sender, EventArgs e)
    {
        if (!_fillingUnits && SpeedMaps.SelectedIndex >= 0)
        {
            _settings.Seamarks = SpeedMaps.SelectedIndex == 0;
        }
    }

    private async void OnUpdate(object? sender, EventArgs e)
    {
        UpdateButton.IsEnabled = false;
        DownloadButton.IsVisible = false;
        UpdateStatus.IsVisible = true;
        UpdateStatus.Text = Localizer.Get("UpdateChecking");
        Reveal(UpdateStatus);

        try
        {
            var release = await _updates.CheckNowAsync();
            UpdateStatus.Text = release is null
                ? string.Format(Localizer.Culture, Localizer.Get("UpdateNone"), AppInfo.Current.VersionString)
                : string.Format(Localizer.Culture, Localizer.Get("UpdateTitle"), release.Version) + ". "
                    + Localizer.Get(release.IsTrial ? "UpdateTrial" : "UpdateText");
            DownloadButton.IsVisible = release is not null;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            UpdateStatus.Text = Localizer.Get("UpdateFailed");
        }
        finally
        {
            UpdateButton.IsEnabled = true;

            Reveal(DownloadButton.IsVisible ? DownloadButton : UpdateStatus);
        }
    }

    private async void OnDownload(object? sender, EventArgs e) => await _updates.DownloadAsync();

    private void OnLanguage(object? sender, EventArgs e)
    {
        if (Languages.SelectedIndex >= 0)
        {
            Localizer.Select(Localizer.Languages[Languages.SelectedIndex]);
            KeyStatus.IsVisible = UpdateStatus.IsVisible = DownloadButton.IsVisible = false;
            ShowUnits();
            ShowVersion();
        }
    }

    /// <summary>
    /// Un résultat apparaît sous son bouton, souvent plus bas que l'écran : la page y défile,
    /// après un court délai pour que sa place soit connue.
    /// </summary>
    private void Reveal(View result) =>
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(150), () => _ = Scroll.ScrollToAsync(result, ScrollToPosition.MakeVisible, true));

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
        Reveal(KeyStatus);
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
