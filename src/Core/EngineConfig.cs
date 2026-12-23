using System.Globalization;
using System.Text;

namespace AirpodMaxEq.Core;

public enum Mode { On, Off, MatchedBypass }

/// <summary>Turns a profile into Equalizer APO's text format and connects it to config.txt.</summary>
public static class EngineConfig
{
    public const string FileName = "airpodmax-eq-win.txt";
    public const string BackupName = "config.before-airpodmax-eq-win.txt";
    /// <summary>Matches USB-C and Bluetooth, since both names contain these words.</summary>
    public const string DevicePattern = "AirPods Max";
    private const string IncludeLine = "Include: " + FileName;

    public static string Build(Profile p, Mode mode)
    {
        var s = new StringBuilder();
        void Line(FormattableString text) => s.Append(text.ToString(CultureInfo.InvariantCulture)).Append("\r\n");

        Line($"# Written by airpodmax-eq-win. Changes made here are overwritten.");
        if (mode == Mode.Off) return s.ToString();

        Line($"Device: {DevicePattern}");
        if (mode == Mode.MatchedBypass)
        {
            Line($"Preamp: {p.MatchedBypassGain:0.##} dB");
        }
        else
        {
            Line($"Preamp: {p.Preamp:0.##} dB");
            foreach (var f in p.AllFilters)
            {
                string kind = f.Kind switch { FilterKind.Peak => "PK", FilterKind.LowShelf => "LSC", _ => "HSC" };
                Line($"Filter: ON {kind} Fc {f.Frequency:0.##} Hz Gain {f.Gain:0.##} dB Q {f.Q:0.###}");
            }
            if (p.Crossfeed)
            {
                // Calculated by the engine, so it stays right at any sample rate.
                Line($"Eval: xw = tan(pi * {Crossfeed.Cutoff} / sampleRate)");
                Line($"Eval: xb = xw / (1 + xw)");
                Line($"Eval: xa = (xw - 1) / (xw + 1)");
                Line($"Eval: xd0 = 1 - {Crossfeed.Amount} * xb");
                Line($"Eval: xd1 = xa - {Crossfeed.Amount} * xb");
                Line($"Copy: XL=L XR=R");
                Line($"Channel: XL XR");
                Line($"Filter: ON IIR Order 1 Coefficients `xb` `xb` 1 `xa`");
                Line($"Channel: L R");
                Line($"Filter: ON IIR Order 1 Coefficients `xd0` `xd1` 1 `xa`");
                Line($"Copy: L=L+{Crossfeed.Amount}*XR R=R+{Crossfeed.Amount}*XL");
                Line($"Channel: all");
            }
        }
        // Balance is about the listener, not the EQ, so it stays in place during a comparison.
        if (Math.Abs(p.Balance) >= 0.005)
        {
            string quieter = p.Balance > 0 ? "L" : "R";
            Line($"Copy: {quieter}={1 - Math.Abs(p.Balance):0.###}*{quieter}");
        }
        Line($"Device: all");
        return s.ToString();
    }

    public static void Write(string configFolder, Profile profile, Mode mode)
    {
        string path = Path.Combine(configFolder, FileName), text = Build(profile, mode);
        Retry(() => { if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text); });
        Retry(() => Connect(configFolder));
    }

    /// <summary>The engine opens the file for a moment after each change, which can collide with the next write.</summary>
    public static void Retry(Action action)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { action(); return; }
            catch (IOException) when (attempt < 15) { Thread.Sleep(10); }
        }
    }

    /// <summary>
    /// Adds our file to config.txt once. The user's own lines are kept; only the engine's untouched demo
    /// settings are switched off, because they would colour the sound. The original is backed up first.
    /// </summary>
    public static void Connect(string configFolder)
    {
        string path = Path.Combine(configFolder, "config.txt");
        string old = File.Exists(path) ? File.ReadAllText(path) : "";
        if (old.Split('\n').Any(l => l.Trim().Equals(IncludeLine, StringComparison.OrdinalIgnoreCase))) return;

        string backup = Path.Combine(configFolder, BackupName);
        if (File.Exists(path) && !File.Exists(backup)) File.Copy(path, backup);

        string kept = IsStock(old)
            ? string.Join("\r\n", old.Trim().Split('\n').Select(l => "# " + l.Trim())) + "\r\n"
            : old.TrimEnd() is { Length: > 0 } own ? own + "\r\nDevice: all\r\nChannel: all\r\n" : "";
        File.WriteAllText(path, kept + IncludeLine + "\r\n");
    }

    private static bool IsStock(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
        return lines.Length == 3 && lines[0] == "Preamp: -6 dB" && lines[1] == "Include: example.txt"
            && lines[2].StartsWith("GraphicEQ: 25 0; 40 0;") && lines[2].Split(';').All(b => b.TrimEnd().EndsWith(" 0"));
    }
}
