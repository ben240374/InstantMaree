using Android.Content;
using Android.Hardware;
using Android.OS;
using Android.Runtime;
using InstantMaree.Core;

namespace InstantMaree.App;

/// <summary>
/// Boussole de l'appareil, dix mesures par seconde au plus. Android y combine le champ
/// magnétique, la pesanteur et, s'il existe, le gyroscope.
/// </summary>
public sealed class CompassReceiver : Java.Lang.Object, ISensorEventListener
{
    private const long Interval = 100;

    private readonly SensorManager? _manager =
        (SensorManager?)Android.App.Application.Context.GetSystemService(Context.SensorService);

    private readonly float[] _matrix = new float[9];
    private readonly float[] _vector = new float[4];
    private float _declination;
    private long _last;

    /// <summary>Direction en degrés depuis le nord géographique, celui de la carte.</summary>
    public event Action<double>? Turned;

    /// <summary>Faux si l'appareil n'a pas de boussole.</summary>
    public bool Start()
    {
        var sensor = _manager?.GetDefaultSensor(SensorType.RotationVector)
            ?? _manager?.GetDefaultSensor(SensorType.GeomagneticRotationVector);
        return sensor is not null && _manager!.RegisterListener(this, sensor, SensorDelay.Ui);
    }

    public void Stop() => _manager?.UnregisterListener(this);

    /// <summary>L'écart entre nord magnétique et nord géographique dépend de l'endroit.</summary>
    public void Locate(double latitude, double longitude)
    {
        using var field = new GeomagneticField((float)latitude, (float)longitude, 0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _declination = field.Declination;
    }

    public void OnSensorChanged(SensorEvent? e)
    {
        var now = SystemClock.ElapsedRealtime();

        if (e?.Values is not { Count: >= 3 } values || now - _last < Interval)
        {
            return;
        }

        _last = now;

        // Certains appareils donnent cinq valeurs, que d'anciens Android refusent : quatre suffisent.
        for (var i = 0; i < 3; i++)
        {
            _vector[i] = values[i];
        }

        _vector[3] = values.Count > 3
            ? values[3]
            : MathF.Sqrt(MathF.Max(0, 1 - _vector[0] * _vector[0] - _vector[1] * _vector[1] - _vector[2] * _vector[2]));
        SensorManager.GetRotationMatrixFromVector(_matrix, _vector);

        var turns = DeviceDisplay.Current.MainDisplayInfo.Rotation switch
        {
            DisplayRotation.Rotation90 => 1,
            DisplayRotation.Rotation180 => 2,
            DisplayRotation.Rotation270 => 3,
            _ => 0,
        };

        if (DeviceCompass.Heading(_matrix, turns) is { } heading)
        {
            Turned?.Invoke((heading + _declination + 360) % 360);
        }
    }

    public void OnAccuracyChanged(Sensor? sensor, [GeneratedEnum] SensorStatus accuracy)
    {
    }
}
