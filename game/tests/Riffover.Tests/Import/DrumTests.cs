using System.Text;
using Riffover.Charts;
using Riffover.Charts.Export;
using Riffover.Charts.Import;

namespace Riffover.Tests.Import;

/// <summary>
/// Drums, lanes and endings in both community chart files, against the format docs
/// (GuitarGame_ChartFormats, "Drums"): kits, cymbals and toms, 2x kick (Expert+), accents, ghosts,
/// flams, fills, roll and swell lanes, disco flip, big rock endings; and guitar lanes. Every
/// fixture is read, then written in both formats and read back the same.
/// </summary>
public class DrumTests : IDisposable
{
    private const double Beat = 0.5; // 480 ticks at 120 BPM

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("riffover-drums-");

    public void Dispose() => _root.Delete(recursive: true);

    /// <summary>A pro drum part in notes.mid with every drum feature, ticks at 480 per beat.</summary>
    private static byte[] ProDrumsMidi(bool dynamics = true)
    {
        var m = new MidiBuilder(480);
        m.Track("Drums").Tempo(0, 500_000).TimeSig(0, 4, 2);
        m.Track("EVENTS").Text(0, "[section Intro]").Text(8160, "[coda]");
        var d = m.Track("PART DRUMS");
        if (dynamics)
        {
            d.Text(0, "[ENABLE_CHART_DYNAMICS]");
        }

        d.Note(0, 60, 96).Note(0, 60, 98); // kick, yellow (a cymbal: the default on a pro kit)
        d.Note(240, 300, 95); // 2x kick
        d.Note(480, 540, 98).Note(480, 540, 110); // yellow tom
        d.Note(960, 1020, 99); // blue cymbal
        d.Note(1440, 1500, 100).Note(1440, 1500, 112); // green tom
        d.Note(1920, 1980, 97, 127); // red accent
        d.Note(2400, 2460, 97, 1); // red ghost
        d.Note(2880, 2940, 97).Note(2880, 2940, 109); // red flam
        for (var key = 120; key <= 124; key++)
        {
            d.Note(3360, 3841, key); // a fill, ending on the red at 3840
            d.Note(8160, 9120, key); // after [coda]: the big rock ending
        }

        d.Note(3840, 3900, 97);
        d.Note(4320, 5280, 126).Note(4320, 4380, 97).Note(4560, 4620, 97); // a roll, Expert only
        d.Note(5760, 6240, 127, 45).Note(5760, 5820, 98).Note(6000, 6060, 99); // a swell, Expert and Hard
        d.Text(6720, "[mix 3 drums0d]").Text(7680, "[mix 3 drums0]");
        d.Note(6720, 6780, 97); // disco flip: a red played as a yellow cymbal
        d.Note(7200, 7260, 98); // and a yellow cymbal played as red
        d.Note(9600, 9660, 96);
        d.Note(0, 60, 84).Note(480, 540, 85).Note(5760, 5820, 85); // Hard
        d.Note(480, 3000, 116); // star power
        return m.Build();
    }

    /// <summary>The same part as a notes.chart.</summary>
    private const string ProDrumsChart = """
        [Song]
        {
          Name = "Drums"
          Resolution = 480
        }
        [SyncTrack]
        {
          0 = TS 4
          0 = B 120000
        }
        [Events]
        {
          0 = E "section Intro"
          8160 = E "coda"
        }
        [ExpertDrums]
        {
          0 = N 0 0
          0 = N 2 0
          0 = N 66 0
          240 = N 32 0
          480 = N 2 0
          480 = S 2 2520
          960 = N 3 0
          960 = N 67 0
          1440 = N 4 0
          1920 = N 1 0
          1920 = N 34 0
          2400 = N 1 0
          2400 = N 40 0
          2880 = N 1 0
          3360 = S 64 480
          3840 = N 1 0
          4320 = S 65 960
          4320 = N 1 0
          4560 = N 1 0
          5760 = S 66 480
          5760 = N 2 0
          5760 = N 66 0
          6000 = N 3 0
          6000 = N 67 0
          6720 = E mix_3_drums0d
          6720 = N 1 0
          7200 = N 2 0
          7200 = N 66 0
          7680 = E mix_3_drums0
          8160 = S 64 959
          9600 = N 0 0
        }
        [HardDrums]
        {
          0 = N 0 0
          480 = N 1 0
          480 = S 2 2520
          5760 = S 66 480
          5760 = N 1 0
        }
        """;

    private static Chart FromMidi(byte[] mid, string ini = "[song]\nname = Drums") =>
        ChartImporter.Convert(SongIni.Parse(ini), mid, null, "x", "src", DateTime.UnixEpoch);

