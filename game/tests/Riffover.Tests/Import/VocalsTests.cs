using System.IO;
using System.Text;
using Riffover.Charts;
using Riffover.Charts.Export;

namespace Riffover.Tests.Import;

/// <summary>Sung parts in notes.mid: read, kept through Riffover's own saves, and exported.</summary>
public class VocalsTests
{
    private const int Division = 480;

    /// <summary>One track: a name, notes (absolute ticks) and text or lyric events (meta type, tick, text).</summary>
    private sealed record TrackSpec(string Name, (long On, long Off, int Key)[] Notes, (byte Type, long Tick, string Text)[] Texts);

    /// <summary>A type 1 MIDI at 120 BPM (a quarter is 0.5 s), then the given tracks.</summary>
    private static byte[] Midi(params TrackSpec[] tracks)
    {
        var all = new List<List<byte>>();
        var tempo = new List<byte>();
        tempo.AddRange(new byte[] { 0, 0xFF, 0x51, 3, 0x07, 0xA1, 0x20 }); // 500,000 us per beat
        tempo.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 });
        all.Add(tempo);
        foreach (var spec in tracks)
        {
            var events = new List<(long Tick, int Order, byte[] Bytes)>();
            events.Add((0, 0, Meta(0x03, Encoding.ASCII.GetBytes(spec.Name))));
            foreach (var (on, off, key) in spec.Notes)
            {
                events.Add((on, 2, new byte[] { 0x90, (byte)key, 100 }));
                events.Add((off, 1, new byte[] { 0x80, (byte)key, 64 }));
            }

            events.AddRange(spec.Texts.Select(t => (t.Tick, 3, Meta(t.Type, Encoding.UTF8.GetBytes(t.Text)))));
            var track = new List<byte>();
            long last = 0;
            foreach (var (tick, _, bytes) in events.OrderBy(e => e.Tick).ThenBy(e => e.Order))
            {
                track.AddRange(Fixtures.Vlq(tick - last));
                track.AddRange(bytes);
                last = tick;
            }

            track.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 });
            all.Add(track);
        }

        var file = new List<byte> { (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6, 0, 1, 0, (byte)all.Count, Division >> 8, Division & 0xFF };
        foreach (var track in all)
        {
            file.AddRange("MTrk"u8.ToArray());
            file.AddRange(new[] { (byte)(track.Count >> 24), (byte)(track.Count >> 16), (byte)(track.Count >> 8), (byte)track.Count });
            file.AddRange(track);
        }

        return file.ToArray();
    }

    private static byte[] Meta(byte type, byte[] data) => new byte[] { 0xFF, type }.Concat(Fixtures.Vlq(data.Length)).Concat(data).ToArray();

    private static readonly TrackSpec Guitar = new("PART GUITAR", new[] { (0L, 60L, 96), (960L, 1020L, 97) }, Array.Empty<(byte, long, string)>());

    /// <summary>
    /// "Ev- er + more" over two beats in one phrase (marked on both 105 and 106, as older files
    /// do), a spoken "hey#" in a second phrase, star power over the first, a shown and a hidden
    /// percussion hit, and an [idle] event that isn't a lyric. Lyrics mix text (01) and lyric (05) events.
    /// </summary>
    private static readonly TrackSpec Lead = new(
        "PART VOCALS",
        new[]
        {
            (0L, 240L, 60), (240L, 480L, 62), (480L, 720L, 64), (720L, 960L, 59),
            (1440L, 1680L, 50),
            (0L, 960L, 105), (0L, 960L, 106), (1440L, 1680L, 105),
            (0L, 960L, 116),
            (1200L, 1210L, 96), (1300L, 1310L, 97),
        },
        new (byte, long, string)[]
        {
            (0x05, 0, "Ev-"), (0x05, 240, "er"), (0x05, 480, "+"), (0x01, 720, "more"),
            (0x01, 960, "[idle]"), (0x05, 1440, "hey#"),
        });

    private static readonly TrackSpec Harmony = new(
        "HARM2",
        new[] { (0L, 480L, 55), (0L, 960L, 106) },
        new (byte, long, string)[] { (0x05, 0, "Ooh$") });

    private static Chart Read(byte[] mid) => MidiChart.Read(mid, "Song", "Band", 4.0);

    [Fact]
    public void Lead_vocals_are_read_with_pitches_lyrics_and_phrases()
    {
        var chart = Read(Midi(Guitar, Lead));
        var lead = chart.LeadVocalPart;

        Assert.NotNull(lead);
        Assert.Equal(new[] { 0.0, 0.25, 0.5, 0.75, 1.5 }, lead!.Notes.Select(n => n.T));
        Assert.Equal(new[] { 60, 62, 64, 59, 50 }, lead.Notes.Select(n => n.Pitch));
        Assert.All(lead.Notes, n => Assert.Equal(0.25, n.Len, 4));
        Assert.Equal(new[] { "Ev-", "er", "+", "more", "hey#" }, lead.Notes.Select(n => n.Lyric));
        // 105 and 106 marking the same phrase count once.
        Assert.Equal(new[] { (0.0, 1.0), (1.5, 0.25) }, lead.Phrases.Select(p => (p.T, p.Len)));
        Assert.Equal(new[] { (0.0, 1.0) }, lead.Surge.Select(p => (p.T, p.Len)));
        Assert.Equal(new[] { 1.25 }, lead.Percussion);
        Assert.Equal(new[] { Math.Round(1300 / 960.0, 4) }, lead.HiddenPercussion);
        // Vocals aren't a lane part, but they're a part to pick: the setlist knows the song by both.
        Assert.Equal(new[] { Instrument.Guitar }, chart.Instruments);
        Assert.Equal(new[] { Instrument.Guitar, Instrument.Vocals }, chart.PartCounts().Keys.OrderBy(i => i));
        Assert.True(chart.CanPlay(Instrument.Vocals));
        Assert.Equal(new[] { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert }, chart.Difficulties(Instrument.Vocals));
        Assert.Equal(new[] { 5, 5, 5, 5, 0 }, chart.NoteCounts(Instrument.Vocals));
    }

    [Fact]
    public void Harmonies_are_read_into_their_own_parts()
    {
        var chart = Read(Midi(Guitar, Lead, Harmony));

        var harmonies = chart.Harmonies;
        Assert.Single(harmonies);
        Assert.Same(chart.Vocals!["harm2"], harmonies[0]);
        Assert.Equal("Ooh$", harmonies[0].Notes[0].Lyric);
        Assert.Equal("Ooh", harmonies[0].Notes[0].Display);
    }

    [Fact]
    public void Lyric_marks_say_how_to_show_and_judge_a_syllable()
    {
        VocalNote N(string lyric) => new() { Lyric = lyric };

        Assert.True(N("Ev-").JoinsNext);
        Assert.Equal("Ev", N("Ev-").Display);
        Assert.True(N("+").Slide);
        Assert.Equal("", N("+").Display);
        Assert.True(N("hey#").Spoken);
        Assert.True(N("yeah^").Spoken);
        Assert.Equal("hey", N("hey#").Display);
        Assert.True(N("so=").JoinsNext);
        Assert.Equal("so-", N("so=").Display);
        Assert.False(N("more").Spoken || N("more").Slide || N("more").JoinsNext);
    }

    [Fact]
    public void A_chart_without_vocals_has_none()
    {
        var chart = Read(Midi(Guitar));

        Assert.Null(chart.Vocals);
        Assert.Null(chart.LeadVocalPart);
        Assert.Empty(chart.Harmonies);
        Assert.False(chart.CanPlay(Instrument.Vocals));
        Assert.Empty(chart.Difficulties(Instrument.Vocals));
        Assert.DoesNotContain(Instrument.Vocals, chart.PartCounts().Keys);
    }

    [Fact]
    public void Saving_a_chart_keeps_its_vocals()
    {
        // What every save does (an edit, a version, a recorded take): the chart is written back as notes.mid.
        var chart = Read(Midi(Guitar, Lead, Harmony));
        var again = Read(ExportedMid(chart));

        foreach (var key in new[] { Chart.LeadVocals, "harm2" })
        {
            var want = chart.Vocals![key];
            var got = again.Vocals![key];
            Assert.Equal(want.Notes.Select(n => (n.T, n.Len, n.Pitch, n.Lyric)), got.Notes.Select(n => (n.T, n.Len, n.Pitch, n.Lyric)));
            Assert.Equal(want.Phrases.Select(p => (p.T, p.Len)), got.Phrases.Select(p => (p.T, p.Len)));
            Assert.Equal(want.Surge.Select(p => (p.T, p.Len)), got.Surge.Select(p => (p.T, p.Len)));
            Assert.Equal(want.Percussion, got.Percussion);
            Assert.Equal(want.HiddenPercussion.Select(t => Math.Round(t, 3)), got.HiddenPercussion.Select(t => Math.Round(t, 3)));
        }
    }

    [Fact]
    public void Saving_into_a_song_folder_keeps_its_vocals()
    {
        var dir = Path.Combine(Path.GetTempPath(), "riffover-vocals-" + Guid.NewGuid().ToString("N"));
        try
        {
            var chart = Read(Midi(Guitar, Lead));
            SongFolder.Write(chart, dir);
            var again = Read(File.ReadAllBytes(Path.Combine(dir, "notes.mid")));

            Assert.Equal(chart.LeadVocalPart!.Notes.Select(n => n.Lyric), again.LeadVocalPart!.Notes.Select(n => n.Lyric));
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Notes_chart_exports_carry_the_lead_lyrics_as_karaoke()
    {
        var text = ChartExporter.NotesChart(Read(Midi(Guitar, Lead)));

        Assert.Contains("E \"phrase_start\"", text);
        Assert.Contains("E \"phrase_end\"", text);
        Assert.Contains("E \"lyric Ev-\"", text);
        Assert.Contains("E \"lyric hey#\"", text);
        // A slide has no syllable to show.
        Assert.DoesNotContain("E \"lyric +\"", text);
    }

    [Fact]
    public void A_file_with_only_vocals_is_refused()
    {
        var ex = Assert.Throws<InvalidDataException>(() => Read(Midi(Lead)));
        Assert.Contains("no instrument part Riffover can play", ex.Message);
    }

    private static byte[] ExportedMid(Chart chart) => ChartExporter.NotesMid(chart);
}
