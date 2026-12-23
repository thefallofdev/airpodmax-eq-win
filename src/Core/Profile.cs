using System.Numerics;
using System.Text.Json.Serialization;

namespace AirpodMaxEq.Core;

/// <summary>Qs (bead widths) is null when every width is the default.</summary>
public sealed record Preset(string Name, double[] Gains, double[]? Qs = null);

/// <summary>Everything that shapes the sound. The app edits this; <see cref="EngineConfig"/> writes it out.</summary>
public sealed record Profile
{
    public const double MaxGain = 12, DefaultQ = 0.9;
    public static readonly double[] Frequencies = [32, 80, 200, 500, 1250, 3200, 8000, 16000];

    public double[] Gains { get; init; } = new double[Frequencies.Length];
    public double[] Qs { get; init; } = [.. Enumerable.Repeat(DefaultQ, Frequencies.Length)];
    public bool Correction { get; init; }
    public bool Crossfeed { get; init; }
    /// <summary>0 to 1.</summary>
    public double LowVolume { get; init; }
    /// <summary>-1 (left only) to 1 (right only).</summary>
    public double Balance { get; init; }

    public static readonly Preset[] BuiltIn =
    [
        new("Balanced", [0, 0, 0, 0, 0, 0, 0, 0]),
        new("Warm", [2.5, 3, 1.5, 0, -0.5, -1, -1.5, -1]),
        new("Clear", [-1, -1, -1.5, -0.5, 0.5, 2, 1.5, 1.5]),
        new("Night", [-3, -2.5, -1, 0, 1, 1, -1, -1.5]),
    ];

    /// <summary>
    /// oratory1990's measurement of the ORIGINAL AirPods Max, as published by AutoEq (MIT).
    /// No equivalent was available for AirPods Max 2 when this was written.
    /// </summary>
    public static readonly Filter[] CorrectionFilters =
    [
        new(FilterKind.LowShelf, 105, -3.0, 0.70), new(FilterKind.Peak, 7273, 3.6, 2.41),
        new(FilterKind.Peak, 218, -2.9, 1.41), new(FilterKind.Peak, 1031, -3.2, 0.99),
        new(FilterKind.Peak, 3185, 3.1, 0.56), new(FilterKind.HighShelf, 10000, -5.5, 0.70),
        new(FilterKind.Peak, 9508, 2.7, 2.20), new(FilterKind.Peak, 66, 0.6, 1.65),
        new(FilterKind.Peak, 4045, 2.1, 5.82), new(FilterKind.Peak, 4834, -1.8, 6.00),
    ];

    /// <summary>Only the user's own curve: what the beads on screen control.</summary>
    [JsonIgnore]
    public IEnumerable<Filter> UserFilters =>
        Frequencies.Select((f, i) => new Filter(FilterKind.Peak, f, Gains[i], Qs[i])).Where(f => f.Gain != 0);

    [JsonIgnore]
    public IEnumerable<Filter> AllFilters
    {
        get
        {
            var all = UserFilters;
            if (Correction) all = all.Concat(CorrectionFilters);
            if (LowVolume > 0)
                all = all.Append(new(FilterKind.LowShelf, 100, Math.Round(8 * LowVolume, 2), 0.7))
                         .Append(new(FilterKind.HighShelf, 9000, Math.Round(3 * LowVolume, 2), 0.7));
            return all;
        }
    }

    public static double Sum(IEnumerable<Filter> filters, double hz) => filters.Sum(f => f.ResponseDb(hz));

    /// <summary>How far everything must be turned down so that no boost can push the signal into clipping.</summary>
    [JsonIgnore]
    public double Preamp
    {
        get
        {
            var filters = AllFilters.ToArray();
            double peak = Dsp.Grid.Max(hz => Sum(filters, hz) + (Crossfeed ? Core.Crossfeed.WorstCaseDb(hz) : 0));
            return peak <= 0.005 ? 0 : -Math.Ceiling(peak * 10) / 10;
        }
    }

    /// <summary>Volume for "EQ off" so that it is as loud as "EQ on". Never above 0, so it cannot clip.</summary>
    [JsonIgnore]
    public double MatchedBypassGain
    {
        get
        {
            var filters = AllFilters.ToArray();
            double preamp = Preamp;
            return Math.Min(0, Math.Round(Dsp.LoudnessDb(hz => Sum(filters, hz) + preamp), 2));
        }
    }
}

/// <summary>
/// Sends a little low-passed sound to the opposite ear and removes the same amount from its own side,
/// so centred (mono) sound is left exactly as it was.
/// </summary>
public static class Crossfeed
{
    public const double Amount = 0.35, Cutoff = 700;

    public static (double b, double a1) LowPass(double sampleRate)
    {
        double w = Math.Tan(Math.PI * Cutoff / sampleRate);
        return (w / (1 + w), (w - 1) / (w + 1));
    }

    public static (Complex Direct, Complex Cross) Response(double hz, double sampleRate = 48000)
    {
        var (b, a1) = LowPass(sampleRate);
        var cross = Amount * Dsp.Evaluate(b, b, 0, 1, a1, 0, hz, sampleRate);
        return (1 - cross, cross);
    }

    public static double WorstCaseDb(double hz)
    {
        var (direct, cross) = Response(hz);
        return Dsp.ToDb(direct.Magnitude + cross.Magnitude);
    }
}
