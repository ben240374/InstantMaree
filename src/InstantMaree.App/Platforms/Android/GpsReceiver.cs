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

    private readonly SignalWatcher _signal = new();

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

        _signal.Forget();

        try
        {
            _manager.RegisterGnssStatusCallback(_signal, new Handler(Looper.MainLooper!));
        }
        catch (Java.Lang.Exception exception)
        {
            // Un indice de moins sur la qualité du signal ; la position, elle, reste disponible.
            System.Diagnostics.Debug.WriteLine(exception);
        }

        _manager.RequestLocationUpdates(LocationManager.GpsProvider, Interval, 0, this, Looper.MainLooper);
        return true;
    }

    public void Stop()
    {
        _manager?.RemoveUpdates(this);
        _manager?.UnregisterGnssStatusCallback(_signal);
    }

    public void OnLocationChanged(AndroidLocation location) => Received?.Invoke(new GpsFix(
        // L'heure des satellites peut faire un saut ; le temps écoulé depuis le démarrage, jamais.
        DateTimeOffset.UnixEpoch.AddTicks(location.ElapsedRealtimeNanos / 100),
        location.Latitude,
        location.Longitude,
        location.HasAccuracy ? location.Accuracy : null,
        location.HasSpeed ? location.Speed : null,
        location.HasBearing ? location.Bearing : null,
        OperatingSystem.IsAndroidVersionAtLeast(26) && location.HasSpeedAccuracy && location.SpeedAccuracyMetersPerSecond > 0
            ? location.SpeedAccuracyMetersPerSecond : null,
        _signal.IsWeak));

    public void OnProviderDisabled(string provider) => Lost?.Invoke();

    public void OnProviderEnabled(string provider)
    {
    }

    public void OnStatusChanged(string? provider, Availability status, Bundle? extras)
    {
    }

    /// <summary>Force des satellites utilisés. Sous un toit ou près d'un mur, elle tombe nettement.</summary>
    private sealed class SignalWatcher : GnssStatus.Callback
    {
        /// <summary>Moyenne des quatre meilleurs, en dB-Hz ; à ciel ouvert, elle dépasse 35 à 40.</summary>
        private const double Weak = 30;
        private const int Best = 4;

        public bool IsWeak { get; private set; }

        public void Forget() => IsWeak = false;

        public override void OnSatelliteStatusChanged(GnssStatus status)
        {
            var used = Enumerable.Range(0, status.SatelliteCount)
                .Where(i => status.UsedInFix(i) && status.GetCn0DbHz(i) > 0)
                .Select(i => (double)status.GetCn0DbHz(i))
                .OrderDescending()
                .Take(Best)
                .ToList();

            // Sans cette information, l'appareil n'est pas soupçonné.
            IsWeak = used.Count > 0 && used.Average() < Weak;
        }
    }
}
