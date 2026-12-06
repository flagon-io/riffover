using Riffover.Charts.Learn;

namespace Riffover.Tests.Learn;

/// <summary>Properties of the chart rules on a synthetic song.</summary>
public class ChartRulesTests
{
    /// <summary>
    /// 8th-note onsets with jitter, a melody that climbs and falls, accents on beats.
    /// </summary>
    internal static (double[] Beats, double[] Onsets, double[] Strengths, double[] Pitches) SyntheticSong(double bpm = 120, double seconds = 60, int seed = 0)
    {
        var rng = new Random(seed);
        double beat = 60.0 / bpm;
        var beats = NumpyCompat.Arange(0.5, seconds, beat);
        var eighths = NumpyCompat.Arange(0.5, seconds, beat / 2);
        double Normal(double sd)
        {
            double u1 = 1 - rng.NextDouble(), u2 = rng.NextDouble();
            return sd * Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
        }

        var onsets = eighths.Select(e => e + Normal(0.012)).ToArray();
        var strengths = eighths.Select(e => (Math.Abs(FloorMod(e - 0.5, beat)) < 1e-6 ? 1.0 : 0.5) + rng.NextDouble() * 0.2).ToArray();
        double[] scale = { 0, 2, 4, 5, 7, 9, 11, 12, 12, 11, 9, 7, 5, 4, 2, 0 };
        var pitches = eighths.Select((_, i) => 55 + scale[i % scale.Length]).ToArray();
        return (beats, onsets, strengths, pitches);
    }

    /// <summary>Python's float %, which takes the divisor's sign.</summary>
    internal static double FloorMod(double a, double b) => a - Math.Floor(a / b) * b;

    [Fact]
    public void Grid_levels_and_extension()
    {
        var (grid, levels) = ChartRules.BuildGrid(new[] { 1.0, 1.5, 2.0, 2.5 }, duration: 4.0);
        Assert.Equal(0.0, grid[0], 6); // extended back to 0
        Assert.True(grid[^1] >= 4.0 - 1e-9); // extended to the end
        int Nearest(double t) => Enumerable.Range(0, grid.Length).MinBy(i => Math.Abs(grid[i] - t));
        Assert.Equal(1, levels[Nearest(1.25)]); // 8th
        Assert.Equal(2, levels[Nearest(1.125)]); // 16th
        Assert.Equal(0, levels[Nearest(1.5)]); // beat
    }

    [Fact]
    public void Quantize_snaps_and_merges()
    {
        var (grid, levels) = ChartRules.BuildGrid(new[] { 0.0, 0.5, 1.0 }, duration: 1.0);
        var ev = ChartRules.Quantize(
            onsets: new[] { 0.012, 0.02, 0.26, 0.4 },
            strengths: new[] { 0.5, 0.9, 1.0, 1.0 },
            pitches: new[] { 60, 61, 62, 63.0 },
            grid,
            levels,
            tolerance: 0.03);
        // 0.012 and 0.02 both snap to 0.0 and merge, keeping the stronger (pitch 61).
        Assert.Equal(0.0, ev.T[0], 9);
        Assert.Equal(61, ev.Pitch[0]);
        Assert.Equal(0.25, ev.T[1], 9);
        // 0.4 is 0.025 from 0.375: within tolerance, a 16th.
        Assert.Equal(0.375, ev.T[2], 9);
        Assert.Equal(2, ev.Level[2]);
        Assert.Equal(3, ev.Count);
    }

    [Fact]
    public void Rising_melody_moves_right()
    {
        var lanes = ChartRules.AssignLanes(new[] { 50, 52, 54, 56, 58.0 });
        Assert.True(lanes.Zip(lanes.Skip(1)).All(p => p.Second > p.First), string.Join(",", lanes));
    }

    [Fact]
    public void Repeated_pitch_holds_lane()
    {
        var lanes = ChartRules.AssignLanes(new[] { 60, 60, 60, 64, 64.0 });
        Assert.Equal(lanes[0], lanes[1]);
        Assert.Equal(lanes[1], lanes[2]);
        Assert.Equal(lanes[3], lanes[4]);
        Assert.True(lanes[3] > lanes[2]);
    }

    [Fact]
    public void Lanes_stay_in_range_and_never_pin()
    {
        var lanes = ChartRules.AssignLanes(NumpyCompat.Arange(40, 80, 1.0));
        Assert.All(lanes, l => Assert.InRange(l, 0, 4));
        // A long climb shouldn't sit on orange forever.
        Assert.True(lanes.Count(l => l == 4) / (double)lanes.Length < 0.6);
    }

    [Fact]
    public void Nan_pitches_are_filled()
    {
        Assert.Equal(4, ChartRules.AssignLanes(new[] { double.NaN, 60, double.NaN, 62.0 }).Length);
        Assert.Equal(new[] { 61.0, 60, 60, 62 }, ChartRules.FillPitch(new[] { double.NaN, 60, double.NaN, 62.0 }));
        Assert.Equal(new[] { 60.0, 60.0 }, ChartRules.FillPitch(new[] { double.NaN, double.NaN }));
    }

