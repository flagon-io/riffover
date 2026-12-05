using System.IO;
using Riffover.Charts;

namespace Riffover.Tests.Catalog;

public class MidiChartTests
{
    private const int Division = 480;

    /// <summary>A two-track file: a tempo map, then notes (absolute ticks) as note-on / note-off pairs.</summary>
    private static byte[] Midi((long Tick, int UsPerBeat)[] tempos, (long On, long Off, int Key)[] notes)
    {
        var tempoTrack = new List<byte>();
        long last = 0;
        foreach (var (tick, us) in tempos)
        {
            tempoTrack.AddRange(Vlq(tick - last));
            tempoTrack.AddRange(new byte[] { 0xFF, 0x51, 3, (byte)(us >> 16), (byte)(us >> 8), (byte)us });
            last = tick;
        }

        tempoTrack.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 });

        var events = notes.SelectMany(n => new[] { (Tick: n.On, On: true, n.Key), (Tick: n.Off, On: false, n.Key) })
            .OrderBy(e => e.Tick).ThenBy(e => e.On).ToList();
        var noteTrack = new List<byte>();
        // A track name, to check meta events are skipped.
        noteTrack.AddRange(new byte[] { 0, 0xFF, 0x03, 4, (byte)'P', (byte)'A', (byte)'R', (byte)'T' });
        last = 0;
        foreach (var e in events)
        {
            noteTrack.AddRange(Vlq(e.Tick - last));
            // Note-off as note-on with velocity 0, like many charting tools write.
            noteTrack.AddRange(new byte[] { 0x90, (byte)e.Key, (byte)(e.On ? 100 : 0) });
            last = e.Tick;
        }

        noteTrack.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 });

        var file = new List<byte> { (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6, 0, 1, 0, 2, Division >> 8, Division & 0xFF };
        foreach (var track in new[] { tempoTrack, noteTrack })
        {
            file.AddRange(new byte[] { (byte)'M', (byte)'T', (byte)'r', (byte)'k' });
            file.AddRange(new[] { (byte)(track.Count >> 24), (byte)(track.Count >> 16), (byte)(track.Count >> 8), (byte)track.Count });
            file.AddRange(track);
        }

        return file.ToArray();
    }

    private static byte[] Vlq(long v)
    {
        var bytes = new List<byte> { (byte)(v & 0x7F) };
        while ((v >>= 7) > 0)
        {
            bytes.Insert(0, (byte)((v & 0x7F) | 0x80));
        }

        return bytes.ToArray();
    }

    [Fact]
    public void Converts_difficulties_lanes_and_sustains_through_the_tempo_map()
    {
        // 120 bpm for two beats, then 60 bpm.
        var data = Midi(
            new[] { (0L, 500_000), (960L, 1_000_000) },
            new[]
            {
                (0L, 60L, 96),      // expert green, a 1/8-beat tap: no sustain
                (480L, 1440L, 100), // expert orange from 0.5 s, held across the tempo change to 2.0 s
                (960L, 1000L, 98),  // expert yellow at 1.0 s
                (960L, 1000L, 62),  // easy yellow at 1.0 s
                (1440L, 1500L, 64), // easy orange at 2.0 s
                (1000L, 1100L, 50), // not a guitar note
            });

        var chart = MidiChart.Read(data, "Feelings", "Sectoid", 3.0);

        Assert.Equal(Chart.CurrentVersion, chart.Version);
        Assert.Equal("Feelings", chart.Title);
        Assert.True(chart.Has(Instrument.Guitar));
        var guitar = chart.Parts["guitar"];
        Assert.Equal(new[] { "easy", "expert" }, guitar.Keys.OrderBy(k => k));

        var expert = guitar["expert"];
        Assert.Equal(new[] { 0.0, 0.5, 1.0 }, expert.Select(n => n.T));
        Assert.Equal(new[] { 0, 4, 2 }, expert.Select(n => n.Lane));
        Assert.Equal(0, expert[0].Len);
        Assert.Equal(1.5, expert[1].Len, 3); // 0.5 s at 120 bpm + 1 s at 60 bpm
        Assert.Equal(new[] { 1.0, 2.0 }, guitar["easy"].Select(n => n.T));
        Assert.Equal(new[] { 2, 4 }, guitar["easy"].Select(n => n.Lane));

        // Beats every 480 ticks: 0, 0.5, 1.0, then a second apart, until the song ends.
        Assert.Equal(new[] { 0.0, 0.5, 1.0, 2.0, 3.0 }, chart.Beats);
        Assert.Equal(1.0, chart.BeatLengthAt(2.5), 3);
        Assert.InRange(chart.Bpm, 60, 120);
        Assert.Equal(guitar["easy"].Count, chart.NotesFor(Difficulty.Easy).Count);
    }

    [Fact]
    public void A_file_without_tempo_is_120_bpm()
    {
        var chart = MidiChart.Read(Midi(Array.Empty<(long, int)>(), new[] { (960L, 1000L, 84) }), "t", "a", 2);
        Assert.Equal(1.0, Assert.Single(chart.Parts["guitar"]["hard"]).T, 6);
        Assert.Equal(120, chart.Bpm);
    }

    [Fact]
    public void Rejects_files_that_are_not_charts()
    {
        Assert.Throws<InvalidDataException>(() => MidiChart.Read(new byte[] { 1, 2, 3 }, "t", "a", 1));
        Assert.Throws<InvalidDataException>(() => MidiChart.Read(Midi(new[] { (0L, 500_000) }, new[] { (0L, 100L, 40) }), "t", "a", 1));
    }

    [Fact]
    public void Round_trips_through_the_chart_json()
    {
        var chart = MidiChart.Read(Midi(new[] { (0L, 500_000) }, new[] { (0L, 480L, 72), (480L, 960L, 73) }), "t", "a", 2);
        chart.Provenance = new Provenance { Origin = ChartOrigin.Authored, Author = "Frets on Fire pack" };
        var back = Chart.Parse(chart.ToJson())!;
        Assert.Equal(ChartOrigin.Authored, back.Provenance!.Origin);
        Assert.Equal(2, back.NotesFor(Difficulty.Medium).Count);
        Assert.Equal(0.5, back.NotesFor(Difficulty.Medium)[0].Len, 3);
    }

    [Fact]
    public void A_missing_difficulty_plays_the_nearest_one()
    {
        // Medium and Expert only, like some hand-made charts.
        var chart = MidiChart.Read(Midi(new[] { (0L, 500_000) }, new[] { (0L, 100L, 72), (0L, 100L, 96), (480L, 580L, 97) }), "t", "a", 2);
        Assert.Single(chart.NotesFor(Difficulty.Easy));    // Medium, not Expert
        Assert.Single(chart.NotesFor(Difficulty.Hard));    // as near Medium as Expert: the easier one
        Assert.Equal(2, chart.NotesFor(Difficulty.Expert).Count);
    }
}
