using System.Text;
using Riffover.Charts;
using Riffover.Charts.Export;
using Riffover.Charts.Import;
using Riffover.Game;

namespace Riffover.Tests.Import;

/// <summary>
/// Community chart conformance: one synthetic song that uses every feature Riffover reads, written
/// by hand both as notes.chart text and as a notes.mid built event by event (independently of the
/// exporter), checked against known values, against each other, and through export round trips
/// (.chart, .mid, .sng). Times are in seconds at 120 BPM (480 ticks = 0.5 s) until tick 7680
/// (8.0 s), then 150 BPM (480 ticks = 0.4 s).
/// </summary>
public class ConformanceTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("riffover-conformance-");

    public void Dispose() => _root.Delete(recursive: true);

    public const string EveryFeatureChart = """
        [Song]
        {
          Name = "Every Feature"
          Artist = "Riffover Tests"
          Charter = "Test Charter"
          Offset = 0
          Resolution = 480
        }
        [SyncTrack]
        {
          0 = TS 4
          0 = B 120000
          7680 = TS 3
          7680 = B 150000
          13440 = TS 7 3
        }
        [Events]
        {
          0 = E "section Intro"
          3840 = E "section Verse 1"
          7680 = E "section Chorus"
        }
        [ExpertSingle]
        {
          0 = N 0 0
          480 = N 1 0
          480 = N 2 0
          960 = N 2 480
          960 = S 2 1300
          1920 = N 3 0
          2040 = N 4 0
          2160 = N 3 0
          2160 = N 5 0
          2640 = N 1 0
          2640 = N 5 0
          3120 = N 2 0
          3120 = N 6 0
          3600 = N 7 0
          3720 = N 0 0
          3840 = N 7 480
          4800 = N 0 0
          4800 = N 2 0
          4920 = N 1 0
          5760 = E solo
          5760 = N 0 0
          6000 = N 1 0
          6240 = N 2 0
          6240 = E soloend
          7680 = N 4 0
          8160 = N 3 240
          13440 = N 0 0
          14000 = N 1 0
        }
        [HardSingle]
        {
          0 = N 0 0
          960 = N 2 480
          960 = S 2 1300
          1920 = N 3 0
          3600 = N 7 0
          5760 = E solo
          6240 = E soloend
          7680 = N 4 0
        }
        [ExpertDoubleBass]
        {
          0 = N 0 960
          960 = N 7 0
          1440 = N 1 0
          1440 = N 6 0
        }
        [ExpertDoubleRhythm]
        {
          0 = N 2 0
          480 = N 3 0
        }
        [ExpertKeyboard]
        {
          0 = N 4 0
        }
        [ExpertDrums]
        {
          0 = N 0 0
          0 = N 2 0
          480 = N 1 0
          480 = S 2 960
          960 = N 5 0
          1440 = N 32 0
        }
        """;

    /// <summary>The same song as a community notes.mid, event by event.</summary>
    public static byte[] EveryFeatureMidi()
    {
        var m = new MidiBuilder(480);
        var tempo = m.Track("Every Feature");
        tempo.TimeSig(0, 4, 2).Tempo(0, 500_000).TimeSig(7680, 3, 2).Tempo(7680, 400_000).TimeSig(13440, 7, 3);
        m.Track("EVENTS").Text(0, "[section Intro]").Text(3840, "[section Verse 1]").Text(7680, "[section Chorus]");

        var g = m.Track("PART GUITAR").Text(0, "[ENHANCED_OPENS]");
        foreach (var (tick, key) in new[] { (0, 96), (480, 97), (480, 98), (1920, 99), (2040, 100), (2160, 99), (2640, 97), (3120, 98), (3720, 96), (4800, 96), (4800, 98), (4920, 97), (5760, 96), (6000, 97), (6240, 98), (7680, 100), (13440, 96), (14000, 97) })
        {
            g.Note(tick, tick + 60, key);
        }

        g.Note(960, 1440, 98).Note(8160, 8400, 99); // sustains
        g.Note(3600, 3660, 95).Note(3840, 4320, 95); // open notes (ENHANCED_OPENS)
        g.Note(2160, 2161, 102); // force strum
        g.Note(2640, 2641, 101); // force HOPO
        g.Note(3120, 3121, 104); // tap
        g.Note(960, 2260, 116); // star power
        g.Note(5760, 6241, 103); // solo (the .chart's soloend tick is in it)
        foreach (var (tick, key) in new[] { (0, 84), (1920, 87), (7680, 88) })
        {
            g.Note(tick, tick + 60, key);
        }

        g.Note(960, 1440, 86).Note(3600, 3660, 83);

        m.Track("PART BASS").Text(0, "ENHANCED_OPENS").Note(0, 960, 96).Note(960, 1000, 95).Note(1440, 1500, 97).Note(1440, 1441, 104);
        m.Track("PART RHYTHM").Note(0, 60, 98).Note(480, 540, 99);
        m.Track("PART KEYS").Note(0, 60, 100);
        m.Track("PART DRUMS").Note(0, 60, 96).Note(0, 60, 98).Note(480, 540, 97).Note(960, 1020, 101).Note(1440, 1500, 95).Note(480, 1440, 116);
        m.Track("PART VOCALS").Note(0, 400, 60); // never read
        return m.Build();
    }

    private static Chart FromChartText(string text = EveryFeatureChart) =>
        ChartImporter.Convert(null, null, Encoding.UTF8.GetBytes(text), "x", "src", DateTime.UnixEpoch);

    private static Chart FromMidi(byte[] mid, string? ini = null) =>
        ChartImporter.Convert(SongIni.Parse(ini ?? "[song]\nname = Every Feature\nartist = Riffover Tests\ncharter = Test Charter"), mid, null, "x", "src", DateTime.UnixEpoch);

    // --- Known values -------------------------------------------------------------

    [Fact]
    public void Reads_every_guitar_feature_from_notes_chart()
    {
        var chart = FromChartText();
        var expert = chart.Parts["guitar"]["expert"];
        Note At(double t, int lane = -1) => expert.Single(n => Math.Abs(n.T - t) < 0.0005 && (lane < 0 || n.Lane == lane));

        Assert.Equal(22, expert.Count);
        Assert.Equal(new[] { 2.125, 2.75, 3.875, 4.0, 5.125 }, expert.Where(n => n.Hopo).Select(n => n.T));
        Assert.False(At(2.25).Hopo); // a natural HOPO, flipped to a strum by N 5
        Assert.True(At(2.75).Hopo); // a natural strum, flipped to a HOPO
        Assert.True(At(3.25).Tap);
        Assert.False(At(3.25).Hopo); // a tap isn't also a HOPO
        Assert.True(At(3.75).Open);
        Assert.True(At(4.0).Open);
        Assert.Equal(0.5, At(4.0).Len, 4); // an open sustain
        Assert.Equal(0.5, At(1.0).Len, 4);
        Assert.Equal(0.2, At(8.4).Len, 4); // 240 ticks at 150 BPM
        Assert.Equal(0, chart.HopoThreshold);

        var surge = Assert.Single(chart.Surge!["guitar"]["expert"]);
        Assert.Equal((1.0, 1.3542), (surge.T, surge.Len));
        var solo = Assert.Single(chart.Solos!["guitar"]["expert"]);
        Assert.True(solo.Contains(6.5) && solo.Contains(6.0) && !solo.Contains(8.0)); // soloend's own note is in the solo
        Assert.Equal(new[] { ("Intro", 0.0), ("Verse 1", 4.0), ("Chorus", 8.0) }, chart.Sections!.Select(s => (s.Name, s.T)));
        Assert.Equal(new[] { (0.0, 4, 4), (8.0, 3, 4), (12.8, 7, 8) }, chart.TimeSignatures!.Select(s => (s.T, s.Num, s.Den)));
    }

    [Fact]
    public void Reads_bass_rhythm_keys_and_drums()
    {
        var chart = FromChartText();
        Assert.Equal(new[] { Instrument.Guitar, Instrument.Bass, Instrument.Rhythm, Instrument.Keys, Instrument.Drums }, chart.Instruments);
        var bass = chart.Parts["bass"]["expert"];
        Assert.Equal(new[] { (0.0, false, false), (1.0, true, false), (1.5, false, true) }, bass.Select(n => (n.T, n.Open, n.Tap)));
        Assert.Equal(1.0, bass[0].Len, 4);
        Assert.Equal(new[] { 2, 3 }, chart.Parts["rhythm"]["expert"].Select(n => n.Lane));
        Assert.Equal(4, Assert.Single(chart.Parts["keys"]["expert"]).Lane);
        // A five-lane kit (it uses the fifth pad), as a pro kit: yellow is a cymbal, the fifth pad (green) a green tom.
        Assert.Equal(new[] { (0.0, 0, false), (0.0, 2, true), (0.5, 1, false), (1.0, 4, false) }, chart.Parts["drums"]["expert"].Select(n => (n.T, n.Lane, n.Cymbal)));
        Assert.Equal(DrumKit.Pro, chart.Drums);
        // The 2x kick makes Expert+: Expert and the extra kick.
        Assert.Equal(new[] { Difficulty.Expert, Difficulty.ExpertPlus }, chart.Difficulties(Instrument.Drums));
        Assert.Equal(new[] { (0.0, 0), (0.0, 2), (0.5, 1), (1.0, 4), (1.5, 0) }, chart.Parts["drums"]["expert_plus"].Select(n => (n.T, n.Lane)));
        Assert.Equal((0.5, 1.0), (chart.Surge!["drums"]["expert"][0].T, chart.Surge["drums"]["expert"][0].Len));
        Assert.Null(chart.SurgeFor(Instrument.Bass, Difficulty.Expert)); // none marked: Riffover makes its own
    }

    [Fact]
    public void Time_signatures_drive_the_bar_lines()
    {
        var bars = FromChartText().BarLines();
        Assert.Equal(new[] { 0.0, 2.0, 4.0, 6.0, 8.0, 9.2, 10.4, 11.6, 12.8 }, bars);
    }

    [Fact]
    public void The_chart_and_midi_versions_import_identically()
    {
        var fromChart = FromChartText();
        var fromMidi = FromMidi(EveryFeatureMidi());
        AssertSameChart(fromChart, fromMidi, tolerance: 0.00011);
    }

    // --- notes.mid specifics -----------------------------------------------------------

    [Fact]
    public void Midi_sysex_marks_open_notes_and_taps_per_difficulty()
    {
        var m = new MidiBuilder(480);
        m.Track("t").Tempo(0, 500_000);
        m.Track("PART GUITAR")
            .Note(0, 60, 96).Note(0, 60, 84) // expert and hard green at 0
            .SysEx(0, 3, 0x01, true).SysEx(1, 3, 0x01, false) // expert only: open
            .Note(960, 1020, 97).SysEx(960, 0xFF, 0x04, true).SysEx(961, 0xFF, 0x04, false) // every difficulty: tap
            .Note(960, 1020, 85);
        var chart = MidiChart.Read(m.Build(), "t", "a", 0);
        Assert.True(chart.Parts["guitar"]["expert"][0].Open);
        Assert.False(chart.Parts["guitar"]["hard"][0].Open);
        Assert.True(chart.Parts["guitar"]["expert"][1].Tap);
        Assert.True(chart.Parts["guitar"]["hard"][1].Tap);
    }

    [Fact]
    public void Midi_base_minus_one_is_open_only_with_enhanced_opens_and_old_files_use_103_for_star_power()
    {
        var m = new MidiBuilder(480);
        m.Track("t").Tempo(0, 500_000);
        m.Track("PART GUITAR").Note(0, 60, 95).Note(480, 540, 96).Note(0, 960, 103);
        var chart = MidiChart.Read(m.Build(), "t", "a", 0);
        Assert.Single(chart.Parts["guitar"]["expert"]); // note 95 is an animation note here
        Assert.Single(chart.Surge!["guitar"]["expert"]); // no 116 anywhere: 103 is star power
        Assert.Null(chart.Solos);

        var solo = MidiChart.Read(m.Build(), "t", "a", 0, SongIni.Parse("[song]\nmultiplier_note = 116"));
        Assert.Null(solo.Surge);
        Assert.Single(solo.Solos!["guitar"]["expert"]);
    }

    [Fact]
    public void Each_format_uses_its_own_natural_hopo_rule_and_song_ini_can_change_the_threshold()
    {
        // A single note after a chord holding its fret: a HOPO in notes.chart, a strum in notes.mid.
        var text = EveryFeatureChart.Replace("4920 = N 1 0", "4920 = N 2 0");
        Assert.Contains(FromChartText(text).Parts["guitar"]["expert"], n => Math.Abs(n.T - 5.125) < 0.001 && n.Hopo);
        var m = new MidiBuilder(480);
        m.Track("t").Tempo(0, 500_000);
        m.Track("PART GUITAR").Note(0, 60, 96).Note(0, 60, 98).Note(120, 180, 98).Note(240, 300, 97);
        var mid = MidiChart.Read(m.Build(), "t", "a", 0).Parts["guitar"]["expert"];
        Assert.False(mid.Single(n => Math.Abs(n.T - 0.125) < 0.001).Hopo);
        Assert.True(mid.Single(n => Math.Abs(n.T - 0.25) < 0.001).Hopo);

        // eighthnote_hopo: eighth notes (240 ticks) become HOPOs; hopo_frequency sets ticks.
        var eighths = new MidiBuilder(480);
        eighths.Track("t").Tempo(0, 500_000);
        eighths.Track("PART GUITAR").Note(0, 60, 96).Note(240, 300, 97);
        Assert.False(MidiChart.Read(eighths.Build(), "t", "a", 0).Parts["guitar"]["expert"][1].Hopo);
        Assert.True(MidiChart.Read(eighths.Build(), "t", "a", 0, SongIni.Parse("[song]\neighthnote_hopo = True")).Parts["guitar"]["expert"][1].Hopo);
        Assert.True(MidiChart.Read(eighths.Build(), "t", "a", 0, SongIni.Parse("[song]\nhopo_frequency = 240")).Parts["guitar"]["expert"][1].Hopo);
    }

    [Fact]
    public void Section_events_in_every_spelling()
    {
        Assert.Equal("Verse 1", ChartEvents.SectionName("[section Verse 1]"));
        Assert.Equal("Verse 1", ChartEvents.SectionName("section Verse 1"));
        Assert.Equal("Big solo", ChartEvents.SectionName("[prc_big_solo]"));
        Assert.Equal("Outro", ChartEvents.SectionName("section_outro"));
        Assert.Null(ChartEvents.SectionName("[lighting (chase)]"));
    }

    // --- Round trips ------------------------------------------------------------------

    [Theory]
    [InlineData(ExportFormat.Chart)]
    [InlineData(ExportFormat.Mid)]
    [InlineData(ExportFormat.Sng)]
    public void Import_export_import_is_lossless(ExportFormat format)
    {
        var original = FromChartText();
        var path = ChartExporter.Export(original, _root.FullName, format);
        var back = format == ExportFormat.Sng ? ChartImporter.FromSng(path) : ChartImporter.FromFolder(path);
        AssertSameChart(original, back, tolerance: 0.0011, sameSolosPerDifficulty: format != ExportFormat.Mid);
        Assert.Equal("Every Feature", back.Title);
        Assert.Equal("Test Charter", back.Provenance!.Author);
    }

    [Fact]
    public void The_offset_round_trips_as_song_ini_delay()
    {
        var original = ChartImporter.Convert(SongIni.Parse("[song]\nname = n\nartist = a\ndelay = 250\nhopo_frequency = 100\ngenre = Rock"), null, Encoding.UTF8.GetBytes(EveryFeatureChart), "x", "src", DateTime.UnixEpoch);
        Assert.Equal(0.25, original.Parts["guitar"]["expert"][0].T);
        var dir = ChartExporter.Export(original, _root.FullName, ExportFormat.Chart);
        var ini = SongIni.Parse(File.ReadAllBytes(Path.Combine(dir, "song.ini")));
        Assert.Equal(250, ini.Number("delay"));
        Assert.Equal("Rock", ini.Text("genre")); // other values are kept
        Assert.Equal("", ini.Raw("hopo_frequency")); // the notes are written for the default rules
        Assert.Contains("0 = N 0 0", File.ReadAllText(Path.Combine(dir, "notes.chart"))); // ticks without the delay
        AssertSameChart(original, ChartImporter.FromFolder(dir), tolerance: 0.0011);
    }

    [Fact]
    public void A_generated_chart_exports_with_its_hopos_surge_and_credit()
    {
        var chart = Generated();
        var expectedHopos = Hopos(chart, chart.Parts["guitar"]["expert"]);
        Assert.NotEmpty(expectedHopos);
        foreach (var format in new[] { ExportFormat.Chart, ExportFormat.Mid })
        {
            var dir = ChartExporter.Export(chart, Path.Combine(_root.FullName, format.ToString()), format);
            var back = ChartImporter.FromFolder(dir);
            var notes = back.Parts["guitar"]["expert"];
            Assert.Equal(chart.Parts["guitar"]["expert"].Count, notes.Count);
            foreach (var (a, b) in chart.Parts["guitar"]["expert"].Zip(notes))
            {
                Assert.InRange(b.T - a.T, -0.0011, 0.0011);
                Assert.Equal(a.Lane, b.Lane);
            }

            Assert.Equal(expectedHopos.Select(t => Math.Round(t, 2)), Hopos(back, notes).Select(t => Math.Round(t, 2)));

            // The phrases Riffover would generate are written as star power, so they survive.
            var generated = SurgeNotes(chart, SurgePlanner.Plan(chart, Instrument.Guitar));
            Assert.NotEmpty(generated);
            Assert.Equal(generated.Select(t => Math.Round(t, 2)), SurgeNotes(back, back.SurgeFor(Instrument.Guitar, Difficulty.Expert)).Select(t => Math.Round(t, 2)));

            var ini = SongIni.Parse(File.ReadAllBytes(Path.Combine(dir, "song.ini")));
            Assert.Equal("Riffover", ini.Charter);
            Assert.StartsWith("Generated by Riffover (charter 1.4.0)", ini.Text("loading_phrase"));
            Assert.Equal(-1, ini.Difficulty("bass"));
            Assert.Equal(180000, ini.Number("song_length"));
        }
    }

    [Fact]
    public void Exported_files_follow_the_format_conventions()
    {
        var chart = FromChartText();
        var text = ChartExporter.NotesChart(chart);
        Assert.Contains("Resolution = 480", text);
        Assert.Contains("= TS 7 3", text);
        Assert.Contains("= E \"section Verse 1\"", text);
        Assert.Contains("[ExpertDoubleBass]", text);
        Assert.Contains("[ExpertKeyboard]", text);
        Assert.Contains("3120 = N 6 0", text); // the tap, at 3.25 s
        Assert.Contains("= N 7 ", text);

        var mid = ChartExporter.NotesMid(chart);
        Assert.Contains("PART KEYS", Encoding.ASCII.GetString(mid));
        Assert.Contains("[section Chorus]", Encoding.ASCII.GetString(mid));
        var midBytes = mid.AsSpan();
        Assert.True(midBytes.IndexOf(new byte[] { 0xF0, 0x08, 0x50, 0x53, 0x00, 0x00, 0x03, 0x01, 0x01, 0xF7 }) >= 0); // expert open phrase
        Assert.True(midBytes.IndexOf(new byte[] { 0xF0, 0x08, 0x50, 0x53, 0x00, 0x00, 0x03, 0x04, 0x01, 0xF7 }) >= 0); // expert tap phrase
    }

    // --- Judge -------------------------------------------------------------------

    private static readonly bool[] None = new bool[5];

    private static bool[] Held(params int[] lanes)
    {
        var held = new bool[5];
        foreach (var l in lanes)
        {
            held[l] = true;
        }

        return held;
    }

    [Fact]
    public void Open_notes_are_strummed_with_no_frets_held()
    {
        var judge = new Judge();
        judge.Load(new[] { new Note { T = 1, Open = true }, new Note { T = 2, Open = true } }, 0, _ => 0.5);
        judge.Strum(1.0, Held(0)); // a fret down: not an open strum
        judge.Update(1.2, 0.2, Held(0));
        Assert.True(judge.Notes[0].Missed);
        judge.Strum(2.0, None);
        Assert.True(judge.Notes[1].Hit);
    }

    [Fact]
    public void Letting_go_of_every_fret_plays_an_open_hopo()
    {
        var judge = new Judge();
        judge.Load(new[] { new Note { T = 1, Lane = 2 }, new Note { T = 1.1, Open = true } }, 0, _ => 0.5);
        Assert.True(judge.Notes[1].Hopo); // a pull-off to open: close, and a different "lane"
        judge.Strum(1.0, Held(2));
        judge.FretsChanged(1.1, None);
        Assert.True(judge.Notes[1].Hit);
    }

    [Fact]
    public void Taps_are_hit_by_fretting_even_after_a_miss()
    {
        var judge = new Judge();
        judge.Load(new[] { new Note { T = 1, Lane = 0 }, new Note { T = 2, Lane = 3, Tap = true } }, 0, _ => 0.5, hopoThreshold: 0);
        judge.Update(1.5, 0.5, None); // the first note goes by: a miss
        Assert.True(judge.Notes[0].Missed);
        judge.FretsChanged(2.0, Held(1, 3)); // anchoring a lower fret is fine
        Assert.True(judge.Notes[1].Hit);
    }

    [Fact]
    public void Forced_hopos_need_no_strum_and_forced_strums_do()
    {
        var judge = new Judge();
        // 1 s apart: far too slow for a natural HOPO, so the flags decide.
        judge.Load(new[] { new Note { T = 1, Lane = 0 }, new Note { T = 2, Lane = 1, Hopo = true }, new Note { T = 2.1, Lane = 2, Strum = true } }, 0, _ => 0.5);
        Assert.True(judge.Notes[1].Hopo);
        Assert.False(judge.Notes[2].Hopo); // 0.2 beat after a different note, but forced strum
        judge.Strum(1.0, Held(0));
        judge.FretsChanged(2.0, Held(1));
        Assert.True(judge.Notes[1].Hit);
        judge.FretsChanged(2.1, Held(2));
        Assert.False(judge.Notes[2].Hit);
        judge.Strum(2.1, Held(2));
        Assert.True(judge.Notes[2].Hit);
    }

    [Fact]
    public void Imported_star_power_becomes_the_surge_phrases()
    {
        var notes = Enumerable.Range(0, 40).Select(i => new Note { T = 1 + i * 0.5, Lane = i % 5 }).ToList();
        var judge = new Judge();
        judge.Load(notes, 0, _ => 0.5, surge: new List<Phrase> { new() { T = 3, Len = 1 } });
        Assert.Equal(new[] { 3.0, 3.5 }, judge.Notes.Where(n => n.SurgePhrase >= 0).Select(n => n.T));
        foreach (var n in judge.Notes.Where(n => n.T <= 3.5))
        {
            judge.Strum(n.T, Held(n.Lane));
        }

        Assert.Equal(0.25f, judge.SurgeMeter);
    }

    // --- Helpers -------------------------------------------------------------------

    /// <summary>A chart as Riffover's charter writes it: a slightly uneven beat grid, natural HOPOs from spacing, no extras.</summary>
    private static Chart Generated()
    {
        var beats = Enumerable.Range(0, 400).Select(k => Math.Round(0.31 + k * 0.4931 + 0.004 * Math.Sin(k * 0.7), 4)).ToList();
        var notes = new List<Note>();
        for (var k = 2; k < 380; k++)
        {
            notes.Add(new Note { T = beats[k], Lane = k % 5, Len = k % 9 == 0 ? 0.6 : 0 });
            if (k % 4 == 1)
            {
                notes.Add(new Note { T = Math.Round(beats[k] + (beats[k + 1] - beats[k]) / 4, 4), Lane = (k + 2) % 5 }); // a sixteenth after: a HOPO
            }
        }

        return new Chart
        {
            Title = "Learned Song",
            Artist = "Some Band",
            DurationSec = 180,
            Bpm = 121.7,
            Beats = beats,
            Parts = { ["guitar"] = new() { ["expert"] = notes } },
            Provenance = new Provenance
            {
                Origin = ChartOrigin.Generated,
                Generator = new GeneratorInfo { Id = "riffover-learn-cs", Version = "1.4.0", Game = "0.1.0" },
                Source = new SourceMedia { Title = "Learned Song", Artist = "Some Band", DurationSec = 180, App = "Some App" },
            },
        };
    }

    private static List<double> Hopos(Chart chart, List<Note> notes)
    {
        var judge = new Judge();
        judge.Load(notes, 0, chart.BeatLengthAt, hopos: true, chart.HopoThreshold, new List<Phrase>());
        return judge.Notes.Where(n => n.Hopo).Select(n => n.T).ToList();
    }

    private static List<double> SurgeNotes(Chart chart, List<Phrase>? phrases)
    {
        var judge = new Judge();
        judge.Load(chart.Parts["guitar"]["expert"], 0, chart.BeatLengthAt, hopos: true, chart.HopoThreshold, phrases);
        return judge.Notes.Where(n => n.SurgePhrase >= 0).Select(n => n.T).ToList();
    }

    /// <summary>Same parts, notes (time, lane, length, flags), phrases, sections and time signatures, within a time tolerance.</summary>
    private static void AssertSameChart(Chart a, Chart b, double tolerance, bool sameSolosPerDifficulty = true)
    {
        void Near(double x, double y, string what) => Assert.True(Math.Abs(x - y) <= tolerance, $"{what}: {x} vs {y}");

        Assert.Equal(a.Parts.Keys.OrderBy(k => k), b.Parts.Keys.OrderBy(k => k));
        foreach (var (instrument, byDifficulty) in a.Parts)
        {
            Assert.Equal(byDifficulty.Keys.OrderBy(k => k), b.Parts[instrument].Keys.OrderBy(k => k));
            foreach (var (difficulty, notes) in byDifficulty)
            {
                var other = b.Parts[instrument][difficulty];
                Assert.Equal(notes.Count, other.Count);
                foreach (var (x, y) in notes.Zip(other))
                {
                    var where = $"{instrument} {difficulty} note at {x.T}";
                    Near(x.T, y.T, where);
                    Near(x.Len, y.Len, where + " length");
                    Assert.Equal((x.Lane, x.Open, x.Hopo, x.Tap), (y.Lane, y.Open, y.Hopo, y.Tap));
                    Assert.Equal((x.Cymbal, x.Accent, x.Ghost, x.Flam), (y.Cymbal, y.Accent, y.Ghost, y.Flam));
                }

                ComparePhrases(a.SurgeFor(Parse(instrument), Parse<Difficulty>(difficulty)), b.SurgeFor(Parse(instrument), Parse<Difficulty>(difficulty)), $"{instrument} {difficulty} surge");
                if (sameSolosPerDifficulty || difficulty == "expert")
                {
                    ComparePhrases(a.SolosFor(Parse(instrument), Parse<Difficulty>(difficulty)), b.SolosFor(Parse(instrument), Parse<Difficulty>(difficulty)), $"{instrument} {difficulty} solos");
                }
            }
        }

        void ComparePhrases(List<Phrase>? x, List<Phrase>? y, string what)
        {
            Assert.Equal(x?.Count ?? 0, y?.Count ?? 0);
            foreach (var (p, q) in (x ?? new()).Zip(y ?? new()))
            {
                Near(p.T, q.T, what);
                Near(p.T + p.Len, q.T + q.Len, what + " end");
            }
        }

        Assert.Equal((a.Sections ?? new()).Select(s => s.Name), (b.Sections ?? new()).Select(s => s.Name));
        foreach (var (x, y) in (a.Sections ?? new()).Zip(b.Sections ?? new()))
        {
            Near(x.T, y.T, "section " + x.Name);
        }

        Assert.Equal((a.TimeSignatures ?? new()).Select(s => (s.Num, s.Den)), (b.TimeSignatures ?? new()).Select(s => (s.Num, s.Den)));
        foreach (var (x, y) in a.BarLines().Zip(b.BarLines()))
        {
            Near(x, y, "bar line");
        }

        Near(a.OffsetSec, b.OffsetSec, "offset");
    }

    private static Instrument Parse(string key) => Enum.Parse<Instrument>(key, ignoreCase: true);

    private static T Parse<T>(string key) where T : struct, Enum =>
        typeof(T) == typeof(Difficulty) && Chart.TryParseDifficulty(key, out var d) ? (T)(object)d : Enum.Parse<T>(key, ignoreCase: true);
}

