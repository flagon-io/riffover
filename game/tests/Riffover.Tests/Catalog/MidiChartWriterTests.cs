using Riffover.Charts;
using Riffover.Charts.Learn;
using Riffover.Tests.Learn;

namespace Riffover.Tests.Catalog;

/// <summary>
/// tools/chartgen charts catalog songs with the charter and writes notes.mid with
/// <see cref="MidiChartWriter"/>; the game reads it back with <see cref="MidiChart"/>. Whatever the
/// charter placed must come back unchanged.
/// </summary>
public class MidiChartWriterTests
{
    private const double Tolerance = 0.0015; // seconds: a tick is about 0.5 ms; times are rounded to 1 ms

    private static void AssertSameNotes(ChartJson made, Chart back)
    {
        var guitar = back.Parts[Chart.Key(Instrument.Guitar)];
        foreach (var (name, notes) in made.Difficulties.Where(d => d.Value.Count > 0))
        {
            var expected = notes.OrderBy(n => n.T).ThenBy(n => n.Lane).ToList();
            var actual = guitar[name];
            Assert.Equal(expected.Count, actual.Count);
            for (var i = 0; i < expected.Count; i++)
            {
                Assert.Equal(expected[i].Lane, actual[i].Lane);
                Assert.InRange(actual[i].T - expected[i].T, -Tolerance, Tolerance);
                Assert.Equal(expected[i].Len > 0, actual[i].Len > 0);
                if (expected[i].Len > 0)
                {
                    Assert.InRange(actual[i].Len - expected[i].Len, -2 * Tolerance, 2 * Tolerance);
                }
            }
        }
    }

    [Fact]
    public void Notes_chords_and_sustains_survive_an_uneven_beat_grid()
    {
        // The grid starts late and drifts: 0.62 s, then beats from 0.48 s to 0.52 s long.
        var beats = new List<double> { 0.62 };
        for (var i = 1; i < 40; i++)
        {
            beats.Add(Math.Round(beats[^1] + 0.48 + 0.04 * (i % 3) / 2, 3));
        }

        var made = new ChartJson
        {
            Title = "Test",
            Beats = beats.ToArray(),
            Difficulties = new()
            {
                ["easy"] = new() { new(0.62, 0, 0), new(1.62, 2, 0.75), new(5.0, 4, 0) },
                ["medium"] = new() { new(0.1, 1, 0), new(0.62, 0, 0), new(0.62, 2, 0), new(1.111, 3, 0.4) },
                ["hard"] = new() { new(2.0, 1, 0), new(2.25, 1, 0), new(2.5, 1, 0.6), new(3.2, 1, 0) },
                // Past the last beat: the last tempo carries on.
                ["expert"] = new() { new(3.0, 0, 0), new(3.0, 1, 0), new(3.0, 4, 1.2), new(25.0, 2, 0), new(26.4, 3, 0.9) },
            },
        };

        var back = MidiChart.Read(MidiChartWriter.Write(made, "riffover-learn-cs 1.4.0"), "Test", "Artist", 30);

        AssertSameNotes(made, back);
        // The beat grid comes back too (plus the beat laid before it, at 0 s).
        foreach (var b in beats)
        {
            Assert.Contains(back.Beats, x => Math.Abs(x - b) < Tolerance);
        }

        Assert.Equal(0, back.Beats[0]);
    }

    [Fact]
    public void A_short_hold_still_reads_back_as_a_hold()
    {
        // 60 BPM: a 0.25 s hold is a quarter beat, under the reader's one-third-beat cutoff.
        var made = new ChartJson
        {
            Beats = Enumerable.Range(0, 10).Select(i => (double)i).ToArray(),
            Difficulties = new() { ["expert"] = new() { new(1.0, 2, 0.25), new(1.5, 2, 0) } },
        };

        var notes = MidiChart.Read(MidiChartWriter.Write(made), "t", "a", 10).Parts["guitar"]["expert"];
        Assert.True(notes[0].Len > 0);
        Assert.True(notes[0].Len <= 0.5); // and it stops by the next note on its lane
        Assert.Equal(1.5, notes[1].T, 3);
    }

    [Fact]
    public void A_note_placed_just_before_the_start_begins_at_zero()
    {
        // The charter moves onsets 30 ms earlier, so a hit right at the top can land at -0.018 s.
        var made = new ChartJson
        {
            Beats = Enumerable.Range(0, 10).Select(i => i * 0.5).ToArray(),
            Difficulties = new() { ["easy"] = new() { new(-0.018, 2, 0), new(-0.02, 3, 0.52), new(0.5, 2, 0) } },
        };

        var notes = MidiChart.Read(MidiChartWriter.Write(made), "t", "a", 5).Parts["guitar"]["easy"];
        Assert.Equal(new[] { 0.0, 0.0, 0.5 }, notes.Select(n => n.T));
        Assert.Equal(0.5, notes[1].Len, 2);
    }

    [Fact]
    public void A_chart_from_the_charter_round_trips()
    {
        var spec = SyntheticSongs.Fixtures.First(f => f.Name == "rock150");
        var made = ChartGenerator.Generate(SyntheticSongs.Render(spec), spec.SampleRate, spec.Name, "", 0, 0);
        Assert.All(ChartRules.Difficulties, d => Assert.NotEmpty(made.Difficulties[d.Name]));

        var back = MidiChart.Read(MidiChartWriter.Write(made), spec.Name, "", made.DurationSec);

        AssertSameNotes(made, back);
        Assert.InRange(back.Bpm, made.Bpm * 0.97, made.Bpm * 1.03);
    }
}
