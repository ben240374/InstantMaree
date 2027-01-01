using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;

namespace InstantMaree.App.Views;

public sealed record WeatherRow(
    string Hour, string Icon, string Sky, string Temperature, string Rain, string Wind, double WindRotation, string Waves, string Swell);

/// <summary>Les heures d'une journée, sous leur date.</summary>
public sealed class WeatherDay(string name, string wavesCaption, IEnumerable<WeatherRow> rows) : List<WeatherRow>(rows)
{
    public string Name { get; } = name;

    public string WavesCaption { get; } = wavesCaption;
}

/// <summary>Le temps, le vent et les vagues au port, heure par heure sur trois jours.</summary>
public partial class WeatherView : TabView
{
    private const string SourceUrl = "https://open-meteo.com/";

    /// <summary>En dessous, le modèle range tout dans la mer du vent : parler de houle n'aurait pas de sens.</summary>
    private const double LeastSwell = 0.1;

    private DateTimeOffset _shownHour;

    public WeatherView(MainViewModel main)
        : base(main)
    {
        InitializeComponent();
        Chart.Drawable = new SceneDrawable((width, _) =>
            ForecastScene.Build(Main.Weather, DateTimeOffset.UtcNow, width, Main.Port.TimeZone, Localizer.Get("NowShort")));
        Chart.SizeChanged += (_, _) => Dispatcher.Dispatch(ShowChart);
    }

    public override void Reload()
    {
        var now = DateTimeOffset.UtcNow;
        var port = Main.Port;
        var weather = Main.Weather;
        var current = weather?.At(now);
        var unit = Main.WindUnit;

        PortLabel.Text = port.Name;
        UpdatedLabel.Text = current is null ? "" : string.Format(Localizer.Culture, Localizer.Get("Updated"), Received(weather!.FetchedAt));
        NowCard.IsVisible = Hours.IsVisible = current is not null;
        Empty.IsVisible = weather is not null && current is null;
        _shownHour = current?.Time ?? default;

        if (current is null)
        {
            Hours.ItemsSource = null;
            return;
        }

        ShowNow(current, unit);
        ShowChart();

        // Dans une rivière ou un estuaire, le modèle ne connaît pas les vagues : la colonne reste vide.
        var hours = weather!.Upcoming(now).ToList();
        var wavesCaption = hours.Any(hour => hour.Sea is not null) ? Localizer.Get("WavesSwell") : "";

        Hours.ItemsSource = hours
            .GroupBy(hour => port.LocalDate(hour.Time))
            .Select(day => new WeatherDay(Localizer.LongDate(day.Key), wavesCaption, day.Select(hour => new WeatherRow(
                DialScene.LocalHour(hour.Time, port.TimeZone),
                Icon(hour),
                Localizer.SkyName(hour.State),
                Degrees(hour.Temperature),
                hour.RainChance is { } rain ? $"{rain:F0} %" : "",
                Pair(Winds.Convert(hour.Wind, unit), Winds.Convert(hour.Gust, unit)),
                hour.WindDirection + 180,
                hour.Sea is { } sea ? Meters(sea) : "",
                Swell(hour) is { } swell ? $"({swell})" : ""))))
            .ToList();
    }

    public override void MinutePassed()
    {
        // Rien ne change avant l'heure suivante ; refaire la liste perdrait la position de lecture.
        if (_shownHour != (Main.Weather?.At(DateTimeOffset.UtcNow)?.Time ?? default))
        {
            Reload();
        }
    }

    /// <summary>La courbe est dessinée ; les dessins du ciel, des images, sont posés par-dessus.</summary>
    private void ShowChart()
    {
        ChartIcons.Clear();
        Chart.Invalidate();

        if (Main.Weather is not { } weather || Chart.Width <= 0)
        {
            return;
        }

        var icons = ForecastScene.Icons(weather, DateTimeOffset.UtcNow, Chart.Width);
        const double size = ForecastScene.IconSize;

        foreach (var icon in icons)
        {
            var image = new Image { Source = Icon(icon.Hour), Opacity = icon.IsPast ? 0.45 : 1 };
            AbsoluteLayout.SetLayoutBounds(image, new Rect(icon.X - size / 2, icon.Y - size / 2, size, size));
            ChartIcons.Add(image);
        }

        SemanticProperties.SetDescription(Chart, Localizer.Get("TemperatureChart") + " : " + string.Join(", ", icons.Select(icon =>
            $"{DialScene.LocalHour(icon.Hour.Time, Main.Port.TimeZone)} {Degrees(icon.Hour.Temperature)}")));
    }

    private void ShowNow(WeatherHour hour, WindUnit unit)
    {
        var symbol = Localizer.UnitSymbol(unit);
        NowIcon.Source = Icon(hour);
        NowTemperature.Text = Degrees(hour.Temperature);
        NowSky.Text = Localizer.SkyName(hour.State);
        NowWind.Text = $"{Winds.Convert(hour.Wind, unit)} {symbol} {Localizer.Compass(hour.WindDirection)}";
        NowGust.Text = $"{Winds.Convert(hour.Gust, unit)} {symbol}";
        NowWaves.Text = hour.Sea is { } sea ? Meters(sea) : "";
        NowSwell.Text = Swell(hour) ?? "";
        WavesCaption.IsVisible = NowWaves.IsVisible = NowWaves.Text.Length > 0;
        SwellCaption.IsVisible = NowSwell.IsVisible = NowSwell.Text.Length > 0;
    }

    private static string Icon(WeatherHour hour) => "sky_" + (hour.State switch
    {
        SkyState.Clear => hour.IsDay ? "clear_day" : "clear_night",
        SkyState.PartlyCloudy => hour.IsDay ? "partly_day" : "partly_night",
        SkyState.Showers => hour.IsDay ? "showers_day" : "showers_night",
        SkyState.Fog => "fog",
        SkyState.Drizzle => "drizzle",
        SkyState.Rain => "rain",
        SkyState.Snow => "snow",
        SkyState.Thunderstorm => "thunderstorm",
        _ => "cloudy",
    }) + ".png";

    private static string? Swell(WeatherHour hour) => hour.Swell is >= LeastSwell and { } swell
        ? Meters(swell) + (hour.SwellPeriod is { } period ? $" · {period:F0} s" : "")
        : null;

    /// <summary>Trois chiffres, en tempête : sans espaces, pour tenir dans la colonne.</summary>
    private static string Pair(int wind, int gust) => gust < 100 ? $"{wind} / {gust}" : $"{wind}/{gust}";

    private static string Meters(double value) => value.ToString("F1", Localizer.Culture) + " m";

    /// <summary>L'ajout de zéro évite « -0° ».</summary>
    private static string Degrees(double value) => $"{Math.Round(value) + 0.0:F0}°";

    private string Received(DateTimeOffset time)
    {
        var zone = Main.Port.TimeZone;
        var hour = DialScene.LocalHour(time, zone);
        return Main.Port.LocalDate(time) == Main.Today
            ? hour
            : TimeZoneInfo.ConvertTime(time, zone).ToString("d MMM", Localizer.Culture) + " " + hour;
    }

    private async void OnSource(object? sender, TappedEventArgs e)
    {
        try
        {
            await Launcher.Default.OpenAsync(SourceUrl);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }
}
