using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;

namespace InstantMaree.App.Views;

public sealed record DayRow(string Arrow, Color Color, string Name, string Detail, string Hour);

/// <summary>Les marées d'une journée : courbe et liste.</summary>
public partial class DayView : TabView
{
    /// <summary>Jour choisi, ou null pour suivre la date du jour.</summary>
    private DateOnly? _chosen;

    public DayView(MainViewModel main)
        : base(main)
    {
        InitializeComponent();
        Curve.Drawable = new SceneDrawable((width, height) =>
            DayScene.Build(Main.Events, Date, DateTimeOffset.UtcNow, width, height, Main.Port, Localizer.Culture));
    }

    private DateOnly Date => _chosen ?? Main.Today;

    public void Show(DateOnly? date)
    {
        _chosen = date == Main.Today ? null : date;
        Reload();
    }

    public override void Reload()
    {
        // Un jour choisi puis dépassé n'a plus de sens : retour à aujourd'hui.
        if (_chosen < Main.Today)
        {
            _chosen = null;
        }

        var port = Main.Port;
        var tides = TideDays.On(Main.Events, Date, port.TimeZone);

        DateLabel.Text = Localizer.LongDate(Date);
        PortLabel.Text = _chosen is null ? $"{port.Name} · {Localizer.Get("Today")}" : port.Name;
        Previous.IsEnabled = Date > Main.Today;
        Previous.Opacity = Previous.IsEnabled ? 1 : 0.35;
        Next.IsEnabled = Date < Main.Today.AddDays(TideDays.CalendarLength - 1);
        Next.Opacity = Next.IsEnabled ? 1 : 0.35;

        BindableLayout.SetItemsSource(Rows, tides.Select(tide => new DayRow(
            tide.IsHigh ? "▲" : "▼",
            Color.FromArgb(tide.IsHigh ? "#F7A824" : "#5FD3C8"),
            Localizer.Get(tide.IsHigh ? "HighName" : "LowName"),
            tide.Height.ToString("F" + port.HeightDecimals, Localizer.Culture) + " m"
                + (tide.Coefficient is { } coefficient ? $" · {Localizer.Get("Coef")} {coefficient}" : ""),
            DialScene.LocalHour(tide.Time, port.TimeZone))).ToList());

        Empty.IsVisible = tides.Count == 0;
        CurveCard.IsVisible = tides.Count > 1;
        SemanticProperties.SetDescription(Curve, string.Join(", ", tides.Select(tide =>
            $"{Localizer.Get(tide.IsHigh ? "HighName" : "LowName")} {DialScene.LocalHour(tide.Time, port.TimeZone)}")));
        Curve.Invalidate();
    }

    public override void MinutePassed() => Curve.Invalidate();

    private void OnPrevious(object? sender, EventArgs e) => Show(Date.AddDays(-1));

    private void OnNext(object? sender, EventArgs e) => Show(Date.AddDays(1));

    private void OnToday(object? sender, TappedEventArgs e) => Show(null);
}