    [Fact]
    public void Lanes_never_move_against_a_clear_pitch_move()
    {
        // A riff that climbs four steps, falls back, then climbs again: every move is a clear
        // interval, so no fret should go the opposite way, even at the edges of the neck.
        var pitch = new[] { 50, 52, 55, 57, 60, 50, 52, 55, 57, 60, 62, 64.0 };
        foreach (int nLanes in new[] { 3, 4, 5 })
        {
            var lanes = ChartRules.AssignLanes(pitch, nLanes);
            for (int i = 1; i < pitch.Length; i++)
            {
                int dl = Math.Sign(lanes[i] - lanes[i - 1]);
                Assert.True(dl == 0 || dl == Math.Sign(pitch[i] - pitch[i - 1]), $"{nLanes} lanes: {string.Join(",", lanes)}");
            }
        }
    }

    [Fact]
    public void Three_lanes_keep_the_movement_of_a_riff()
    {
        // Planned on three frets directly: a step up and back down still moves on easy.
        var lanes = ChartRules.AssignLanes(new[] { 55, 57, 55, 57, 55.0 }, 3);
        Assert.All(lanes, l => Assert.InRange(l, 0, 2));
        Assert.True(lanes[1] > lanes[0] && lanes[2] < lanes[1] && lanes[3] > lanes[2], string.Join(",", lanes));
    }

    [Fact]
    public void Only_repeats_whose_notes_line_up_are_copied()
    {
        var beats = Enumerable.Range(0, 17).Select(i => i * 0.5).ToArray(); // four bars of 4/4 at 120 BPM
        // Bar 0: quarter notes. Bar 1 repeats it note for note; bar 2 has a different rhythm.
        var t = new[] { 0.0, 0.5, 1.0, 1.5, 2.0, 2.5, 3.0, 3.5, 4.25, 4.75, 5.25 };
        var confirmed = ChartRules.ConfirmedRepeats(t, new[] { -1, 0, 0, -1 }, beats);
        Assert.Equal(new[] { -1, 0, -1, -1 }, confirmed);
    }

    private static (ChartRules.Events Events, Dictionary<string, List<ChartRules.NoteOut>> Notes) Song()
    {
        var (beats, onsets, strengths, pitches) = SyntheticSong();
        var (grid, levels) = ChartRules.BuildGrid(beats, 60.0);
        var events = ChartRules.Quantize(onsets, strengths, pitches, grid, levels);
        return (events, ChartRules.BuildChartNotes(events, beats, 60.0));
    }

    [Fact]
    public void Density_increases_with_difficulty()
    {
        var (_, notes) = Song();
        var counts = ChartRules.Difficulties.Select(d => notes[d.Name].Count).ToArray();
        Assert.Equal(counts.OrderBy(c => c), counts);
        Assert.True(counts[0] > 20);
    }

    [Fact]
    public void Min_gap_respected()
    {
        var (_, notes) = Song();
        foreach (var spec in ChartRules.Difficulties)
        {
            // A chord is one strum: its notes share a time.
            var t = notes[spec.Name].Select(n => n.T).Distinct().ToArray();
            for (int i = 1; i < t.Length; i++)
            {
                Assert.True(t[i] - t[i - 1] >= Math.Max(spec.MinGapSec, spec.MinGapBeats * 0.5) - 1e-6, spec.Name); // synthetic song: 0.5 s beats
            }
        }
    }

    [Fact]
    public void Lane_counts_respected()
    {
        var (_, notes) = Song();
        foreach (var spec in ChartRules.Difficulties)
        {
            Assert.All(notes[spec.Name], n => Assert.InRange(n.Lane, 0, spec.Lanes - 1));
        }
    }

    [Fact]
    public void Easy_is_on_the_beat()
    {
        var (_, notes) = Song();
        const double beat = 0.5;
        foreach (var n in notes["easy"])
        {
            double phase = FloorMod(n.T - 0.5, beat);
            Assert.True(Math.Min(phase, beat - phase) < 1e-6, n.ToString());
        }
    }

    [Fact]
    public void Sustains_on_long_gaps()
    {
        var lens = ChartRules.SustainLengths(new[] { 0.0, 0.5, 3.0 }, beatLen: 0.5, end: 4.0);
        Assert.Equal(0.0, lens[0]);
        Assert.True(lens[1] > 1.0); // 2.5 s gap
        Assert.True(lens[1] < 2.5);
        Assert.Equal(1.5, lens[1]); // min(2.5 * 0.6, 2.5 - 0.3)
    }

