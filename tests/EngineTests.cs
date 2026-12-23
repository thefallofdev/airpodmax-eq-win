using System.Diagnostics;
using System.Numerics;
using AirpodMaxEq.Core;
using Xunit;

/// <summary>
/// Plays test tones through the real, installed Equalizer APO (its offline Benchmark tool, so nothing is heard)
/// and compares the result with our own maths. Opt in with MAXEQ_ENGINE_TEST=1: it briefly replaces the live
/// engine settings and puts them back afterwards.
/// </summary>
public sealed class EngineTests
{
    private const string Install = @"C:\Program Files\EqualizerAPO";
    private const int Length = 65536;

    public static TheoryData<string> Cases => ["bands", "correction", "crossfeed", "everything", "bypass", "off", "other device"];

    [Theory, MemberData(nameof(Cases))]
    public void Engine_output_matches_our_maths(string name)
    {
        if (Environment.GetEnvironmentVariable("MAXEQ_ENGINE_TEST") != "1") return;

        var all = new Profile { Gains = [4, -3, 2, 0, 5, -6, 3, 2], Correction = true, Crossfeed = true, LowVolume = 0.5, Balance = 0.2 };
        var (profile, mode, device) = name switch
        {
            "bands" => (new Profile { Gains = all.Gains }, Mode.On, "AirPods Max USB Audio"),
            "correction" => (new Profile { Correction = true }, Mode.On, "AirPods Max USB Audio"),
            "crossfeed" => (new Profile { Crossfeed = true }, Mode.On, "AirPods Max USB Audio"),
            "everything" => (all, Mode.On, "AirPods Max USB Audio"),
            "bypass" => (all, Mode.MatchedBypass, "AirPods Max USB Audio"),
            "off" => (all, Mode.Off, "AirPods Max USB Audio"),
            _ => (all, Mode.On, "Some Other Speakers"),
        };

        // The sound is only in the left channel, which also shows what crosses to the right.
        var (left, right) = Render(profile, mode, device);
        var filters = profile.AllFilters.ToArray();
        foreach (double hz in Tones)
        {
            double eq = mode == Mode.On ? Profile.Sum(filters, hz) + profile.Preamp : mode == Mode.Off ? 0 : profile.MatchedBypassGain;
            double wantLeft = eq, wantRight = -200;
            if (mode == Mode.On && profile.Crossfeed)
            {
                var (direct, cross) = Crossfeed.Response(hz);
                (wantLeft, wantRight) = (eq + Dsp.ToDb(direct.Magnitude), eq + Dsp.ToDb(cross.Magnitude));
            }
            if (mode != Mode.Off && profile.Balance > 0) wantLeft += Dsp.ToDb(1 - profile.Balance);
            if (name == "other device") (wantLeft, wantRight) = (0, -200);

            Assert.Equal(wantLeft, Level(left, hz), 0.1);
            if (wantRight > -100) Assert.Equal(wantRight, Level(right, hz), 0.1);
            else Assert.True(Level(right, hz) < -60);
        }
    }

    private static readonly double[] Tones = [30, 80, 200, 500, 1000, 1250, 3200, 5000, 8000, 12000, 16000];

    // All test tones together, then silence so that every filter has time to ring out. An impulse would be
    // simpler, but the Benchmark tool writes 16-bit files and rounds its quiet tail away.
    private static readonly float[] Input = [.. Enumerable.Range(0, Length).Select(i => i >= Length * 3 / 4 ? 0
        : (float)Tones.Select((hz, n) => 0.045 * Math.Sin(2 * Math.PI * hz * i / 48000 + n * n)).Sum())];

    private static double Level(float[] signal, double hz) => Dsp.ToDb(Spectrum(signal, hz) / Spectrum(Input, hz));

    private static double Spectrum(float[] signal, double hz)
    {
        Complex sum = 0;
        for (int i = 0; i < signal.Length; i++) sum += signal[i] * Complex.FromPolarCoordinates(1, -2 * Math.PI * hz * i / 48000);
        return sum.Magnitude;
    }

    private static (float[], float[]) Render(Profile profile, Mode mode, string device)
    {
        string config = Path.Combine(Install, "config"), temp = Directory.CreateTempSubdirectory("maxeq-engine").FullName;
        string[] touched = [Path.Combine(config, "config.txt"), Path.Combine(config, EngineConfig.FileName), Path.Combine(config, EngineConfig.BackupName)];
        var saved = touched.Select(f => File.Exists(f) ? File.ReadAllBytes(f) : null).ToArray();
        try
        {
            EngineConfig.Write(config, profile, mode);
            string input = Path.Combine(temp, "in.wav"), output = Path.Combine(temp, "out.wav");
            using (var w = new BinaryWriter(File.Create(input)))
            {
                int bytes = Length * 8;
                w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)3); w.Write((short)2);
                w.Write(48000); w.Write(48000 * 8); w.Write((short)8); w.Write((short)32); w.Write("data"u8); w.Write(bytes);
                for (int i = 0; i < Length; i++) { w.Write(Input[i]); w.Write(0f); }
            }
            var start = new ProcessStartInfo(Path.Combine(Install, "Benchmark.exe"),
                ["-i", input, "-o", output, "--devicename", device, "--connectionname", "Headphones", "--nopause"])
                { RedirectStandardOutput = true, RedirectStandardError = true };
            using var process = Process.Start(start)!;
            var log = process.StandardOutput.ReadToEndAsync();
            Assert.True(process.WaitForExit(20000), "Benchmark did not finish");
            Assert.True(File.Exists(output), log.Result);
            return ReadFloatWav(File.ReadAllBytes(output));
        }
        finally
        {
            foreach (var (file, bytes) in touched.Zip(saved))
                EngineConfig.Retry(() => { if (bytes is null) File.Delete(file); else File.WriteAllBytes(file, bytes); });
            Directory.Delete(temp, true);
        }
    }

    private static (float[], float[]) ReadFloatWav(byte[] b)
    {
        int at = 12, bits = 0;
        while (true)
        {
            string id = System.Text.Encoding.ASCII.GetString(b, at, 4);
            int size = BitConverter.ToInt32(b, at + 4);
            if (id == "fmt ") bits = BitConverter.ToInt16(b, at + 22);
            if (id == "data")
            {
                Assert.Contains(bits, new[] { 16, 24, 32 });
                int step = bits / 8, frames = Math.Min(size, b.Length - at - 8) / (2 * step);
                float Sample(int i)
                {
                    int p = at + 8 + i * step;
                    return bits == 32 ? BitConverter.ToSingle(b, p) : bits == 16 ? BitConverter.ToInt16(b, p) / 32768f
                        : ((b[p] << 8 | b[p + 1] << 16 | b[p + 2] << 24) >> 8) / 8388608f;
                }
                return ([.. Enumerable.Range(0, frames).Select(i => Sample(2 * i))], [.. Enumerable.Range(0, frames).Select(i => Sample(2 * i + 1))]);
            }
            at += 8 + size + (size & 1);
        }
    }
}
