using System.ComponentModel;
using System.Globalization;
using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;

namespace InstantMaree.App.Views;

public sealed class PortItem(TidePort port, bool isFavorite) : INotifyPropertyChanged
{
    private bool _isFavorite = isFavorite;

    public event PropertyChangedEventHandler? PropertyChanged;

    public TidePort Port { get; } = port;

    public string Name => Port.Name;

    public string Icon => _isFavorite ? "icon_star_on.png" : "icon_star_off.png";

    public void Update(bool isFavorite)
    {
        _isFavorite = isFavorite;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
    }
}

public sealed class PortGroup(string name, IEnumerable<PortItem> items) : List<PortItem>(items)
{
    public string Name { get; } = name;
}

public partial class PortsPage : ContentPage
{
    private readonly AppSettings _settings;
    private readonly MainViewModel _main;

    public PortsPage(AppSettings settings, MainViewModel main)
    {
        InitializeComponent();
        _settings = settings;
        _main = main;
        Show("");
    }

    private void OnSearch(object? sender, TextChangedEventArgs e) => Show(e.NewTextValue ?? "");

    private void Show(string filter)
    {
        // « etretat » trouve « Étretat » : accents et majuscules sont ignorés.
        const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        var wanted = filter.Trim();

        List.ItemsSource = PortCatalog.All
            .Where(port => wanted.Length == 0 || compare.IndexOf(port.Name, wanted, Loose) >= 0)
            .GroupBy(port => port.Country)
            .Select(group => new PortGroup(
                Localizer.CountryName(group.Key),
                group.Select(port => new PortItem(port, _settings.IsFavorite(port)))))
            .ToList();
    }

    private async void OnPortTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is PortItem item)
        {
            _main.SelectPort(item.Port);
            await Navigation.PopToRootAsync();
        }
    }

    private void OnFavorite(object? sender, EventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is PortItem item)
        {
            _settings.ToggleFavorite(item.Port);
            item.Update(_settings.IsFavorite(item.Port));
        }
    }
}
