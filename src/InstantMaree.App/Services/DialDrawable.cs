using InstantMaree.Core;
using GraphicsFont = Microsoft.Maui.Graphics.Font;

namespace InstantMaree.App.Services;

/// <summary>Trace sur l'écran les éléments calculés par DialScene.</summary>
public sealed class DialDrawable : IDrawable
{
    private static readonly GraphicsFont Medium = new("Montserrat-Medium.ttf");
    private static readonly GraphicsFont SemiBold = new("Montserrat-SemiBold.ttf");
    private static readonly GraphicsFont Bold = new("Montserrat-Bold.ttf");

    public TideClock? Clock { get; set; }

    public TidePort Port { get; set; } = PortCatalog.Default;

    public DialLabels? Labels { get; set; }

    /// <summary>1 à la taille normale ; plus, le cadran grossit autour de son centre.</summary>
    public double Zoom { get; set; } = 1;

    /// <summary>Rotation ajoutée à la flèche pendant un tour d'horloge.</summary>
    public double Spin { get; set; }

    public void Draw(ICanvas canvas, RectF area)
    {
        if (Labels is null)
        {
            return;
        }

        canvas.Antialias = true;

        if (Zoom > 1)
        {
            var frame = new PathF();
            frame.AppendRoundedRectangle(area, 24);
            canvas.ClipPath(frame);
            canvas.Translate(area.Center.X * (float)(1 - Zoom), area.Center.Y * (float)(1 - Zoom));
            canvas.Scale((float)Zoom, (float)Zoom);
        }

        foreach (var shape in DialScene.Build(Clock, area.Width, area.Height, Port.TimeZone, Port.HeightDecimals, Labels, Spin))
        {
            canvas.SaveState();
            Draw(canvas, shape);
            canvas.RestoreState();
        }
    }

    internal static void Draw(ICanvas canvas, DialShape shape)
    {
        switch (shape)
        {
            case DialDisc disc:
                var (x, y, r) = ((float)disc.X, (float)disc.Y, (float)disc.Radius);

                if (disc.Top == disc.Bottom && disc.Middle is null)
                {
                    canvas.FillColor = Color.FromArgb(disc.Top);
                }
                else
                {
                    canvas.SetFillPaint(Gradient(disc.Top, disc.Middle, disc.Bottom, disc.Diagonal), new RectF(x - r, y - r, 2 * r, 2 * r));
                }

                canvas.FillCircle(x, y, r);
                break;

            case DialSea sea:
                var clip = new PathF();
                clip.AppendCircle((float)sea.ClipX, (float)sea.ClipY, (float)sea.ClipRadius);
                canvas.ClipPath(clip);

                var path = new PathF();
                path.MoveTo((float)sea.Points[0].X, (float)sea.Points[0].Y);

                foreach (var point in sea.Points.Skip(1))
                {
                    path.LineTo((float)point.X, (float)point.Y);
                }

                path.Close();

                if (sea.Top == sea.Bottom)
                {
                    // Couleur unie : la transparence va dans la couleur. Combinée à un
                    // dégradé, Android l'appliquerait deux fois.
                    canvas.FillColor = Color.FromArgb(sea.Top).WithAlpha((float)sea.Opacity);
                }
                else
                {
                    var top = (float)sea.Points.Min(point => point.Y);
                    var bottom = (float)Math.Min(sea.Points.Max(point => point.Y), sea.ClipY + sea.ClipRadius);
                    canvas.SetFillPaint(Gradient(sea.Top, null, sea.Bottom, false),
                        new RectF((float)(sea.ClipX - sea.ClipRadius), top, (float)(2 * sea.ClipRadius), bottom - top));
                }

                canvas.FillPath(path);
                break;

            case DialLine line:
                canvas.StrokeColor = Color.FromArgb(line.Color).WithAlpha((float)line.Opacity);
                canvas.StrokeSize = (float)line.Width;
                canvas.StrokeLineCap = LineCap.Round;
                canvas.DrawLine((float)line.X1, (float)line.Y1, (float)line.X2, (float)line.Y2);
                break;

            case DialPolygon polygon:
                var outline = new PathF((float)polygon.Points[0].X, (float)polygon.Points[0].Y);

                foreach (var point in polygon.Points.Skip(1))
                {
                    outline.LineTo((float)point.X, (float)point.Y);
                }

                outline.Close();
                canvas.FillColor = Color.FromArgb(polygon.Color).WithAlpha((float)polygon.Opacity);
                canvas.FillPath(outline);
                break;

            case DialText text:
                canvas.Font = text.Weight switch
                {
                    DialWeight.Bold => Bold,
                    DialWeight.SemiBold => SemiBold,
                    _ => Medium,
                };
                canvas.FontSize = (float)text.Size;

                if (text.Angle != 0)
                {
                    canvas.Rotate((float)text.Angle, (float)text.X, (float)text.Y);
                }

                if (text.Halo is not null)
                {
                    // Pas de contour de texte dans ICanvas : huit copies décalées en tiennent lieu.
                    canvas.FontColor = Color.FromArgb(text.Halo);

                    for (var i = 0; i < 8; i++)
                    {
                        var (dy, dx) = Math.SinCos(i * Math.PI / 4);
                        canvas.DrawString(text.Value, (float)(text.X + dx * text.Size * 0.09), (float)(text.Y + dy * text.Size * 0.09), HorizontalAlignment.Center);
                    }
                }

                canvas.FontColor = Color.FromArgb(text.Color).WithAlpha((float)text.Opacity);
                canvas.DrawString(text.Value, (float)text.X, (float)text.Y, HorizontalAlignment.Center);
                break;
        }
    }

    private static LinearGradientPaint Gradient(string top, string? middle, string bottom, bool diagonal)
    {
        List<PaintGradientStop> stops = [new(0, Color.FromArgb(top))];

        if (middle is not null)
        {
            stops.Add(new(0.5f, Color.FromArgb(middle)));
        }

        stops.Add(new(1, Color.FromArgb(bottom)));

        return new LinearGradientPaint([.. stops], new Point(0, 0), new Point(diagonal ? 1 : 0, 1));
    }
}

/// <summary>Trace une scène fabriquée à la demande pour la taille du moment.</summary>
public sealed class SceneDrawable(Func<double, double, IEnumerable<DialShape>> build) : IDrawable
{
    public void Draw(ICanvas canvas, RectF area)
    {
        canvas.Antialias = true;

        foreach (var shape in build(area.Width, area.Height))
        {
            canvas.SaveState();
            DialDrawable.Draw(canvas, shape);
            canvas.RestoreState();
        }
    }
}