    private static Chart FromChart(string text, string? ini = null) =>
        ChartImporter.Convert(ini == null ? null : SongIni.Parse(ini), null, Encoding.UTF8.GetBytes(text), "x", "src", DateTime.UnixEpoch);

    private static Note At(Chart chart, string difficulty, double beats, int lane) =>
        chart.Parts["drums"][difficulty].Single(n => Math.Abs(n.T - beats * Beat) < 0.0005 && n.Lane == lane);

    public static IEnumerable<object[]> BothReaders() => new[] { new object[] { "mid" }, new object[] { "chart" } };

    private static Chart Read(string format) => format == "mid" ? FromMidi(ProDrumsMidi()) : FromChart(ProDrumsChart);

    [Theory]
    [MemberData(nameof(BothReaders))]
    public void Reads_a_pro_kit_with_cymbals_toms_accents_ghosts_and_flams(string format)
    {
        var chart = Read(format);
        Assert.Equal(DrumKit.Pro, chart.Drums);
        Assert.True(At(chart, "expert", 0, 2).Cymbal);
        Assert.False(At(chart, "expert", 1, 2).Cymbal); // yellow tom
        Assert.True(At(chart, "expert", 2, 3).Cymbal);
        Assert.False(At(chart, "expert", 3, 4).Cymbal); // green tom
        Assert.True(At(chart, "expert", 4, 1).Accent);
        Assert.True(At(chart, "expert", 5, 1).Ghost);
        Assert.False(At(chart, "expert", 0, 0).Accent);
        if (format == "mid")
        {
            Assert.True(At(chart, "expert", 6, 1).Flam); // notes.chart has no flam marker
        }
    }

    [Theory]
    [MemberData(nameof(BothReaders))]
    public void A_2x_kick_gives_drums_an_Expert_plus_difficulty(string format)
    {
        var chart = Read(format);
        Assert.Equal(new[] { Difficulty.Hard, Difficulty.Expert, Difficulty.ExpertPlus }, chart.Difficulties(Instrument.Drums));
        var expert = chart.Parts["drums"]["expert"];
        var plus = chart.Parts["drums"]["expert_plus"];
        Assert.DoesNotContain(expert, n => Math.Abs(n.T - 0.25) < 0.0005);
        Assert.Equal(expert.Count + 1, plus.Count);
        Assert.Equal(0, plus.Single(n => Math.Abs(n.T - 0.25) < 0.0005).Lane);
        Assert.Equal(chart.SurgeFor(Instrument.Drums, Difficulty.Expert)!.Select(p => p.T), chart.SurgeFor(Instrument.Drums, Difficulty.ExpertPlus)!.Select(p => p.T));
    }

    [Theory]
    [MemberData(nameof(BothReaders))]
    public void Reads_fills_lanes_disco_flip_and_the_big_rock_ending(string format)
    {
        var chart = Read(format);
        var fill = Assert.Single(chart.FillsFor(Instrument.Drums, Difficulty.Expert)!);
        Assert.True(fill.Contains(8 * Beat), "the fill's last note is in it");
        Assert.Equal(7 * Beat, fill.T, 4);

        var lanes = chart.LanesFor(Instrument.Drums, Difficulty.Expert)!;
        Assert.Equal(new[] { (9 * Beat, LaneKind.Single), (12 * Beat, LaneKind.Double) }, lanes.Select(l => (l.T, l.Kind)));
        Assert.Equal(new[] { LaneKind.Double }, chart.LanesFor(Instrument.Drums, Difficulty.Hard)!.Select(l => l.Kind));

        // Disco flip: written for four-lane play, played flipped on the pro kit.
        var red = At(chart, "expert", 14, 2);
        Assert.True(red.Cymbal);
        Assert.False(At(chart, "expert", 15, 1).Cymbal);
        Assert.Single(chart.DiscoFlipsFor(Difficulty.Expert)!);

        var ending = Assert.Single(chart.BigRockEndingsFor(Instrument.Drums)!);
        Assert.Equal(17 * Beat, ending.T, 4);
        Assert.InRange(ending.Len, 2 * Beat - 0.01, 2 * Beat + 0.01);
    }

    [Theory]
    [MemberData(nameof(BothReaders))]
    public void Every_drum_feature_round_trips_through_both_writers(string format)
    {
        var original = Read(format);
        foreach (var to in new[] { ExportFormat.Mid, ExportFormat.Chart })
        {
            var path = ChartExporter.Export(original, Path.Combine(_root.FullName, format + to), to);
            var back = ChartImporter.FromFolder(path);
            AssertSameDrums(original, back, to == ExportFormat.Chart ? "chart" : "mid");
        }

        // A library song folder (what Riffover keeps) is the same notes.mid.
        var folder = Path.Combine(_root.FullName, "library-" + format);
        SongFolder.Write(original, folder);
        AssertSameDrums(original, ChartImporter.FromFolder(folder), "mid");
        Assert.Equal("True", SongIni.Parse(File.ReadAllBytes(Path.Combine(folder, "song.ini"))).Raw("pro_drums"));
    }

