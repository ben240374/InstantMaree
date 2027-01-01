using Android.Content;
using Android.Hardware;
using Android.Runtime;
using InstantMaree.Core;

namespace InstantMaree.App;

/// <summary>Accéléromètre : dit si l'appareil est posé, parfaitement immobile.</summary>
public sealed class MotionReceiver : Java.Lang.Object, ISensorEventListener
{
    private readonly SensorManager? _manager =
        (SensorManager?)Android.App.Application.Context.GetSystemService(Context.SensorService);

    private readonly StillnessDetector _detector = new();

    public bool IsStill => _detector.IsStill;

    public void Start()
    {
        _detector.Reset();

        if (_manager?.GetDefaultSensor(SensorType.Accelerometer) is { } sensor)
        {
            _manager.RegisterListener(this, sensor, SensorDelay.Ui);
        }
    }

    public void Stop() => _manager?.UnregisterListener(this);

    public void OnSensorChanged(SensorEvent? e)
    {
        if (e?.Values is { Count: >= 3 } values)
        {
            _detector.Add(TimeSpan.FromTicks(e.Timestamp / 100), values[0], values[1], values[2]);
        }
    }

    public void OnAccuracyChanged(Sensor? sensor, [GeneratedEnum] SensorStatus accuracy)
    {
    }
}
