using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;

namespace InstantMaree.App.Views;

public partial class MainPage : ContentPage
{
    private const int ClockTab = 0;
    private const int DayTab = 1;
    private const int MonthTab = 2;
    private const int WeatherTab = 3;
    private const int MoonTab = 4;
    private const int MapTab = 5;
    private const int SpeedTab = 6;

    private const double DialZoom = 1.5;

    /// <summary>Deux touches rapprochées : zoom. Cinq : un tour d'horloge.</summary>
    private const int ZoomTaps = 2;
    private const int SpinTaps = 5;
    private static readonly TimeSpan TapGap = TimeSpan.FromMilliseconds(400);

    private readonly MainViewModel _viewModel;
    private readonly IServiceProvider _services;
    private readonly DialDrawable _drawable = new();
    private readonly IDispatcherTimer _timer;
    private (double Width, double Height) _arranged;
    private readonly View[] _tabs;
    private readonly TabView?[] _screens = new TabView?[7];
    private int _current;
    private int _minute = -1;
    private DateOnly _today;
    private bool _opening;
    private readonly AppSettings _settings;
    private readonly UpdateChecker _updates;
    private PointF _touch;
    private int _taps;

    public MainPage(MainViewModel viewModel, AppSettings settings, UpdateChecker updates, IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
        _settings = settings;
        _updates = updates;
        BindingContext = _viewModel = viewModel;
        Dial.Drawable = _drawable;
        Dial.StartInteraction += (_, e) => _touch = e.Touches[0];
        Dial.EndInteraction += OnDialTouched;
        _viewModel.DialChanged += (_, _) => RedrawDial();

        // L'aiguille avance d'un demi-degré par minute : cinq secondes suffisent largement.
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(5);
        _timer.Tick += (_, _) => OnTimer();

        _tabs = [TabClock, TabDay, TabMonth, TabWeather, TabMoon, TabMap, TabSpeed];
        _viewModel.DataChanged += (_, _) => _screens[_current]?.Reload();
        _viewModel.WeatherChanged += (_, _) => (_screens[_current] as WeatherView)?.Reload();
        Swipe.Detected += OnSwipe;
        ShowTabs();
    }

    public void Pause()
    {
        _timer.Stop();
        _screens[_current]?.Hidden();
    }

    public void Resume()
    {
        _viewModel.Tick();
        _timer.Start();
        _ = _viewModel.LoadAsync();
        _ = _viewModel.LoadWeatherAsync();
        _ = _updates.CheckQuietlyAsync();
        _screens[_current]?.Shown();
    }

    /// <summary>Le bouton Retour d'Android ramène d'abord à l'horloge.</summary>
    protected override bool OnBackButtonPressed()
    {
        if (_current == ClockTab)
        {
            return base.OnBackButtonPressed();
        }

        Select(ClockTab);
        return true;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _opening = false;
        _viewModel.RefreshAll();
        Resume();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        Pause();
    }

    private void OnTimer()
    {
        _viewModel.Tick();

        // À minuit, tout l'écran change ; sinon, une fois par minute, seulement ce qui bouge.
        if (_today != _viewModel.Today)
        {
            _today = _viewModel.Today;
            _screens[_current]?.Reload();
        }
        else if (_minute != DateTime.UtcNow.Minute)
        {
            _minute = DateTime.UtcNow.Minute;
            _screens[_current]?.MinutePassed();
        }
    }

    private void OnTab(object? sender, TappedEventArgs e) => Select(Array.IndexOf(_tabs, sender));

    private void OnWind(object? sender, TappedEventArgs e) => Select(WeatherTab);

    private void OnSwipe(int step)
    {
        // Sur les cartes, le doigt déplace la carte ; sous une autre page, le geste ne nous concerne pas.
        if (_current is not (MapTab or SpeedTab) && Navigation.NavigationStack.Count == 1 && !_opening)
        {
            Select(_current + step);
        }
    }

    /// <summary>Affiche un écran, créé à sa première visite.</summary>
    private void Select(int index)
    {
        if (index < 0 || index >= _tabs.Length || index == _current)
        {
            return;
        }

        var direction = Math.Sign(index - _current);
        _screens[_current]?.Hidden();
        _current = index;

        if (index != ClockTab && _screens[index] is null)
        {
            var screen = Create(index);
            _screens[index] = screen;
            Screens.Add(screen);
        }

        ShowTabs();
        _screens[index]?.Reload();
        _screens[index]?.Shown();

        var visible = index == ClockTab ? (View)Root : _screens[index]!;
        visible.CancelAnimations();
        visible.TranslationX = 50 * direction;
        _ = visible.TranslateToAsync(0, 0, 160, Easing.CubicOut);
    }

    private TabView Create(int index)
    {
        switch (index)
        {
            case DayTab:
                return new DayView(_viewModel);

            case MonthTab:
                var month = new MonthView(_viewModel);
                month.DayChosen += date =>
                {
                    Select(DayTab);
                    ((DayView)_screens[DayTab]!).Show(date);
                };
                return month;

            case WeatherTab:
                return new WeatherView(_viewModel);

            case MoonTab:
                return new MoonView(_viewModel);

            case MapTab:
                return new MapView(_viewModel);

            default:
                return new SpeedView(_viewModel, _settings);
        }
    }