    [Fact]
    public void Dynamics_need_the_enable_event_in_notes_mid()
    {
        var chart = FromMidi(ProDrumsMidi(dynamics: false));
        Assert.DoesNotContain(chart.Parts["drums"]["expert"], n => n.Accent || n.Ghost);
    }

    [Fact]
    public void Without_markers_or_song_ini_a_kit_is_four_lane()
    {
        var m = new MidiBuilder(480);
        m.Track("PART DRUMS").Note(0, 60, 96).Note(0, 60, 98).Note(480, 540, 99).Note(960, 1020, 100);
        var chart = FromMidi(m.Build());
        Assert.Equal(DrumKit.FourLane, chart.Drums);
        Assert.DoesNotContain(chart.Parts["drums"]["expert"], n => n.Cymbal);

        // song.ini's pro_drums makes the same notes a pro kit: in notes.mid that's all cymbals.
        var pro = FromMidi(m.Build(), "[song]\npro_drums = True");
        Assert.Equal(DrumKit.Pro, pro.Drums);
        Assert.Equal(new[] { false, true, true, true }, pro.Parts["drums"]["expert"].Select(n => n.Cymbal));

        // And in notes.chart, pads are toms unless marked.
        Assert.Equal(DrumKit.FourLane, FromChart("[Song]\n{\n}\n[ExpertDrums]\n{\n0 = N 2 0\n}\n").Drums);
    }

    [Fact]
    public void Five_lane_drums_become_a_pro_kit_the_community_way()
    {
        const string chart = "[Song]\n{\nResolution = 480\n}\n[ExpertDrums]\n{\n0 = N 2 0\n480 = N 3 0\n960 = N 4 0\n1440 = N 5 0\n1920 = N 4 0\n1920 = N 5 0\n2400 = N 1 480\n}\n";
        var five = FromChart(chart);
        Assert.Equal(DrumKit.Pro, five.Drums);
        Assert.Equal(
            new[] { (0.0, 2, true), (0.5, 3, false), (1.0, 4, true), (1.5, 4, false), (2.0, 3, false), (2.0, 4, true), (2.5, 1, false) },
            five.Parts["drums"]["expert"].Select(n => (n.T, n.Lane, n.Cymbal)));
        // A five-lane sustain is a drum roll: a single lane.
        Assert.Equal(new[] { (2.5, 0.5, LaneKind.Single) }, five.LanesFor(Instrument.Drums, Difficulty.Expert)!.Select(l => (l.T, l.Len, l.Kind)));

        // song.ini can say so when the notes don't.
        var forced = FromChart("[Song]\n{\nResolution = 480\n}\n[ExpertDrums]\n{\n0 = N 4 0\n}\n", "[song]\nfive_lane_drums = True");
        Assert.True(Assert.Single(forced.Parts["drums"]["expert"]).Cymbal); // orange: a green cymbal
    }

    [Fact]
    public void Guitar_lanes_and_big_rock_endings_are_read_and_written()
    {
        var m = new MidiBuilder(480);
        var g = m.Track("PART GUITAR");
        for (var tick = 0; tick < 3840; tick += 120)
        {
            g.Note(tick, tick + 60, 96 + (tick / 120 % 2));
        }

        g.Note(0, 960, 126).Note(1920, 2880, 127, 45); // tremolo (Expert), trill (Expert and Hard)
        g.Note(0, 60, 84).Note(1920, 1980, 85);
        for (var key = 120; key <= 124; key++)
        {
            g.Note(2880, 3840, key);
        }

        var chart = FromMidi(m.Build());
        Assert.Equal(new[] { LaneKind.Single, LaneKind.Double }, chart.LanesFor(Instrument.Guitar, Difficulty.Expert)!.Select(l => l.Kind));
        Assert.Equal(new[] { LaneKind.Double }, chart.LanesFor(Instrument.Guitar, Difficulty.Hard)!.Select(l => l.Kind));
        Assert.Equal(3.0, Assert.Single(chart.BigRockEndingsFor(Instrument.Guitar)!).T, 4);

        var back = ChartImporter.FromFolder(ChartExporter.Export(chart, Path.Combine(_root.FullName, "gmid"), ExportFormat.Mid));
        Assert.Equal(chart.LanesFor(Instrument.Guitar, Difficulty.Expert)!.Select(l => (l.T, l.Kind)), back.LanesFor(Instrument.Guitar, Difficulty.Expert)!.Select(l => (l.T, l.Kind)));
        Assert.Equal(chart.LanesFor(Instrument.Guitar, Difficulty.Hard)!.Select(l => (l.T, l.Kind)), back.LanesFor(Instrument.Guitar, Difficulty.Hard)!.Select(l => (l.T, l.Kind)));
        Assert.Equal(3.0, Assert.Single(back.BigRockEndingsFor(Instrument.Guitar)!).T, 4);

        // notes.chart keeps the lanes (S 65 / S 66); it has no way to mark a guitar ending.
        var text = ChartExporter.NotesChart(chart);
        Assert.Contains("= S 65 ", text);
        Assert.Contains("= S 66 ", text);
    }

