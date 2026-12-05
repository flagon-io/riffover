using System.IO;
using System.Text;
using Riffover.Charts;
using Riffover.Charts.Import;

namespace Riffover.Tests.Import;

public class DotChartTests
{
    private static Chart Read(string text = Fixtures.DotChartText, double duration = 0) =>
        DotChart.Parse(text).ToChart("Feelings", "Sectoid", duration);

    [Fact]
    public void Reads_song_metadata()
    {
        var chart = DotChart.Parse(Fixtures.DotChartText);
        Assert.Equal(192, chart.Resolution);
        Assert.Equal("Feelings", chart.Song.Text("Name"));
        Assert.Equal("Chart Person", chart.Song.Text("Charter"));
        Assert.Equal(0, chart.OffsetSec);
        Assert.Equal(new[] { new TempoChange(0, 500_000), new TempoChange(768, 1_000_000) }, chart.Tempos);
    }

    [Fact]
    public void Converts_ticks_through_the_tempo_map_with_the_midi_sustain_cutoff()
    {
        // 120 BPM (192 ticks = 0.5 s) until tick 768 = 2.0 s, then 60 BPM (192 ticks = 1 s).
        var expert = Read().Parts["guitar"]["expert"];

        Assert.Equal(new[] { 0.0, 1.0, 2.0, 3.0, 5.0, 6.0 }, expert.Select(n => n.T));
        Assert.Equal(new[] { 0, 4, 2, 1, 0, 3 }, expert.Select(n => n.Lane));
        Assert.Equal(0, expert[0].Len);
        Assert.Equal(1.0, expert[1].Len, 4);   // 384 ticks at 120 BPM
        Assert.Equal(5.0, expert[2].Len, 4);   // 960 ticks at 60 BPM
        Assert.Equal(0, expert[3].Len);        // 32 ticks: under a third of a beat
        Assert.Equal(0, expert[4].Len);        // 64 ticks: exactly the cutoff, still a plain note
        Assert.Equal(65 / 192.0, expert[5].Len, 4); // 65 ticks: a sustain
    }

    [Fact]
    public void Drops_open_notes_and_modifiers()
    {
        var expert = Read().Parts["guitar"]["expert"];
        Assert.DoesNotContain(expert, n => Math.Abs(n.T - 4.0) < 0.001); // the open note at tick 1152
        Assert.All(expert, n => Assert.InRange(n.Lane, 0, 4));
        Assert.Single(expert, n => Math.Abs(n.T - 3.0) < 0.001); // the forced flag at 960 isn't a second note
    }

    [Fact]
    public void Reads_each_difficulty_drums_and_skips_bass()
    {
        var chart = Read();
        Assert.Equal(new[] { "easy", "expert" }, chart.Parts["guitar"].Keys.OrderBy(k => k));
        Assert.Equal(new[] { 2.0, 3.0 }, chart.Parts["guitar"]["easy"].Select(n => n.T));
        Assert.Equal(1.0, chart.Parts["guitar"]["easy"][1].Len, 4);

        var drums = chart.Parts["drums"]["expert"];
        Assert.Equal(new[] { (0.0, 0), (0.0, 2), (0.5, 1), (1.0, 4) }, drums.Select(n => (n.T, n.Lane)));
        Assert.All(drums, n => Assert.Equal(0, n.Len));
        Assert.Equal(new[] { "drums", "guitar" }, chart.Parts.Keys.OrderBy(k => k)); // no bass part
    }

    [Fact]
    public void Builds_the_beat_grid_and_tempo_from_the_sync_track()
    {
        var chart = Read();
        Assert.Equal(new[] { 0.0, 0.5, 1.0, 1.5, 2.0, 3.0, 4.0, 5.0, 6.0, 7.0 }, chart.Beats); // to the end of the last sustain
        Assert.Equal(90, chart.Bpm, 2); // half the notes' span at 120, half at 60
        Assert.Equal(1.0, chart.BeatLengthAt(4.5), 4);
    }

    [Fact]
    public void Matches_the_equivalent_notes_mid()
    {
        var fromChart = Read(duration: 10);
        var fromMidi = MidiChart.Read(Fixtures.EquivalentMidi(), "Feelings", "Sectoid", 10);

        Assert.Equal(fromChart.Parts.Keys.OrderBy(k => k), fromMidi.Parts.Keys.OrderBy(k => k));
        foreach (var (instrument, byDifficulty) in fromChart.Parts)
        {
            Assert.Equal(byDifficulty.Keys.OrderBy(k => k), fromMidi.Parts[instrument].Keys.OrderBy(k => k));
            foreach (var (difficulty, notes) in byDifficulty)
            {
                var other = fromMidi.Parts[instrument][difficulty];
                Assert.Equal(notes.Select(n => (n.T, n.Lane, n.Len)), other.Select(n => (n.T, n.Lane, n.Len)));
            }
        }

        Assert.Equal(fromChart.Beats, fromMidi.Beats);
        Assert.Equal(fromChart.Bpm, fromMidi.Bpm);
    }

    [Fact]
    public void A_midi_reads_guitar_only_from_its_guitar_track()
    {
        // PART BASS, EVENTS and BEAT all use notes in the guitar range; none of them may leak in.
        var chart = MidiChart.Read(Fixtures.EquivalentMidi(), "t", "a", 0);
        Assert.DoesNotContain(chart.Parts["guitar"]["expert"], n => n.T == 0 && n.Lane == 3);
        Assert.Equal(6, chart.Parts["guitar"]["expert"].Count);
        Assert.Equal(4, chart.Parts["drums"]["expert"].Count);
    }

    [Fact]
    public void A_midi_with_parts_but_no_guitar_or_drums_is_rejected()
    {
        var bassOnly = Fixtures.Midi(480, new[] { (0L, 500_000) }, ("PART BASS", new (long, long, int)[] { (0, 100, 96) }));
        var ex = Assert.Throws<InvalidDataException>(() => MidiChart.Read(bassOnly, "t", "a", 0));
        Assert.Contains("no guitar or drum part", ex.Message);
    }

    [Fact]
    public void Uses_co_op_guitar_when_there_is_no_lead_and_tolerates_odd_spacing()
    {
        var chart = Read("""
            [Song]
            {
            Resolution=480
            }
            [SyncTrack]
            {
            0=B 60000
            }
            [ExpertDoubleGuitar]
            {
            480=N 1 0
            960 =  N   2   480
            junk line
            }
            """);
        Assert.Equal(new[] { (1.0, 1, 0.0), (2.0, 2, 1.0) }, chart.Parts["guitar"]["expert"].Select(n => (n.T, n.Lane, n.Len)));
    }

    [Fact]
    public void Reads_utf16_files()
    {
        var bytes = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Fixtures.DotChartText)).ToArray();
        Assert.Equal(6, DotChart.Parse(bytes).ToChart("t", "a", 0).Parts["guitar"]["expert"].Count);
    }

    [Fact]
    public void Rejects_files_that_are_not_charts_or_have_no_playable_notes()
    {
        Assert.Throws<InvalidDataException>(() => DotChart.Parse("hello\nworld"));
        Assert.Throws<InvalidDataException>(() => DotChart.Parse("[Song]\n{\nResolution = 192\n}\n[ExpertDoubleBass]\n{\n0 = N 0 0\n}").ToChart("t", "a", 0));
    }
}
