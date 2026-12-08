using Riffover.Charts.Learn;
using Xunit.Abstractions;

namespace Riffover.Tests.Learn;

/// <summary>
/// The drum charter against the synthetic songs, whose kicks, snares and hats land at known
/// times (kick on 1 and 3, snare on 2 and 4, hats on 8ths, a drumless break every 8 bars).
/// </summary>
public sealed class DrumCharterTests(ITestOutputHelper output)
{
    private static (double[] Kicks, double[] Snares) Truth(SongSpec spec)
    {
        var beat = 60.0 / spec.Bpm;
        var t0 = spec.QuietIntroSec > 0 ? spec.QuietIntroSec : 0.4;
        var kicks = new List<double>();
        var snares = new List<double>();
        var i = 0;
        for (var tb = t0; tb < spec.Seconds - 0.3; tb += beat, i++)
        {
            if (i / 4 % 8 == 7)
            {
                continue;
            }

            var inBar = i % 4;
            if (spec.HalfTime ? inBar == 0 : inBar is 0 or 2)
            {
                kicks.Add(tb + spec.StartOffsetSec);
            }

            if (spec.HalfTime ? inBar == 2 : inBar is 1 or 3)
            {
                snares.Add(tb + spec.StartOffsetSec);
            }
        }

        return (kicks.ToArray(), snares.ToArray());
    }

    private static double Matched(IEnumerable<double> found, double[] truth, double tol = 0.07) =>
        found.Count(t => truth.Any(x => Math.Abs(x - t) <= tol));

    private static ChartJson Chart(SongSpec spec) =>
        ChartGenerator.Generate(SyntheticSongs.Render(spec), spec.SampleRate, spec.Name, "Tests", spec.SongDurationSec, spec.StartOffsetSec);

    [Theory]
    [InlineData("pop120")]
    [InlineData("rock150")]
    [InlineData("ballad92")]
    public void Expert_finds_the_kick_and_snare(string name)
    {
        var spec = SyntheticSongs.Fixtures.Single(f => f.Name == name);
        var chart = Chart(spec);
        var (kicks, snares) = Truth(spec);
        var expert = chart.Drums["expert"];
        var k = expert.Where(n => n.Lane == DrumCharter.Kick).Select(n => n.T).ToArray();
        var s = expert.Where(n => n.Lane == DrumCharter.Red).Select(n => n.T).ToArray();
        var kickRecall = Matched(kicks, k) / kicks.Length;
        var kickPrecision = k.Length == 0 ? 0 : Matched(k, kicks) / k.Length;
        var snareRecall = Matched(snares, s) / snares.Length;
        var snarePrecision = s.Length == 0 ? 0 : Matched(s, snares) / s.Length;
        output.WriteLine($"{name}: kick recall {kickRecall:P0} precision {kickPrecision:P0} ({k.Length}/{kicks.Length}); " +
                         $"snare recall {snareRecall:P0} precision {snarePrecision:P0} ({s.Length}/{snares.Length}); " +
                         $"lanes {string.Join(" ", Enumerable.Range(0, 5).Select(l => expert.Count(n => n.Lane == l)))}");

        Assert.True(kickRecall >= 0.7, $"kick recall {kickRecall:P0}");
        Assert.True(kickPrecision >= 0.6, $"kick precision {kickPrecision:P0}");
        Assert.True(snareRecall >= 0.7, $"snare recall {snareRecall:P0}");
        Assert.True(snarePrecision >= 0.9, $"snare precision {snarePrecision:P0}");
        Assert.Contains(expert, n => n.Lane == DrumCharter.Yellow);
    }

    [Fact]
    public void Every_backbeat_snare_counts_on_easy_however_soft_and_soft_ones_elsewhere_dont()
    {
        // 64 beats at 120 BPM: kick on the even beats, a snare on every odd one (the backbeat), half of them soft
        // (under easy's strength floor), and a softer rise in the snare band on every even beat (guitar noise).
        var beats = Enumerable.Range(0, 64).Select(b => 1 + b * 0.5).ToArray();
        var hits = new List<DrumHit>();
        for (var b = 0; b < beats.Length; b++)
        {
            if (b % 2 == 0)
            {
                hits.Add(new DrumHit(beats[b], DrumKind.Kick, 0.9, 10));
                hits.Add(new DrumHit(beats[b], DrumKind.Snare, 0.1));
            }
            else
            {
                hits.Add(new DrumHit(beats[b], DrumKind.Snare, b % 4 == 1 ? 0.05 : 0.9));
            }
        }

        var easy = DrumCharter.Build(hits, beats, beats[^1] + 1)["easy"];
        var snares = easy.Where(n => n.Lane == DrumCharter.Red).Select(n => n.T).ToArray();
        var backbeat = beats.Where((_, b) => b % 2 == 1).ToArray();
        output.WriteLine($"{snares.Length} snares, {backbeat.Length} on the backbeat");
        Assert.Equal(backbeat.Length, Matched(backbeat, snares, 0.001));
        Assert.Equal(backbeat.Length, snares.Length);
    }

    [Fact]
    public void Easier_difficulties_have_fewer_notes_and_no_more_than_one_pad_at_once_on_easy()
    {
        var spec = SyntheticSongs.Fixtures.Single(f => f.Name == "pop120");
        var drums = Chart(spec).Drums;
        var counts = new[] { "easy", "medium", "hard", "expert" }.Select(d => drums[d].Count).ToArray();
        output.WriteLine(string.Join(" / ", counts));
        Assert.True(counts[0] > 0);
        for (var i = 1; i < counts.Length; i++)
        {
            Assert.True(counts[i - 1] <= counts[i], $"{string.Join(" / ", counts)}");
        }

        Assert.All(drums["easy"].Where(n => n.Lane != DrumCharter.Kick).GroupBy(n => n.T), g => Assert.Single(g));
        Assert.All(drums.Values.SelectMany(v => v), n => Assert.Equal(0, n.Len));
    }
}