    [Fact]
    public void Select_prefers_coarse_levels_then_strength()
    {
        var ev = new ChartRules.Events(
            new[] { 0.0, 0.1, 0.2, 0.3 },
            new[] { 2, 0, 1, 0 },
            new[] { 9.0, 1.0, 5.0, 2.0 },
            new[] { 60.0, 60, 60, 60 });
        var spec = new ChartRules.DifficultySpec("x", MaxLevel: 2, MinStrengthPct: 0, MinGapBeats: 0, MinGapSec: 0.15, Lanes: 5);
        // Level-0 notes first (0.3 is stronger, then 0.1 is 0.2 away: both kept); 0.2 and 0.0 clash.
        Assert.Equal(new[] { 1, 3 }, ChartRules.Select(ev, spec));
    }

    [Fact]
    public void Envelope_compression_scales_to_the_995th_percentile()
    {
        var env = Enumerable.Range(0, 1000).Select(i => (double)i).ToArray();
        var data = ChartRules.CompressEnvelope(env);
        Assert.Equal(0, data[0]);
        Assert.Equal(255, data[^1]);
        Assert.All(data, v => Assert.InRange(v, 0, 255));
        Assert.Equal(new[] { 0, 0 }, ChartRules.CompressEnvelope(new[] { 0.0, 0.0 })); // all-zero: peak falls back to 1
        Assert.Empty(ChartRules.CompressEnvelope(Array.Empty<double>()));
    }

    [Fact]
    public void Build_chart_shape_and_offset()
    {
        var (beats, onsets, strengths, pitches) = SyntheticSong(seconds: 30);
        var analysis = new LearnAnalysis
        {
            Duration = 30.0,
            Bpm = 120.0,
            Beats = beats,
            Onsets = onsets,
            Strengths = strengths,
            Pitches = pitches,
            Envelope = Enumerable.Range(0, 2000).Select(i => Math.Abs(Math.Sin(i / 10.0))).ToArray(),
            EnvelopeRate = 86.1328,
        };
        var chart = ChartGenerator.BuildChart(analysis, "Song", "Band", songDuration: 40.0, startOffset: 10.0);
        Assert.Equal(10.0, chart.ChartStartSec);
        Assert.Equal(new[] { "easy", "medium", "hard", "expert" }.ToHashSet(), chart.Difficulties.Keys.ToHashSet());
        var expert = chart.Difficulties["expert"];
        Assert.True(expert[0].T >= 10.0);
        Assert.All(expert, n => Assert.True(n.T < 40.0));
        Assert.All(chart.Envelope.Data, v => Assert.InRange(v, 0, 255));
        Assert.Equal(40.0, chart.DurationSec);
    }

    [Fact]
    public void Chords_only_where_the_table_allows_and_never_two_notes_on_one_fret()
    {
        var (_, notes) = Song();
        foreach (var spec in ChartRules.Difficulties)
        {
            var groups = notes[spec.Name].GroupBy(n => n.T).ToList();
            Assert.All(groups, g => Assert.Equal(g.Count(), g.Select(n => n.Lane).Distinct().Count()));
            Assert.All(groups, g => Assert.True(g.Count() <= 2));
            if (ChartRules.ChordShare[spec.Name] == 0)
            {
                Assert.All(groups, g => Assert.Single(g));
            }
        }
    }

    [Fact]
    public void Ringing_notes_are_held_and_fading_ones_are_not()
    {
        const double rate = 100; // loudness frames per second
        var loud = Enumerable.Repeat(-10.0, 1000).ToArray();
        for (int f = 120; f < 200; f++)
        {
            loud[f] = -40; // the note at 1.0 s dies away after 0.2 s
        }

        var lens = ChartRules.SustainLengths(new[] { 0.0, 1.0, 2.0 }, 0.5, 3.0, loud, rate);
        Assert.True(lens[0] > 0.6); // rings until just before the next note
        Assert.True(lens[0] < 1.0);
        Assert.Equal(0, lens[1]); // fades too soon to be worth holding
    }

    [Fact]
    public void Repeated_bar_is_played_like_the_bar_it_repeats()
    {
        var beats = Enumerable.Range(0, 17).Select(i => i * 0.5).ToArray(); // four bars of 4/4 at 120 BPM
        var first = new List<ChartRules.NoteOut> { new(0.0, 0, 0), new(0.5, 2, 0), new(1.0, 4, 0.4), new(1.5, 1, 0) };
        var notes = first
            .Concat(new ChartRules.NoteOut[] { new(4.0, 3, 0), new(4.75, 3, 0), new(5.5, 0, 0) }) // bar 2: a different take
            .ToList();
        var source = new[] { -1, -1, 0, -1 }; // bar 2 repeats bar 0

        var outp = ChartRules.ApplyRepeats(notes, source, beats);

        var bar2 = outp.Where(n => n.T >= 4.0 && n.T < 6.0).ToList();
        Assert.Equal(first.Select(n => (n.T + 4.0, n.Lane, n.Len)), bar2.Select(n => (n.T, n.Lane, n.Len)));
        Assert.Equal(first, outp.Where(n => n.T < 2.0));
    }
}