/// <summary>Builds a type 1 MIDI file event by event, for fixtures (independent of the game's writer).</summary>
internal sealed class MidiBuilder
{
    private readonly int _division;
    private readonly List<TrackBuilder> _tracks = new();

    public MidiBuilder(int division)
    {
        _division = division;
    }

    public TrackBuilder Track(string name)
    {
        var t = new TrackBuilder(name);
        _tracks.Add(t);
        return t;
    }

    public byte[] Build()
    {
        var file = new List<byte> { (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6, 0, 1, (byte)(_tracks.Count >> 8), (byte)_tracks.Count, (byte)(_division >> 8), (byte)(_division & 0xFF) };
        foreach (var t in _tracks)
        {
            var body = t.Bytes();
            file.AddRange("MTrk"u8.ToArray());
            file.AddRange(new[] { (byte)(body.Count >> 24), (byte)(body.Count >> 16), (byte)(body.Count >> 8), (byte)body.Count });
            file.AddRange(body);
        }

        return file.ToArray();
    }

    internal sealed class TrackBuilder
    {
        private readonly List<(long Tick, int Order, byte[] Data)> _events = new();

        public TrackBuilder(string name)
        {
            var bytes = Encoding.ASCII.GetBytes(name);
            _events.Add((0, -1, new byte[] { 0xFF, 0x03 }.Concat(Fixtures.Vlq(bytes.Length)).Concat(bytes).ToArray()));
        }

        public TrackBuilder Note(long on, long off, int key, int velocity = 100)
        {
            _events.Add((on, 2, new byte[] { 0x90, (byte)key, (byte)velocity }));
            _events.Add((off, 0, new byte[] { 0x80, (byte)key, 0 }));
            return this;
        }

        public TrackBuilder Text(long tick, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            _events.Add((tick, 1, new byte[] { 0xFF, 0x01 }.Concat(Fixtures.Vlq(bytes.Length)).Concat(bytes).ToArray()));
            return this;
        }

        public TrackBuilder Tempo(long tick, int us)
        {
            _events.Add((tick, 1, new byte[] { 0xFF, 0x51, 3, (byte)(us >> 16), (byte)(us >> 8), (byte)us }));
            return this;
        }

        public TrackBuilder TimeSig(long tick, int num, int denPower)
        {
            _events.Add((tick, 1, new byte[] { 0xFF, 0x58, 4, (byte)num, (byte)denPower, 24, 8 }));
            return this;
        }

        /// <summary>A "PS" modifier SysEx: F0 08 'P' 'S' 00 00 difficulty modifier on/off F7.</summary>
        public TrackBuilder SysEx(long tick, int difficulty, int modifier, bool on)
        {
            _events.Add((tick, on ? 1 : 0, new byte[] { 0xF0, 0x08, 0x50, 0x53, 0, 0, (byte)difficulty, (byte)modifier, (byte)(on ? 1 : 0), 0xF7 }));
            return this;
        }

        public List<byte> Bytes()
        {
            var body = new List<byte>();
            long last = 0;
            foreach (var (tick, _, data) in _events.OrderBy(e => e.Tick).ThenBy(e => e.Order))
            {
                body.AddRange(Fixtures.Vlq(tick - last));
                body.AddRange(data);
                last = tick;
            }

            body.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 });
            return body;
        }
    }
}
