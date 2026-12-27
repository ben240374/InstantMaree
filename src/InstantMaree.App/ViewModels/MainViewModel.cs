using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using InstantMaree.App.Services;
using InstantMaree.Core;

namespace InstantMaree.App.ViewModels;

/// <summary>Un port favori, sous le cadran.</summary>
public sealed record FavoriteItem(string Name, string Tag, ICommand Select);

/// <summary>L'écran principal : le port affiché, ses marées et l'heure qui avance.</summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly AppSettings _settings;
    private readonly TideRepository _tides;
    private IReadOnlyList<TideEvent> _events = [];
    private TideError _error;
    private DateTimeOffset _loadedAt = DateTimeOffset.MinValue;
    private CancellationTokenSource? _loading;

    public MainViewModel(AppSettings settings, TideRepository tides)
    {
        _settings = settings;
        _tides = tides;
        Port = settings.Port;
        ToggleFavoriteCommand = new Command(ToggleFavorite);
        Localizer.Changed += (_, _) => RefreshAll();
        RefreshAll();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Déclenché quand le cadran doit être redessiné.</summary>
    public event EventHandler? DialChanged;

    /// <summary>Déclenché quand le port, ses marées ou la langue changent.</summary>
    public event EventHandler? DataChanged;

    /// <summary>Marées connues du port affiché, triées par heure.</summary>
    public IReadOnlyList<TideEvent> Events => _events;

    /// <summary>Date du jour au port.</summary>
    public DateOnly Today => Port.LocalDate(DateTimeOffset.UtcNow);

    public ICommand ToggleFavoriteCommand { get; }

    public TidePort Port { get; private set; }

    public TideClock? Clock { get; private set; }

    public string PortName { get => field; private set => Set(ref field, value); } = "";

    public string DateText { get => field; private set => Set(ref field, value); } = "";

    public string FavoriteIcon { get => field; private set => Set(ref field, value); } = "icon_star_off.png";

    public string TrendText { get => field; private set => Set(ref field, value); } = "–";

    public string HeightText { get => field; private set => Set(ref field, value); } = "–";

    public string NextLabel { get => field; private set => Set(ref field, value); } = "";

    public string NextText { get => field; private set => Set(ref field, value); } = "–";

    /// <summary>Description du cadran, lue par TalkBack.</summary>
    public string DialDescription { get => field; private set => Set(ref field, value); } = "";

    public string Message { get => field; private set => Set(ref field, value); } = "";

    public bool HasMessage { get => field; private set => Set(ref field, value); }

    public bool NeedsSettings { get => field; private set => Set(ref field, value); }

    public bool IsLoading { get => field; private set => Set(ref field, value); }

    public IReadOnlyList<FavoriteItem> Favorites { get => field; private set => Set(ref field, value); } = [];

    public void SelectPort(TidePort port)
    {
        if (port == Port)
        {
            return;
        }

        Port = port;
        _settings.Port = port;
        _events = [];
        _error = TideError.None;
        RefreshAll();
        _ = LoadAsync();
    }

    /// <summary>Relit les marées du port affiché. Un nouvel appel annule le précédent.</summary>
    public async Task LoadAsync(bool force = false)
    {
        _loading?.Cancel();
        var current = _loading = new CancellationTokenSource();
        IsLoading = true;

        try
        {
            var data = await _tides.GetAsync(Port, force, current.Token);

            if (current.IsCancellationRequested)
            {
                return;
            }

            _events = data.Events;
            _error = data.Error;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
            _error = TideError.Service;
        }
        finally
        {
            if (_loading == current)
            {
                IsLoading = false;
            }
        }

        _loadedAt = DateTimeOffset.UtcNow;
        Tick();
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Appelé régulièrement : avance l'aiguille et relit les marées quand il le faut.</summary>
    public void Tick()
    {
        var now = DateTimeOffset.UtcNow;
        Clock = TideClock.At(_events, now);

        var local = TimeZoneInfo.ConvertTime(now, Port.TimeZone);
        var date = local.ToString("dddd d MMMM · HH:mm", Localizer.Culture);
        DateText = char.ToUpper(date[0], Localizer.Culture) + date[1..];

        if (Clock is { } clock)
        {
            TrendText = Localizer.Get(clock.IsRising ? "Rising" : "Falling");
            HeightText = "≈ " + clock.Height.ToString("F1", Localizer.Culture) + " m";
            NextLabel = Localizer.Get(clock.IsRising ? "HighIn" : "LowIn");
            NextText = Duration(clock.TimeToNext);
            DialDescription =
                $"{PortName}. {TrendText}, {HeightText}. "
                + $"{Localizer.Get("HighTide")} {DialScene.LocalHour(clock.NextHigh.Time, Port.TimeZone)}. "
                + $"{Localizer.Get("LowTide")} {DialScene.LocalHour(clock.NextLow.Time, Port.TimeZone)}.";
        }
        else
        {
            TrendText = HeightText = NextText = "–";
            NextLabel = Localizer.Get("HighIn");
            DialDescription = PortName;
        }

        UpdateMessage();
        DialChanged?.Invoke(this, EventArgs.Empty);

        // Tout va bien : relecture chaque heure. Sinon, nouvel essai après cinq minutes.
        var wait = _error == TideError.None ? TimeSpan.FromHours(1) : TimeSpan.FromMinutes(5);

        if (!IsLoading && _loadedAt != DateTimeOffset.MinValue && (now - _loadedAt).Duration() > wait)
        {
            _ = LoadAsync();
        }
    }

    /// <summary>Réaffiche tout : port, favoris et textes traduits.</summary>
    public void RefreshAll()
    {
        PortName = Port.Name;
        FavoriteIcon = _settings.IsFavorite(Port) ? "icon_star_on.png" : "icon_star_off.png";
        Favorites =
        [
            .. _settings.Favorites.Select(port => new FavoriteItem(
                port.Name,
                port == Port ? Localizer.Get("Shown") : Localizer.CountryName(port.Country),
                new Command(() => SelectPort(port)))),
        ];
        Tick();
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>« 4 h 18 » ou « 18 min », arrondi à la minute supérieure pour ne jamais afficher 0 trop tôt.</summary>
    private static string Duration(TimeSpan time)
    {
        var minutes = (int)Math.Ceiling(time.TotalMinutes);
        return minutes >= 60 ? $"{minutes / 60} h {minutes % 60:00}" : $"{minutes} min";
    }

    private void ToggleFavorite()
    {
        _settings.ToggleFavorite(Port);
        RefreshAll();
    }

    private void UpdateMessage()
    {
        // Le cadran fonctionne encore avec la copie locale : un simple rappel suffit.
        Message = _error switch
        {
            TideError.None => "",
            TideError.InvalidKey => Localizer.Get("ErrInvalidKey"),
            _ when Clock is not null => Localizer.Get("Offline"),
            _ => Localizer.Get("Err" + _error),
        };
        HasMessage = Message.Length > 0;
        NeedsSettings = _error is TideError.MissingKey or TideError.InvalidKey;
    }

    private void Set<T>(ref T storage, T value, [CallerMemberName] string? name = null)
    {
        if (!EqualityComparer<T>.Default.Equals(storage, value))
        {
            storage = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
