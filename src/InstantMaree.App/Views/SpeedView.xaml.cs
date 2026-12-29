using System.Globalization;
using System.Text;
using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;

namespace InstantMaree.App.Views;

/// <summary>
/// Vitesse sur le fond, trajet et position sur une carte avec balises. Le GPS ne
/// fonctionne que lorsque cet écran est visible ; rien ne compte écran éteint.
/// </summary>
public partial class SpeedView : TabView
{
    private const double WidestMeter = 440;

    /// <summary>Sans position depuis ce délai, la vitesse affichée ne vaut plus rien.</summary>
    private static readonly TimeSpan SignalLost = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(30);

    private readonly AppSettings _settings;
    private readonly SpeedTracker _tracker = AppSettings.ReadTracker();
    private readonly IDispatcherTimer _watch;
    private SpeedReading _reading;
    private DateTimeOffset _heardAt = DateTimeOffset.MinValue;
    private DateTimeOffset _savedAt = DateTimeOffset.UtcNow;
    private bool _visible;
    private bool _listening;
    private bool _starting;
    private bool _asked;
    private bool _pageAsked;
    private bool _pageReady;
    private bool? _night;

    public SpeedView(MainViewModel main, AppSettings settings)
        : base(main)
    {
        InitializeComponent();
        _settings = settings;
        _reading = Read();
        Map.UserAgent = MapPage.UserAgent;
        Gauge.Drawable = new SceneDrawable((width, height) => SpeedScene.Build(_reading, width, height));
        Geolocation.Default.LocationChanged += (_, e) => MainThread.BeginInvokeOnMainThread(() => OnLocation(e.Location));
        Geolocation.Default.ListeningFailed += (_, _) => MainThread.BeginInvokeOnMainThread(OnListeningFailed);

        _watch = Dispatcher.CreateTimer();
        _watch.Interval = TimeSpan.FromSeconds(2);
        _watch.Tick += (_, _) => OnWatch();
        SizeChanged += (_, _) => Dispatcher.Dispatch(Arrange);
    }

    /// <summary>Langue ou port changés : les textes sont relus ; la carte, elle, suit le GPS.</summary>
    public override void Reload()
    {
        Refresh();
        UpdateNight();
        _ = LoadPageAsync();
    }

    public override void MinutePassed() => UpdateNight();

    public override void Shown()
    {
        if (_visible)
        {
            return;
        }

        _visible = true;
        DeviceDisplay.Current.KeepScreenOn = true;
        _watch.Start();
        _ = StartAsync(ask: !_asked);
    }

    public override void Hidden()
    {
        if (!_visible)
        {
            return;
        }

        _visible = false;
        DeviceDisplay.Current.KeepScreenOn = false;
        _watch.Stop();
        Stop();
        AppSettings.SaveTracker(_tracker);
    }

    private async Task StartAsync(bool ask)
    {
        if (_listening || _starting)
        {
            return;
        }

        _starting = true;

        try
        {
            var allowed = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();

            if (allowed != PermissionStatus.Granted && ask)
            {
                _asked = true;
                allowed = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            }

            if (allowed != PermissionStatus.Granted)
            {
                Tell("NeedLocation", "Allow");
                return;
            }

            // L'écran a pu être quitté pendant la question d'Android.
            if (!_visible)
            {
                return;
            }

            _listening = await Geolocation.Default.StartListeningForegroundAsync(
                new GeolocationListeningRequest(GeolocationAccuracy.Best, TimeSpan.FromSeconds(1)));

            if (!_visible)
            {
                Stop();
            }
            else if (_listening)
            {
                Notice.IsVisible = false;
            }
            else
            {
                Tell("LocationOff", "Retry");
            }
        }
        catch (Exception exception)
        {
            // Localisation coupée dans les réglages, ou appareil sans GPS.
            System.Diagnostics.Debug.WriteLine(exception);
            Tell("LocationOff", "Retry");
        }
        finally
        {
            _starting = false;
        }
    }

    private void Stop()
    {
        if (_listening)
        {
            _listening = false;
            Geolocation.Default.StopListeningForeground();
        }

        _tracker.Interrupt();
        _heardAt = DateTimeOffset.MinValue;
        Refresh();
    }

