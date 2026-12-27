using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;

namespace InstantMaree.App.Views;

public sealed record PhaseRow(string Icon, string Date, string Name);

/// <summary>La Lune du moment, vue du port, et les heures de lever et de coucher.</summary>
public partial class MoonView : TabView
{
    private double _angle;
    private bool? _wide;

    public MoonView(MainViewModel main)
        : base(main)
    {
        InitializeComponent();
        Stars.Drawable = new SceneDrawable(MoonScene.Stars);
        ShadowLayer.Drawable = new SceneDrawable((width, height) =>
            MoonScene.Shadow(_angle, width / 2, height / 2, Math.Min(width, height) / 2));
        SizeChanged += (_, _) => Dispatcher.Dispatch(Arrange);
    }

    public override void Reload()
    {
        var port = Main.Port;
        var zone = port.TimeZone;
        var sky = Sky.At(DateTimeOffset.UtcNow, port.Latitude, port.Longitude, zone);

        _angle = sky.Angle;
        DateLabel.Text = Localizer.LongDate(Main.Today);
        PortLabel.Text = port.Name;
        PhaseLabel.Text = $"{Localizer.Get(sky.Phase.ToString())} ({Math.Round(sky.Illumination * 100)} %)";
        Moonrise.Text = Hour(sky.Moonrise);
        Moonset.Text = Hour(sky.Moonset);
        Sunrise.Text = Hour(sky.Sunrise);
        Sunset.Text = Hour(sky.Sunset);

        BindableLayout.SetItemsSource(Phases, sky.NextQuarters.Select(quarter => new PhaseRow(
            quarter.Phase switch
            {
                MoonPhaseName.NewMoon => "moon_new.png",
                MoonPhaseName.FirstQuarter => "moon_first.png",
                MoonPhaseName.FullMoon => "moon_whole.png",
                _ => "moon_last.png",
            },
            port.LocalDate(quarter.Time).ToString("d MMM", Localizer.Culture),
            Localizer.Get(quarter.Phase.ToString()))).ToList());

        ShadowLayer.Invalidate();

        string Hour(DateTimeOffset? time) => time is { } value ? DialScene.LocalHour(value, zone) : "–";
    }

    public override void MinutePassed() => Reload();

    /// <summary>Couché, la Lune passe à gauche et les heures à droite.</summary>
    private void Arrange()
    {
        var wide = Width > Height;

        if (Width <= 0 || Height <= 0)
        {
            return;
        }

        var disc = Math.Clamp(wide ? Height - 150 : Math.Min(Width - 60, Height * 0.42), 120, 420);
        Disc.WidthRequest = Disc.HeightRequest = disc;
        ShadowLayer.Invalidate();

        if (wide != _wide)
        {
            _wide = wide;
            Root.ColumnDefinitions = wide ? [new(GridLength.Star), new(GridLength.Star)] : [new(GridLength.Star)];
            Root.RowDefinitions = wide ? [new(GridLength.Auto)] : [new(GridLength.Auto), new(GridLength.Auto)];
            Grid.SetRow(Details, wide ? 0 : 1);
            Grid.SetColumn(Details, wide ? 1 : 0);
        }
    }
}
