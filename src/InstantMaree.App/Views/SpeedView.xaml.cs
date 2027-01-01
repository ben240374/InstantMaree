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
    private const double WidestRose = 170;

    /// <summary>Hauteur prise en haut par l'encart du GPS.</summary>
    private const double NoticeHeight = 88;

    private const string SlideName = "Slide";

    /// <summary>Adresse par laquelle la page annonce qu'elle suit la position (1) ou non (0).</summary>
    private const string FollowScheme = "suivi:";

    /// <summary>Sans position depuis ce délai, la vitesse affichée ne vaut plus rien.</summary>
    private static readonly TimeSpan SignalLost = TimeSpan.FromSeconds(10);

    /// <summary>Le cap écrit sur le compteur ne change pas à chaque mesure de la boussole.</summary>
    private static readonly TimeSpan WriteEvery = TimeSpan.FromSeconds(0.5);

    private static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(30);

    private readonly AppSettings _settings;
    private readonly SpeedTracker _tracker = AppSettings.ReadTracker();
    private readonly GpsReceiver _gps = new();
    private readonly CompassReceiver _compass = new();
    private readonly MotionReceiver _motion = new();
    private readonly IDispatcherTimer _watch;
    private readonly SpeedDial _dial = new();
    private readonly HeadingFilter _heading = new();
    private SpeedReading _reading;
    private int _scale;
    private DateTimeOffset _heardAt = DateTimeOffset.MinValue;
    private DateTimeOffset _savedAt = DateTimeOffset.UtcNow;
    private DateTimeOffset _writtenAt = DateTimeOffset.MinValue;
    private bool _turning;
    private bool _visible;
    private bool _listening;
    private bool _starting;
    private bool _asked;
    private bool _following = true;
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
        _gps.Received += OnFix;
        _gps.Lost += OnGpsLost;
        _compass.Turned += OnCompass;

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
        ShowSeamarks();
        ShowOrientation();
        ShowFollowing();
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
        _compass.Locate(_tracker.Last?.Latitude ?? Main.Port.Latitude, _tracker.Last?.Longitude ?? Main.Port.Longitude);
        _turning = false;
        _compass.Start();
        _motion.Start();

        // Une carte déplacée puis quittée suit de nouveau au retour.
        Run("reprendre()");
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
        _compass.Stop();
        _motion.Stop();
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

            _listening = _gps.Start();

            if (_listening)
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
            _gps.Stop();
        }

        Interrupt();
    }

    private void Interrupt()
    {
        _tracker.Interrupt();
        _heading.Rest();
        _heardAt = DateTimeOffset.MinValue;
        Refresh();
    }

    /// <summary>À l'arrêt, la carte et la rose suivent la boussole de l'appareil.</summary>
    private async void OnCompass(double degrees)
    {
        // Tant que la page n'a pas fini de tourner, la mesure suivante attend.
        if (!_visible || _turning || !_heading.AddCompass(degrees))
        {
            return;
        }

        _turning = true;
        await ShowHeadingAsync(quick: true);
        _turning = false;

        if (DateTimeOffset.UtcNow - _writtenAt > WriteEvery)
        {
            _writtenAt = DateTimeOffset.UtcNow;
            Refresh();
        }
    }

    private void OnGpsLost()
    {
        if (_visible)
        {
            Stop();
            Tell("LocationOff", "Retry");
        }
    }

    private void OnFix(GpsFix fix)
    {
        // Une dernière position peut encore arriver après l'arrêt.
        if (!_listening)
        {
            return;
        }

        var change = _tracker.Add(fix with { IsDoubtful = fix.IsDoubtful || _motion.IsStill });
        _heardAt = DateTimeOffset.UtcNow;
        var turned = _heading.Add(_tracker.Course, _tracker.Speed);
        Refresh();
        UpdateNight();

        if (turned)
        {
            _ = ShowHeadingAsync(quick: false);
        }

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
            Interrupt();
        }
    }

    private void Refresh()
    {
        var filled = Filled(_reading);
        _reading = Read();
        ShowGauge(filled);

        var known = _heardAt != DateTimeOffset.MinValue && _tracker.Last is not null;
        Status.Text = known && _tracker.Last!.Accuracy is { } accuracy
            ? $"GPS ± {Math.Ceiling(accuracy):F0} m"
            : known ? "GPS" : Localizer.Get("GpsSearching");
        Status.TextColor = Color.FromArgb(known && !(_tracker.Last!.Accuracy > SpeedTracker.UsableAccuracy) ? "#5FD3C8" : "#F7A824");

        Place.IsVisible = known;
        Place.Text = known ? Coordinates.Format(_tracker.Last!.Latitude, _tracker.Last.Longitude, Localizer.Culture) : "";

        var unit = Localizer.Get("Speed" + _settings.SpeedUnit);
        SemanticProperties.SetDescription(UnitButton, $"{Localizer.Get("SpeedUnit")}, {unit}");
        SemanticProperties.SetDescription(Gauge, string.Join(", ", new[]
        {
            _reading.Speed is { } speed ? $"{speed.ToString("F1", Localizer.Culture)} {unit}" : "–",
            _reading.Course,
            $"TRIP {_reading.Trip}",
            $"ODO {_reading.Odometer}",
            _reading.Maximum,
            $"0-{_reading.Scale}",
        }.Where(text => text.Length > 0)));
    }

    /// <summary>Quand l'échelle change, l'arc glisse vers sa nouvelle place au lieu de sauter.</summary>
    private void ShowGauge(double from)
    {
        var changed = _scale != 0 && _scale != _reading.Scale;
        _scale = _reading.Scale;

        if (changed && _visible)
        {
            var to = Filled(_reading);
            this.AbortAnimation(SlideName);
            _reading = _reading with { Fill = from };
            new Animation(
                fill =>
                {
                    _reading = _reading with { Fill = fill };
                    Gauge.Invalidate();
                },
                from, to, Easing.CubicOut).Commit(this, SlideName, length: 500, finished: (_, _) =>
                {
                    _reading = _reading with { Fill = null };
                    Gauge.Invalidate();
                });
        }

        Gauge.Invalidate();
    }

    private static double Filled(SpeedReading reading) =>
        reading.Fill ?? Math.Clamp((reading.Speed ?? 0) / reading.Scale, 0, 1);

    /// <summary>En marche, le cap du GPS ; à l'arrêt, la direction de la boussole.</summary>
    private double? Direction => _heading.IsMoving ? _tracker.Course : _heading.Heading;

    private SpeedReading Read()
    {
        var unit = _settings.SpeedUnit;
        var culture = Localizer.Culture;
        var maximum = SpeedUnits.Speed(_tracker.Maximum, unit);
        var speed = _tracker.Speed is { } value ? SpeedUnits.Speed(value, unit) : (double?)null;

        var scale = _dial.Scale(speed, unit, _settings.DialLevel);
        var limit = SpeedDial.SpeedLimit(_settings.SpeedLimit, unit, _settings.DialLevel);

        return new SpeedReading(
            speed,
            scale,
            Localizer.Get("Speed" + unit) + " ▾",
            Direction is { } course
                ? string.Format(culture, Localizer.Get("Heading"), Math.Round(course) % 360, Localizer.Compass(course))
                : "",
            Length(_tracker.Trip),
            Length(_tracker.Odometer),
            string.Format(culture, Localizer.Get("Maximum"), maximum.ToString("F1", culture)),
            culture,
            _dial.IsEnlarged && limit > 0 ? limit : null);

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
        ShowSeamarks();
        Arrange();
        ShowOrientation();
        _ = ShowHeadingAsync(quick: true);
        UpdateNight();
        ShowTrack();
        ShowPosition();
    }

    /// <summary>Le compteur se pose en bas ; couché, à droite. La carte et sa rose se centrent sur ce qui reste visible.</summary>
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

        // La rose des vents tient entre l'encart du GPS et le compteur, avec la direction au-dessus d'elle.
        double x, y, radius;

        if (wide)
        {
            var free = Width - width;
            radius = Math.Min(Height / 2 - 48, WidestRose);
            x = free < 600 ? free - radius - 20 : free / 2;
            y = Height / 2 + 16;
        }
        else
        {
            var (top, bottom) = (NoticeHeight + 48, Height - height - 14);
            radius = Math.Min(Math.Min(Width * 0.38, WidestRose), (bottom - top) / 2);
            x = Width / 2;
            y = (top + bottom) / 2;
        }

        Run($"disposer({Number(x)},{Number(y)},{Number(Math.Max(radius, 40))},{Number(wide ? 0 : height)})");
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

    /// <summary>Carte marine ou terrestre, selon les réglages.</summary>
    private void ShowSeamarks() => Run($"marine({(_settings.Seamarks ? "true" : "false")})");

    /// <summary>Points cardinaux dans la langue choisie, et ce qui doit se trouver en haut.</summary>
    private void ShowOrientation()
    {
        Run($"nommer(\"{Localizer.Get("Compass").Replace('|', ' ')}\")");
        Run($"orienter({(_settings.HeadingUp ? "true" : "false")})");
    }

    private Task ShowHeadingAsync(bool quick) =>
        _heading.Heading is { } heading ? RunAsync($"diriger({Number(heading)},{(quick ? 200 : 800)})") : Task.CompletedTask;

    private void ShowPosition()
    {
        if (_tracker.Last is { } fix)
        {
            Run($"placer({Number(fix.Latitude)},{Number(fix.Longitude)},{Number(fix.Accuracy ?? 0)},{(Direction is { } course ? Number(course) : "null")})");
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

    private void Run(string script) => _ = RunAsync(script);

    private async Task RunAsync(string script)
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

    /// <summary>Orange quand la carte, déplacée du doigt, ne suit plus la position.</summary>
    private void ShowFollowing()
    {
        RecenterButton.BackgroundColor = Color.FromArgb(_following ? "#E61A2E4A" : "#F7A824");
        RecenterButton.Source = _following ? "icon_recenter.png" : "icon_recenter_dark.png";
        SemanticProperties.SetDescription(RecenterButton, Localizer.Get(_following ? "Recenter" : "MapDetached"));
    }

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
        if (e.Url.StartsWith(FollowScheme, StringComparison.Ordinal))
        {
            e.Cancel = true;
            _following = e.Url.EndsWith('1');
            ShowFollowing();
            return;
        }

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