    private void ShowTabs()
    {
        string[] names = ["clock", "day", "month", "weather", "moon", "map", "speed"];
        Root.IsVisible = _current == ClockTab;

        for (var i = 0; i < _tabs.Length; i++)
        {
            var active = i == _current;
            var content = (VerticalStackLayout)_tabs[i];
            ((Image)content[0]).Source = $"tab_{names[i]}_{(active ? "on" : "off")}.png";
            ((Label)content[1]).TextColor = Color.FromArgb(active ? "#F7A824" : "#9FBBC8");

            if (_screens[i] is { } screen)
            {
                screen.IsVisible = active;
            }
        }
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);

        if (width > 0 && height > 0 && _arranged != (width, height))
        {
            _arranged = (width, height);
            var available = height - 58;

            // Jamais pendant la mise en page en cours : elle garderait les anciennes positions.
            Dispatcher.Dispatch(() =>
            {
                if (_arranged == (width, height))
                {
                    Arrange(width, available);
                }
            });
        }
    }

    /// <summary>Debout : en-tête, cadran, détails. Couché : le cadran à gauche, le reste à droite.</summary>
    private void Arrange(double width, double height)
    {
        if (width > height)
        {
            Root.RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)];
            Root.ColumnDefinitions = [new(new GridLength(Math.Min(height - 16, width * 0.58))), new(GridLength.Star)];
            Place(Dial, row: 0, column: 0, rowSpan: 2);
            Place(Busy, row: 0, column: 0);
            Place(Header, row: 0, column: 1);
            Place(Panel, row: 1, column: 1);
        }
        else
        {
            var dial = new GridLength(Math.Min(width - 24, height * 0.58));
            Root.RowDefinitions = [new(GridLength.Auto), new(dial), new(GridLength.Star)];
            Root.ColumnDefinitions = [new(GridLength.Star)];
            Place(Header, row: 0, column: 0);
            Place(Dial, row: 1, column: 0);
            Place(Busy, row: 1, column: 0);
            Place(Panel, row: 2, column: 0);
        }

        (Root as IView).InvalidateMeasure();
    }

    private static void Place(View view, int row, int column, int rowSpan = 1)
    {
        Grid.SetRow(view, row);
        Grid.SetColumn(view, column);
        Grid.SetRowSpan(view, rowSpan);
    }

    private void RedrawDial()
    {
        _drawable.Clock = _viewModel.Clock;
        _drawable.Port = _viewModel.Port;
        _drawable.Labels = Localizer.DialLabels;
        Dial.Invalidate();
    }

    /// <summary>
    /// Compte les touches rapprochées sur le cadran. Un compteur unique distingue le zoom
    /// du tour d'horloge, ce que des gestes « double » et « quintuple » séparés ne feraient pas.
    /// </summary>
    private async void OnDialTouched(object? sender, TouchEventArgs e)
    {
        // Un glissement change d'écran : ce n'est pas une touche.
        if (e.Touches.Length == 0 || e.Touches[0].Distance(_touch) > 20)
        {
            _taps = 0;
            return;
        }

        var taps = ++_taps;

        if (taps == SpinTaps)
        {
            SpinNeedle();
        }

        await Task.Delay(TapGap);

        // Une autre touche a suivi : c'est elle qui conclura.
        if (taps != _taps)
        {
            return;
        }

        _taps = 0;

        if (taps == ZoomTaps)
        {
            ZoomDial();
        }
    }

    private void ZoomDial()
    {
        var target = _drawable.Zoom > 1 ? 1 : DialZoom;
        AnimateDial("Zoom", _drawable.Zoom, target, 200, Easing.CubicOut, zoom => _drawable.Zoom = zoom);
    }

    private void SpinNeedle() => AnimateDial("Spin", 0, 360, 1600, Easing.CubicInOut, turn => _drawable.Spin = turn % 360);

    private void AnimateDial(string name, double from, double to, uint length, Easing easing, Action<double> apply) =>
        new Animation(
            value =>
            {
                apply(value);
                Dial.Invalidate();
            },
            from, to, easing).Commit(this, name, rate: 16, length: length, finished: (_, _) =>
            {
                apply(to);
                Dial.Invalidate();
            });

    private async void OnChoosePort(object? sender, EventArgs e) => await OpenAsync<PortsPage>();

    private async void OnSettings(object? sender, EventArgs e) => await OpenAsync<SettingsPage>();

    /// <summary>Un double appui n'ouvre qu'une seule page.</summary>
    private async Task OpenAsync<TPage>()
        where TPage : Page
    {
        if (_opening)
        {
            return;
        }

        _opening = true;
        await Navigation.PushAsync(_services.GetRequiredService<TPage>());
    }
}
