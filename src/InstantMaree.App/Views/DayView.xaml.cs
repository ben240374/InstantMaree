using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;

namespace InstantMaree.App.Views;

/// <summary>Une marée et, en dessous, ce qui la sépare de la suivante.</summary>
public sealed record DayRow(string Arrow, Color Color, string Name, string Detail, string Hour,
    bool HasFlow, string FlowArrow, string FlowText, string FlowDuration, string FlowRange, Color FlowColor);

/// <summary>Les marées d'une journée : courbe et liste.</summary>
public partial class DayView : TabView
{
    /// <summary>Jour choisi, ou null pour suivre la date du jour.</summary>
    private DateOnly? _chosen;

    /// <summary>Fin de la marée en cours, mise en couleur ; passée, la liste est à refaire.</summary>
    private DateTimeOffset? _flowEnd;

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

        var now = DateTimeOffset.UtcNow;
        _flowEnd = TideDays.On(Main.Events, Main.Today, port.TimeZone).FirstOrDefault(tide => tide.Time > now)?.Time;
        BindableLayout.SetItemsSource(Rows, tides.Select(tide => Row(tide, port, now)).ToList());

        Empty.IsVisible = tides.Count == 0;
        CurveCard.IsVisible = tides.Count > 1;
        SemanticProperties.SetDescription(Curve, string.Join(", ", tides.Select(tide =>
            $"{Localizer.Get(tide.IsHigh ? "HighName" : "LowName")} {DialScene.LocalHour(tide.Time, port.TimeZone)}")));
        Curve.Invalidate();
    }

    public override void MinutePassed()
    {
        if (_flowEnd <= DateTimeOffset.UtcNow)
        {
            Reload();
        }

        Curve.Invalidate();
    }

    private DayRow Row(TideEvent tide, TidePort port, DateTimeOffset now)
    {
        var format = "F" + port.HeightDecimals;
        var flow = TideFlow.After(Main.Events, tide, port.HeightDecimals);

        return new DayRow(
            tide.IsHigh ? "▲" : "▼",
            Color.FromArgb(tide.IsHigh ? "#F7A824" : "#5FD3C8"),
            Localizer.Get(tide.IsHigh ? "HighName" : "LowName"),
            tide.Height.ToString(format, Localizer.Culture) + " m"
                + (tide.Coefficient is { } coefficient ? $" · {Localizer.Get("Coef")} {coefficient}" : ""),
            DialScene.LocalHour(tide.Time, port.TimeZone),
            flow is not null,
            flow is { IsRising: true } ? "↑" : "↓",
            Localizer.Get(flow is { IsRising: true } ? "RisesFor" : "FallsFor"),
            flow is null ? "" : Durations.Lasting(flow.Duration),
            flow is null ? "" : (flow.Range < 0 ? "−" : "+") + Math.Abs(flow.Range).ToString(format, Localizer.Culture) + " m",
            Color.FromArgb(flow?.Includes(now) == true ? "#5FD3C8" : "#9FBBC8"));
    }

    private void OnPrevious(object? sender, EventArgs e) => Show(Date.AddDays(-1));

    private void OnNext(object? sender, EventArgs e) => Show(Date.AddDays(1));

    private void OnToday(object? sender, TappedEventArgs e) => Show(null);
}
