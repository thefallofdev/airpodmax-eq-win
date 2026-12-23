using AirpodMaxEq.Core;
using Xunit;

public sealed class CoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("maxeq").FullName;
    public void Dispose() => Directory.Delete(_dir, true);

    private const string Stock = "Preamp: -6 dB\r\nInclude: example.txt\r\nGraphicEQ: 25 0; 40 0; 63 0; 100 0; 16000 0\r\n";
    private string Config => Path.Combine(_dir, "config.txt");
    private static Profile Loud => new() { Gains = [12, 12, 0, 0, 6, 0, 0, 12], Correction = true, Crossfeed = true, LowVolume = 1 };

    [Theory]
    [InlineData(FilterKind.Peak, 1000, 6)]
    [InlineData(FilterKind.LowShelf, 10, 6)]
    [InlineData(FilterKind.LowShelf, 20000, 0)]
    [InlineData(FilterKind.HighShelf, 10, 0)]
    [InlineData(FilterKind.HighShelf, 20000, 6)]
    public void Filters_reach_their_gain_in_the_right_place(FilterKind kind, double hz, double expected) =>
        Assert.Equal(expected, new Filter(kind, 1000, 6, 0.7).ResponseDb(hz), 0.1);

    [Fact]
    public void Correction_preamp_agrees_with_the_published_value() =>
        Assert.Equal(-4.7, new Profile { Correction = true }.Preamp, 0.25);

    [Fact]
    public void Nothing_can_exceed_full_scale()
    {
        var filters = Loud.AllFilters.ToArray();
        Assert.All(Dsp.Grid, hz => Assert.True(Profile.Sum(filters, hz) + Crossfeed.WorstCaseDb(hz) + Loud.Preamp <= 0));
        Assert.All(Profile.BuiltIn, p => Assert.True(new Profile { Gains = p.Gains }.Preamp <= 0));
    }

    [Fact]
    public void Flat_profile_changes_nothing()
    {
        Assert.Equal(0, new Profile().Preamp);
        Assert.Equal(0, new Profile().MatchedBypassGain);
        Assert.DoesNotContain("Filter", EngineConfig.Build(new(), Mode.On));
    }

    [Fact]
    public void Compare_is_loudness_matched_and_never_boosts()
    {
        Assert.InRange(Loud.MatchedBypassGain, -30, 0);
        // The same cut everywhere must be measured as exactly that cut.
        Assert.Equal(-5, Dsp.LoudnessDb(_ => -5), 6);
        Assert.DoesNotContain("Filter", EngineConfig.Build(Loud, Mode.MatchedBypass));
    }

    [Fact]
    public void Crossfeed_leaves_mono_untouched() => Assert.All(Dsp.Grid, hz =>
    {
        var (direct, cross) = Crossfeed.Response(hz);
        Assert.Equal(1, (direct + cross).Magnitude, 9);
    });

    [Fact]
    public void Config_only_targets_the_headphones_and_uses_dots_in_any_language()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.CreateSpecificCulture("de-DE");
            var lines = EngineConfig.Build(Loud with { Balance = 0.25 }, Mode.On).Split("\r\n");
            Assert.Equal("Device: AirPods Max", lines[1]);
            Assert.Equal("Device: all", lines[^2]);
            Assert.Contains("Copy: L=0.75*L", lines);
            Assert.DoesNotContain(lines, l => l.Contains(','));
        }
        finally { Thread.CurrentThread.CurrentCulture = before; }
    }

    [Fact]
    public void Stock_demo_settings_are_switched_off_and_backed_up()
    {
        File.WriteAllText(Config, Stock);
        EngineConfig.Write(_dir, new(), Mode.On);
        EngineConfig.Write(_dir, Loud, Mode.On);
        var active = File.ReadAllLines(Config).Where(l => !l.StartsWith('#'));
        Assert.Equal(["Include: airpodmax-eq-win.txt"], active);
        Assert.Equal(Stock, File.ReadAllText(Path.Combine(_dir, EngineConfig.BackupName)));
    }

    [Fact]
    public async Task Writing_waits_while_the_engine_is_reading()
    {
        EngineConfig.Write(_dir, new(), Mode.On);
        var reader = File.Open(Path.Combine(_dir, EngineConfig.FileName), FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Delay(40).ContinueWith(_ => reader.Dispose());
        EngineConfig.Write(_dir, Loud, Mode.On);
        await release;
        Assert.Equal(EngineConfig.Build(Loud, Mode.On), File.ReadAllText(Path.Combine(_dir, EngineConfig.FileName)));
    }

    [Fact]
    public void Users_own_config_is_kept()
    {
        File.WriteAllText(Config, "Preamp: -3 dB\r\nInclude: mine.txt\r\n");
        EngineConfig.Connect(_dir);
        Assert.StartsWith("Preamp: -3 dB\r\nInclude: mine.txt\r\n", File.ReadAllText(Config));
        Assert.EndsWith("Include: airpodmax-eq-win.txt\r\n", File.ReadAllText(Config));
    }

    [Fact]
    public void Settings_round_trip_and_unsafe_values_are_limited()
    {
        string path = Path.Combine(_dir, "s", "settings.json");
        new Settings { Enabled = false, Profile = Loud, Saved = [new("Mine", [1, 2, 3, 4, 5, 6, 7, 8])] }.Save(path);
        var s = Settings.Load(path);
        Assert.False(s.Enabled);
        Assert.Equal(Loud.Gains, s.Profile.Gains);
        Assert.Equal("Mine", s.Saved.Single().Name);

        File.WriteAllText(path, """{"Profile":{"Gains":[99],"Qs":null,"LowVolume":7},"Saved":null}""");
        s = Settings.Load(path);
        Assert.Equal([12, 0, 0, 0, 0, 0, 0, 0], s.Profile.Gains);
        Assert.Equal(1, s.Profile.LowVolume);

        File.WriteAllText(path, "not json");
        Assert.True(Settings.Load(path).Enabled);
        Assert.True(File.Exists(path + ".damaged"));
    }
}
