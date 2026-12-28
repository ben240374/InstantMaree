using InstantMaree.App.Services;
using InstantMaree.App.ViewModels;
using InstantMaree.Core;
using Microsoft.Maui.Graphics.Platform;
using IImage = Microsoft.Maui.Graphics.IImage;

namespace InstantMaree.App.Views;

public sealed record PhaseRow(string Icon, string Date, string Name);

/// <summary>La pleine lune et l'ombre du moment, tracées dans une seule surface.</summary>
public sealed class MoonDrawable : IDrawable
{
    public IImage? Image { get; set; }

    public double Angle { get; set; }

    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.Antialias = true;
        var radius = Math.Min(area.Width, area.Height) / 2;

        if (Image is not null)
        {
            canvas.DrawImage(Image, area.Center.X - radius, area.Center.Y - radius, 2 * radius, 2 * radius);
        }
        else
        {
            canvas.FillColor = Color.FromArgb("#C9C4BC");
            canvas.FillCircle(area.Center.X, area.Center.Y, radius);
        }

        foreach (var shape in MoonScene.Shadow(Angle, area.Center.X, area.Center.Y, radius))
        {
            canvas.SaveState();
            DialDrawable.Draw(canvas, shape);
            canvas.RestoreState();
        }
    }
}

/// <summary>La Lune du moment, vue du port, et les heures de lever et de coucher.</summary>
public partial class MoonView : TabView
{
    private readonly MoonDrawable _moon = new();
    private bool? _wide;

    public MoonView(MainViewModel main)
        : base(main)
    {
        InitializeComponent();
        Stars.Drawable = new SceneDrawable(MoonScene.Stars);
        Disc.Drawable = _moon;
        _ = LoadMoonAsync();
        SizeChanged += (_, _) => Dispatcher.Dispatch(Arrange);
    }

    public override void Reload()
    {
        var port = Main.Port;
        var zone = port.TimeZone;
        var sky = Sky.At(DateTimeOffset.UtcNow, port.Latitude, port.Longitude, zone);

        _moon.Angle = sky.Angle;
        DateLabel.Text = Localizer.LongDate(Main.Today);
        PortLabel.Text = port.Name;
        PhaseLabel.Text = $"{Localizer.Get(sky.Phase.ToString())} ({Math.Round(sky.Illumination * 100)} %)";
        SemanticProperties.SetDescription(Disc, PhaseLabel.Text);
        Moonrise.Text = Hour(sky.Moonrise);
        Moonset.Text = Hour(sky.Moonset);
        Sunrise.Text = Hour(sky.Sunrise);
        Sunset.Text = Hour(sky.Sunset);

        DayLength.Text = sky.DayLength is { } length ? Durations.Since(length) : "–";
        DayGain.Text = sky.DayGain is { } gain ? Durations.Signed(gain) : "–";

        // Le calendrier des saints est une habitude française : il n'apparaît que dans cette langue.
        SaintBlock.IsVisible = Localizer.Current.Code == "fr";
        Saint.Text = Saints.On(Main.Today);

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

        Disc.Invalidate();

        string Hour(DateTimeOffset? time) => time is { } value ? DialScene.LocalHour(value, zone) : "–";
    }

    public override void MinutePassed() => Reload();

    private async Task LoadMoonAsync()
    {
        try
        {
            await using var stream = await FileSystem.OpenAppPackageFileAsync("moon_full.webp");
            _moon.Image = PlatformImage.FromStream(stream);
            Disc.Invalidate();
        }
        catch (Exception exception)
        {
            // Sans l'image, un disque gris clair garde la phase lisible.
            System.Diagnostics.Debug.WriteLine(exception);
        }
    }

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
        Disc.Invalidate();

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
