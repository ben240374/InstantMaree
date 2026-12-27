using Android.App;
using Android.Content.PM;
using Android.Views;
using InstantMaree.App.Services;

namespace InstantMaree.App;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize
        | ConfigChanges.Orientation
        | ConfigChanges.UiMode
        | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    /// <summary>Course horizontale minimale, en dp.</summary>
    private const double MinimumTravel = 80;

    /// <summary>Durée maximale du geste, en millisecondes.</summary>
    private const long MaximumDuration = 700;

    /// <summary>Le geste doit être franchement horizontal.</summary>
    private const double HorizontalRatio = 2;

    private float _downX;
    private float _downY;
    private long _downAt;
    private bool _tracking;

    public override bool DispatchTouchEvent(MotionEvent? e)
    {
        if (e is not null)
        {
            Observe(e);
        }

        return base.DispatchTouchEvent(e);
    }

    private void Observe(MotionEvent e)
    {
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                (_downX, _downY, _downAt, _tracking) = (e.GetX(), e.GetY(), e.EventTime, true);
                break;

            // Deux doigts, ou geste repris par le système : ce n'est pas un balayage.
            case MotionEventActions.PointerDown:
            case MotionEventActions.Cancel:
                _tracking = false;
                break;

            case MotionEventActions.Up when _tracking:
                _tracking = false;
                var density = this.Resources?.DisplayMetrics?.Density is > 0 and var value ? value : 1f;
                var (dx, dy) = ((e.GetX() - _downX) / density, (e.GetY() - _downY) / density);

                if (e.EventTime - _downAt <= MaximumDuration
                    && Math.Abs(dx) >= MinimumTravel
                    && Math.Abs(dx) >= Math.Abs(dy) * HorizontalRatio)
                {
                    Swipe.Raise(dx < 0 ? 1 : -1);
                }

                break;
        }
    }
}
