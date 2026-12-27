using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;

namespace InstantMaree.App.Views;

public partial class MainPage : ContentPage
{
    private readonly MainViewModel _viewModel;
    private readonly IServiceProvider _services;
    private readonly DialDrawable _drawable = new();
    private readonly IDispatcherTimer _timer;
    private (double Width, double Height) _arranged;
    private bool _opening;

    public MainPage(MainViewModel viewModel, IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
        BindingContext = _viewModel = viewModel;
        Dial.Drawable = _drawable;
        _viewModel.DialChanged += (_, _) => RedrawDial();

        // L'aiguille avance d'un demi-degré par minute : cinq secondes suffisent largement.
        _timer = Dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(5);
        _timer.Tick += (_, _) => _viewModel.Tick();
    }

    public void Pause() => _timer.Stop();

    public void Resume()
    {
        _viewModel.Tick();
        _timer.Start();
        _ = _viewModel.LoadAsync();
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

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);

        if (width > 0 && height > 0 && _arranged != (width, height))
        {
            _arranged = (width, height);
            Arrange(width, height);
        }
    }

    /// <summary>Debout : en-tête, cadran, détails. Couché : le cadran à gauche, le reste à droite.</summary>
    private void Arrange(double width, double height)
    {
        Root.RowDefinitions.Clear();
        Root.ColumnDefinitions.Clear();

        if (width > height)
        {
            Root.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(Math.Min(height, width * 0.58))));
            Root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Root.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            Place(Dial, row: 0, column: 0, rowSpan: 2);
            Place(Busy, row: 0, column: 0);
            Place(Header, row: 0, column: 1);
            Place(Panel, row: 1, column: 1);
        }
        else
        {
            Root.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            Root.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Root.RowDefinitions.Add(new RowDefinition(new GridLength(Math.Min(width - 24, height * 0.58))));
            Root.RowDefinitions.Add(new RowDefinition(GridLength.Star));
            Place(Header, row: 0, column: 0);
            Place(Dial, row: 1, column: 0);
            Place(Busy, row: 1, column: 0);
            Place(Panel, row: 2, column: 0);
        }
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
