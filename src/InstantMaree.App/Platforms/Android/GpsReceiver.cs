using Android.Content;
using Android.Locations;
using Android.OS;
using InstantMaree.Core;
using AndroidLocation = Android.Locations.Location;

namespace InstantMaree.App;

/// <summary>
/// Le GPS seul, une position par seconde. La géolocalisation de MAUI y mêle les positions du
/// réseau, sans vitesse ou lissées : la vitesse, le cap et la distance en deviendraient faux.
/// </summary>
public sealed class GpsReceiver : Java.Lang.Object, ILocationListener
{
    private const long Interval = 1000;

    private readonly LocationManager? _manager =
        (LocationManager?)Android.App.Application.Context.GetSystemService(Context.LocationService);

    public event Action<GpsFix>? Received;

    /// <summary>La localisation vient d'être coupée sur l'appareil.</summary>
    public event Action? Lost;

    /// <summary>L'autorisation doit déjà être accordée. Faux si la localisation est coupée ou l'appareil sans GPS.</summary>
    public bool Start()
    {
        if (_manager is null
            || _manager.AllProviders?.Contains(LocationManager.GpsProvider) != true
            || !_manager.IsProviderEnabled(LocationManager.GpsProvider))
        {
            return false;
        }

        _manager.RequestLocationUpdates(LocationManager.GpsProvider, Interval, 0, this, Looper.MainLooper);
        return true;
    }

    public void Stop() => _manager?.RemoveUpdates(this);

    public void OnLocationChanged(AndroidLocation location) => Received?.Invoke(new GpsFix(
        DateTimeOffset.FromUnixTimeMilliseconds(location.Time),
        location.Latitude,
        location.Longitude,
        location.HasAccuracy ? location.Accuracy : null,
        location.HasSpeed ? location.Speed : null,
        location.HasBearing ? location.Bearing : null));

    public void OnProviderDisabled(string provider) => Lost?.Invoke();

    public void OnProviderEnabled(string provider)
    {
    }

    public void OnStatusChanged(string? provider, Availability status, Bundle? extras)
    {
    }
}
