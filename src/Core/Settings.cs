using System.Text.Json;

namespace AirpodMaxEq.Core;

public sealed record Settings
{
    public bool Enabled { get; init; } = true;
    public Profile Profile { get; init; } = new();
    public List<Preset> Saved { get; init; } = [];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) is { } s)
                return s.Sanitised();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Keep a damaged file for the user instead of overwriting it.
            try { File.Copy(path, path + ".damaged", true); } catch (IOException) { }
        }
        return new();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, Json));
        File.Move(path + ".tmp", path, true);
    }

    /// <summary>Hand-edited values are brought back into a safe range before they reach anyone's ears.</summary>
    private Settings Sanitised()
    {
        var p = Profile ?? new();
        return this with
        {
            Profile = p with
            {
                Gains = Fit(p.Gains, -Core.Profile.MaxGain, Core.Profile.MaxGain, 0),
                Qs = Fit(p.Qs, 0.3, 6, Core.Profile.DefaultQ),
                LowVolume = Clamp(p.LowVolume, 0, 1),
                Balance = Clamp(p.Balance, -1, 1),
            },
            Saved = [.. (Saved ?? []).Where(x => !string.IsNullOrWhiteSpace(x?.Name))
                .Select(x => x with { Gains = Fit(x.Gains, -Core.Profile.MaxGain, Core.Profile.MaxGain, 0), Qs = x.Qs is null ? null : Fit(x.Qs, 0.3, 6, Core.Profile.DefaultQ) })],
        };
    }

    private static double Clamp(double v, double min, double max) => double.IsFinite(v) ? Math.Clamp(v, min, max) : 0;

    private static double[] Fit(double[]? v, double min, double max, double fallback) =>
        [.. Core.Profile.Frequencies.Select((_, i) => i < (v?.Length ?? 0) && double.IsFinite(v![i]) ? Math.Clamp(v[i], min, max) : fallback)];
}
