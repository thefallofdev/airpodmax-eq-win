using System.Numerics;

namespace AirpodMaxEq.Core;

public enum FilterKind { Peak, LowShelf, HighShelf }

/// <summary>One EQ filter, using the same formulas (RBJ cookbook) as Equalizer APO.</summary>
public sealed record Filter(FilterKind Kind, double Frequency, double Gain, double Q)
{
    public double ResponseDb(double hz, double sampleRate = 48000)
    {
        if (Gain == 0) return 0;
        double a = Math.Pow(10, Gain / 40), w0 = 2 * Math.PI * Frequency / sampleRate;
        double cos = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * Q);
        double b0, b1, b2, a0, a1, a2;
        if (Kind == FilterKind.Peak)
        {
            (b0, b1, b2) = (1 + alpha * a, -2 * cos, 1 - alpha * a);
            (a0, a1, a2) = (1 + alpha / a, -2 * cos, 1 - alpha / a);
        }
        else
        {
            // A high shelf is a low shelf with the sign of the cosine terms flipped.
            double s = Kind == FilterKind.LowShelf ? 1 : -1, k = 2 * Math.Sqrt(a) * alpha;
            b0 = a * (a + 1 - s * (a - 1) * cos + k);
            b1 = s * 2 * a * (a - 1 - s * (a + 1) * cos);
            b2 = a * (a + 1 - s * (a - 1) * cos - k);
            a0 = a + 1 + s * (a - 1) * cos + k;
            a1 = -s * 2 * (a - 1 + s * (a + 1) * cos);
            a2 = a + 1 + s * (a - 1) * cos - k;
        }
        return Dsp.ToDb(Dsp.Evaluate(b0, b1, b2, a0, a1, a2, hz, sampleRate).Magnitude);
    }
}

public static class Dsp
{
    public static double ToDb(double linear) => 20 * Math.Log10(Math.Max(linear, 1e-9));
    public static double ToLinear(double db) => Math.Pow(10, db / 20);

    public static Complex Evaluate(double b0, double b1, double b2, double a0, double a1, double a2, double hz, double sampleRate)
    {
        var z = Complex.FromPolarCoordinates(1, -2 * Math.PI * hz / sampleRate);
        return (b0 + b1 * z + b2 * z * z) / (a0 + a1 * z + a2 * z * z);
    }

    /// <summary>Evenly spaced on a musical (logarithmic) scale, 20 Hz to 20 kHz.</summary>
    public static readonly double[] Grid =
        [.. Enumerable.Range(0, 481).Select(i => 20 * Math.Pow(1000, i / 480.0))];

    /// <summary>
    /// Average loudness change in dB for pink-noise-like material, with the ear weighting of ITU-R BS.1770.
    /// </summary>
    public static double LoudnessDb(Func<double, double> responseDb)
    {
        double sum = 0, reference = 0;
        foreach (double hz in Grid)
        {
            double k = Evaluate(1.53512485958697, -2.69169618940638, 1.19839281085285, 1, -1.69065929318241, 0.73248077421585, hz, 48000).Magnitude
                     * Evaluate(1, -2, 1, 1, -1.99004745483398, 0.99007225036621, hz, 48000).Magnitude;
            reference += k * k;
            sum += k * k * Math.Pow(10, responseDb(hz) / 10);
        }
        return 10 * Math.Log10(sum / reference);
    }
}
