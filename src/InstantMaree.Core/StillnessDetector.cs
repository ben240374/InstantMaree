namespace InstantMaree.Core;

/// <summary>
/// Reconnaît un téléphone posé, d'après l'accéléromètre. En main, en voiture ou sur l'eau, il reste
/// toujours un tremblement ou un balancement bien plus grand que le bruit du capteur.
/// </summary>
public sealed class StillnessDetector
{
    /// <summary>En m/s² ; posé, on mesure 0,01 à 0,03.</summary>
    private const double Quiet = 0.05;

    private static readonly TimeSpan Window = TimeSpan.FromSeconds(3);
    private const int LeastSamples = 10;

    private readonly Queue<(TimeSpan Time, double X, double Y, double Z)> _samples = [];

    public bool IsStill { get; private set; }

    public void Add(TimeSpan time, double x, double y, double z)
    {
        _samples.Enqueue((time, x, y, z));

        while (time - _samples.Peek().Time > Window)
        {
            _samples.Dequeue();
        }

        IsStill = _samples.Count >= LeastSamples
            && time - _samples.Peek().Time > Window / 2
            && Math.Sqrt(Variance(s => s.X) + Variance(s => s.Y) + Variance(s => s.Z)) < Quiet;
    }

    public void Reset()
    {
        _samples.Clear();
        IsStill = false;
    }

    private double Variance(Func<(TimeSpan Time, double X, double Y, double Z), double> axis)
    {
        var mean = _samples.Average(axis);
        return _samples.Average(s => (axis(s) - mean) * (axis(s) - mean));
    }
}