    private void OnListeningFailed()
    {
        if (_visible)
        {
            Stop();
            Tell("LocationOff", "Retry");
        }
    }

    private void OnLocation(Location location)
    {
        // Une dernière position peut encore arriver après l'arrêt.
        if (!_listening)
        {
            return;
        }

        var change = _tracker.Add(new GpsFix(
            location.Timestamp, location.Latitude, location.Longitude, location.Accuracy, location.Speed, location.Course));
        _heardAt = DateTimeOffset.UtcNow;
        Refresh();
        UpdateNight();
        ShowPosition();

        switch (change)
        {
            case TrackChange.All:
                ShowTrack();
                break;

            case TrackChange.Point or TrackChange.Segment:
                var (latitude, longitude) = _tracker.Track[^1][^1];
                Run($"ajouter({Number(latitude)},{Number(longitude)},{(change == TrackChange.Segment ? "true" : "false")})");
                break;
        }

        if (_heardAt - _savedAt > SaveEvery)
        {
            _savedAt = _heardAt;
            AppSettings.SaveTracker(_tracker);
        }
    }

    private void OnWatch()
    {
        if (_heardAt != DateTimeOffset.MinValue && DateTimeOffset.UtcNow - _heardAt > SignalLost)
        {
            _tracker.Interrupt();
            _heardAt = DateTimeOffset.MinValue;
            Refresh();
        }
    }

    private void Refresh()
    {
        _reading = Read();
        Gauge.Invalidate();

        var known = _heardAt != DateTimeOffset.MinValue && _tracker.Last is not null;
        Status.Text = known && _tracker.Last!.Accuracy is { } accuracy
            ? $"GPS ± {Math.Ceiling(accuracy):F0} m"
            : known ? "GPS" : Localizer.Get("GpsSearching");
        Status.TextColor = Color.FromArgb(known && !(_tracker.Last!.Accuracy > SpeedTracker.UsableAccuracy) ? "#5FD3C8" : "#F7A824");

        var unit = Localizer.Get("Speed" + _settings.SpeedUnit);
        SemanticProperties.SetDescription(UnitButton, $"{Localizer.Get("SpeedUnit")}, {unit}");
        SemanticProperties.SetDescription(Gauge, string.Join(", ", new[]
        {
            _reading.Speed is { } speed ? $"{speed.ToString("F1", Localizer.Culture)} {unit}" : "–",
            _reading.Course,
            $"TRIP {_reading.Trip}",
            $"ODO {_reading.Odometer}",
            _reading.Maximum,
        }.Where(text => text.Length > 0)));
    }

    private SpeedReading Read()
    {
        var unit = _settings.SpeedUnit;
        var culture = Localizer.Culture;
        var maximum = SpeedUnits.Speed(_tracker.Maximum, unit);
        var speed = _tracker.Speed is { } value ? SpeedUnits.Speed(value, unit) : (double?)null;

        return new SpeedReading(
            speed,
            SpeedUnits.Scale(Math.Max(maximum, speed ?? 0), unit),
            Localizer.Get("Speed" + unit) + " ▾",
            _tracker.Course is { } course
                ? string.Format(culture, Localizer.Get("Heading"), Math.Round(course) % 360, Localizer.Compass(course))
                : "",
            Length(_tracker.Trip),
            Length(_tracker.Odometer),
            string.Format(culture, Localizer.Get("Maximum"), maximum.ToString("F1", culture)),
            culture);

        string Length(double meters)
        {
            var distance = SpeedUnits.Distance(meters, unit);
            return distance.ToString(distance < 99.95 ? "F1" : "N0", culture) + " " + Localizer.Get("Distance" + unit);
        }
    }

    private void Tell(string text, string button)
    {
        NoticeText.Text = Localizer.Get(text);
        NoticeButton.Text = Localizer.Get(button);
        Notice.IsVisible = true;
    }

