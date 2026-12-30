using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;

namespace InstantMaree.App.Views;

/// <summary>Une ligne du calendrier.</summary>
public sealed class MonthRow(TideDay day, TidePort port)
{
    public DateOnly Date => day.Date;

    public string Weekday { get; } = day.Date.ToString("ddd", Localizer.Culture);

    public int Day => day.Date.Day;

    public Color Background { get; } = Color.FromArgb(day.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? "#223B5E" : "#1A2E4A");

    public bool HasMoon => day.Quarter is not null;

    public string? MoonIcon => day.Quarter switch
    {
        MoonPhaseName.NewMoon => "moon_new.png",
        MoonPhaseName.FirstQuarter => "moon_first.png",
        MoonPhaseName.FullMoon => "moon_whole.png",
        MoonPhaseName.LastQuarter => "moon_last.png",
        _ => null,
    };

    public FormattedString? Tide1 => Cell(0);

    public FormattedString? Tide2 => Cell(1);

    public FormattedString? Tide3 => Cell(2);

    public FormattedString? Tide4 => Cell(3);

    public string Description { get; } = Localizer.LongDate(day.Date) + ". "
        + string.Join(", ", day.Events.Select(tide =>
            $"{Localizer.Get(tide.IsHigh ? "HighName" : "LowName")} {DialScene.LocalHour(tide.Time, port.TimeZone)}"));

    private FormattedString? Cell(int index)
    {
        if (index >= day.Events.Count)
        {
            return null;
        }

        var tide = day.Events[index];
        var detail = tide.Height.ToString("F1", Localizer.Culture) + " m";

        var text = new FormattedString
        {
            Spans =
            {
                new Span
                {
                    Text = DialScene.LocalHour(tide.Time, port.TimeZone) + "\n",
                    FontFamily = "SemiBold",
                    FontSize = 15,
                    TextColor = Color.FromArgb(tide.IsHigh ? "#F7A824" : "#5FD3C8"),
                },
                new Span { Text = detail, FontFamily = "Medium", FontSize = 11, TextColor = Color.FromArgb("#C9DCE8") },
            },
        };

        if (tide.Coefficient is { } coefficient)
        {
            // Du rouge foncé écrit sur une carte bleu nuit ne se lirait pas : il passe en fond, sous un texte blanc.
            var strong = coefficient >= TideDays.StrongCoefficient;
            text.Spans.Add(new Span { Text = "\n", FontSize = 11 });
            text.Spans.Add(new Span
            {
                Text = strong ? $"\u00A0c. {coefficient}\u00A0" : $"c. {coefficient}",
                FontFamily = strong ? "Bold" : "Medium",
                FontSize = 11,
                TextColor = strong ? Colors.White : Color.FromArgb("#C9DCE8"),
                BackgroundColor = strong ? Color.FromArgb("#9B1C1C") : null,
            });
        }

        return text;
    }
}

/// <summary>Trente jours de marées, à parcourir ou à imprimer.</summary>
public partial class MonthView : TabView
{
    private IReadOnlyList<TideDay> _days = [];
    private object? _shown;

    public MonthView(MainViewModel main)
        : base(main)
    {
        InitializeComponent();
    }

    /// <summary>Un jour a été touché.</summary>
    public event Action<DateOnly>? DayChosen;

    public override void Reload()
    {
        // Rien de neuf : la liste garde sa position.
        var wanted = (Main.Port, Main.Today, Localizer.Current, Main.Events.Count, Main.Events.LastOrDefault());

        if (wanted.Equals(_shown))
        {
            return;
        }

        _shown = wanted;
        _days = TideDays.Calendar(Main.Events, Main.Today, Main.Port);
        PortLabel.Text = Main.Port.Name;
        PortLabel.FontSize = Math.Min(20, TitleSize.For(Main.Port.Name));
        PeriodLabel.Text = _days.Count == 0
            ? Localizer.Get("CalendarTitle")
            : $"{_days[0].Date.ToString("d MMM", Localizer.Culture)} – {_days[^1].Date.ToString("d MMM yyyy", Localizer.Culture)}";
        PrintButton.IsEnabled = _days.Count > 0;
        PrintButton.Opacity = PrintButton.IsEnabled ? 1 : 0.4;
        List.ItemsSource = _days.Select(day => new MonthRow(day, Main.Port)).ToList();
    }

    private void OnDayTapped(object? sender, TappedEventArgs e)
    {
        if ((sender as BindableObject)?.BindingContext is MonthRow row)
        {
            DayChosen?.Invoke(row.Date);
        }
    }

    private async void OnPrint(object? sender, EventArgs e)
    {
        var port = Main.Port;
        var title = Localizer.Get("CalendarTitle");
        var labels = new CalendarLabels(
            title, Localizer.Get("Date"), Localizer.Get("HighName"), Localizer.Get("LowName"), Localizer.Get("Coef"), Localizer.Get("TabMoon"),
            phase => Localizer.Get(phase.ToString()),
            Localizer.Get(port.Country == TideCountry.Belgium ? "SourceBelgium" : "SourceFrance"),
            Localizer.Get("Disclaimer"),
            Localizer.Culture);

        var printed = false;

        try
        {
            printed = CalendarPrinter.Print(CalendarHtml.Build(port, _days, labels), $"{title} - {port.Name}");
        }
        catch (Exception exception)
        {
            System.Diagnostics.Debug.WriteLine(exception);
        }

        if (!printed && Window?.Page is { } page)
        {
            await page.DisplayAlertAsync("Instant Marée", Localizer.Get("PrintFailed"), "OK");
        }
    }
}