    [Fact]
    public void An_open_note_with_a_green_on_one_tick_survives_notes_mid()
    {
        const string chart = "[Song]\n{\nResolution = 480\n}\n[ExpertSingle]\n{\n0 = N 7 0\n0 = N 0 0\n480 = N 7 0\n960 = N 1 0\n}\n";
        var original = FromChart(chart);
        Assert.Equal(new[] { (0.0, true), (0.0, false), (0.5, true), (1.0, false) }, original.Parts["guitar"]["expert"].Select(n => (n.T, n.Open)));
        var back = ChartImporter.FromFolder(ChartExporter.Export(original, Path.Combine(_root.FullName, "open"), ExportFormat.Mid));
        Assert.Equal(original.Parts["guitar"]["expert"].Select(n => (n.T, n.Open, n.Lane)), back.Parts["guitar"]["expert"].Select(n => (n.T, n.Open, n.Lane)));
    }

    [Theory]
    [InlineData("[mix 3 drums0d]", Difficulty.Expert, true)]
    [InlineData("mix_2_drums4d", Difficulty.Hard, true)]
    [InlineData("[mix 0 drums2dnoflip]", Difficulty.Easy, false)]
    [InlineData("mix 1 drums0", Difficulty.Medium, false)]
    [InlineData("mix_3_drums1easy", Difficulty.Expert, false)]
    public void Reads_mix_events(string text, Difficulty difficulty, bool flip)
    {
        Assert.Equal((difficulty, flip), ChartEvents.Mix(text));
    }

    [Fact]
    public void Other_text_is_not_a_mix_event()
    {
        Assert.Null(ChartEvents.Mix("[section Verse]"));
        Assert.Null(ChartEvents.Mix("[mix 9 drums0d]"));
    }

    private static void AssertSameDrums(Chart a, Chart b, string to)
    {
        Assert.Equal(a.Drums, b.Drums);
        Assert.Equal(a.Difficulties(Instrument.Drums), b.Difficulties(Instrument.Drums));
        foreach (var d in a.Difficulties(Instrument.Drums))
        {
            var key = Chart.Key(d);
            Assert.Equal(
                a.Parts["drums"][key].Select(n => (Math.Round(n.T, 3), n.Lane, n.Cymbal, n.Accent, n.Ghost, to == "mid" && n.Flam)),
                b.Parts["drums"][key].Select(n => (Math.Round(n.T, 3), n.Lane, n.Cymbal, n.Accent, n.Ghost, to == "mid" && n.Flam)));
            Assert.Equal(a.LanesFor(Instrument.Drums, d)?.Select(l => (Math.Round(l.T, 3), Math.Round(l.Len, 3), l.Kind)), b.LanesFor(Instrument.Drums, d)?.Select(l => (Math.Round(l.T, 3), Math.Round(l.Len, 3), l.Kind)));
            if (to == "mid" && d < Difficulty.Expert)
            {
                continue; // notes.mid has one set of fills for every difficulty
            }

            Assert.Equal(a.FillsFor(Instrument.Drums, d)?.Select(p => Math.Round(p.T, 3)), b.FillsFor(Instrument.Drums, d)?.Select(p => Math.Round(p.T, 3)));
            Assert.Equal(a.FillsFor(Instrument.Drums, d)?.Select(p => Math.Round(p.T + p.Len, 2)), b.FillsFor(Instrument.Drums, d)?.Select(p => Math.Round(p.T + p.Len, 2)));
            Assert.Equal(a.DiscoFlipsFor(d)?.Select(p => Math.Round(p.T, 3)), b.DiscoFlipsFor(d)?.Select(p => Math.Round(p.T, 3)));
            Assert.Equal(a.SurgeFor(Instrument.Drums, d)?.Select(p => Math.Round(p.T, 3)), b.SurgeFor(Instrument.Drums, d)?.Select(p => Math.Round(p.T, 3)));
        }

        Assert.Equal(a.BigRockEndingsFor(Instrument.Drums)?.Select(p => (Math.Round(p.T, 3), Math.Round(p.Len, 2))), b.BigRockEndingsFor(Instrument.Drums)?.Select(p => (Math.Round(p.T, 3), Math.Round(p.Len, 2))));
    }
}