    private async Task LoadPageAsync()
    {
        if (_pageAsked)
        {
            return;
        }

        _pageAsked = true;

        try
        {
            Map.Source = await MapPage.LoadAsync("vitesse.html", Main.Port);
        }
        catch (Exception exception)
        {
            // Sans carte, le compteur reste utilisable.
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }

    private void OnNavigated(object? sender, WebNavigatedEventArgs e)
    {
        _pageReady = true;
        _night = null;
        Arrange();
        UpdateNight();
        ShowTrack();
        ShowPosition();
    }

    /// <summary>Le compteur se pose en bas ; couché, à droite. La carte se centre sur ce qui reste visible.</summary>
    private void Arrange()
    {
        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        var wide = Width > Height;
        var width = Math.Min(Math.Min(Width, WidestMeter), wide ? Width * 0.5 : Width);
        var height = width * SpeedScene.Ratio;
        Meter.WidthRequest = width;
        Meter.HeightRequest = height;
        Meter.HorizontalOptions = wide ? LayoutOptions.End : LayoutOptions.Center;
        UnitButton.WidthRequest = width * 0.4;
        UnitButton.HeightRequest = height * 0.33;
        UnitButton.Margin = new Thickness(0, height * 0.24, 0, 0);
        Gauge.Invalidate();

        var x = wide ? (Width - width) / 2 / Width : 0.5;
        var y = wide ? 0.5 : (Height - height) / 2 / Height;
        Run($"disposer({Number(x)},{Number(y)},{Number(wide ? 0 : height)})");
    }

    /// <summary>Carte claire de jour, sombre dès le coucher du Soleil, là où l'on se trouve.</summary>
    private void UpdateNight()
    {
        if (!_pageReady)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var (latitude, longitude) = _tracker.Last is { } fix ? (fix.Latitude, fix.Longitude) : (Main.Port.Latitude, Main.Port.Longitude);
        var night = Sky.IsNight(now, latitude, longitude);

        if (night != _night)
        {
            _night = night;
            Run($"nuit({(night ? "true" : "false")})");
        }
    }

    private void ShowPosition()
    {
        if (_tracker.Last is { } fix)
        {
            Run($"placer({Number(fix.Latitude)},{Number(fix.Longitude)},{Number(fix.Accuracy ?? 0)},{(_tracker.Course is { } course ? Number(course) : "null")})");
        }
    }

    private void ShowTrack()
    {
        var script = new StringBuilder("tracer([");

        foreach (var points in _tracker.Track)
        {
            script.Append('[');

            foreach (var (latitude, longitude) in points)
            {
                script.Append('[').Append(Number(latitude)).Append(',').Append(Number(longitude)).Append("],");
            }

            script.Append("],");
        }

        Run(script.Append("])").ToString());
    }

    private async void Run(string script)
    {
        if (!_pageReady)
        {
            return;
        }

        try
        {
            await Map.EvaluateJavaScriptAsync(script);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }

    private static string Number(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    private void OnRecenter(object? sender, EventArgs e) => Run("recentrer()");

    private async void OnReset(object? sender, EventArgs e)
    {
        if (Window?.Page is { } page && await page.DisplayAlertAsync(
            Localizer.Get("ResetTrip"), Localizer.Get("ResetTripText"), Localizer.Get("Reset"), Localizer.Get("Cancel")))
        {
            _tracker.ResetTrip();
            AppSettings.SaveTracker(_tracker);
            Refresh();
            ShowTrack();
        }
    }

    private void OnUnit(object? sender, TappedEventArgs e)
    {
        _settings.SpeedUnit = (SpeedUnit)(((int)_settings.SpeedUnit + 1) % Enum.GetValues<SpeedUnit>().Length);
        Refresh();
    }

    private async void OnNotice(object? sender, EventArgs e)
    {
        Notice.IsVisible = false;
        await StartAsync(ask: true);

        // Après deux refus, Android ne pose plus la question : il reste les réglages.
        if (Notice.IsVisible && await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>() != PermissionStatus.Granted
            && !Permissions.ShouldShowRationale<Permissions.LocationWhenInUse>())
        {
            AppInfo.Current.ShowSettingsUI();
        }
    }

    /// <summary>Les mentions de la carte s'ouvrent dans le navigateur.</summary>
    private async void OnNavigating(object? sender, WebNavigatingEventArgs e)
    {
        if (!e.Url.StartsWith("https://", StringComparison.Ordinal))
        {
            return;
        }

        e.Cancel = true;

        try
        {
            await Launcher.Default.OpenAsync(e.Url);
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }
}
