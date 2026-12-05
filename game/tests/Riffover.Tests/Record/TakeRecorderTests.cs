using Riffover.Charts;

namespace Riffover.Tests.Record;

/// <summary>RECORD's take recorder: strums, chords, sustains, hammer-ons and pull-offs, taps and drum hits.</summary>
public class TakeRecorderTests
{
    private static bool[] Frets(params int[] lanes)
    {
        var held = new bool[5];
        foreach (var l in lanes)
        {
            held[l] = true;
        }

        return held;
    }

    [Fact]
    public void A_strum_is_a_note_on_every_held_fret()
    {
        var rec = new TakeRecorder(drums: false);
        rec.Frets(0.9, Frets(0, 2));
        rec.Strum(1.0, Frets(0, 2));
        rec.Finish(1.1);
        var take = rec.Take();
        Assert.Equal(new[] { 0, 2 }, take.Select(n => n.Lane));
        Assert.All(take, n => Assert.Equal(1.0, n.T));
        Assert.Equal(1, rec.Count);
    }

    [Fact]
    public void A_strum_with_no_frets_is_an_open_note()
    {
        var rec = new TakeRecorder(drums: false);
        rec.Strum(2.0, Frets());
        rec.Finish(3.0);
        var note = Assert.Single(rec.Take());
        Assert.True(note.Open);
        Assert.Equal(0, note.Len); // open notes don't ring
    }

    [Fact]
    public void Holding_the_fret_makes_a_sustain_and_a_tap_does_not()
    {
        var rec = new TakeRecorder(drums: false);
        rec.Frets(0.95, Frets(1));
        rec.Strum(1.0, Frets(1));
        rec.Frets(1.1, Frets()); // let go quickly: a plain note
        rec.Frets(1.95, Frets(3));
        rec.Strum(2.0, Frets(3));
        rec.Frets(3.25, Frets()); // held 1.25 s: a sustain
        rec.Finish(4);
        var take = rec.Take();
        Assert.Equal(0, take[0].Len);
        Assert.Equal(1.25, take[1].Len, 3);
    }

    [Fact]
    public void The_next_strum_ends_a_ringing_note()
    {
        var rec = new TakeRecorder(drums: false);
        rec.Frets(0.9, Frets(0));
        rec.Strum(1.0, Frets(0));
        rec.Strum(2.0, Frets(0)); // still holding green, strummed again
        rec.Finish(2.1);
        var take = rec.Take();
        Assert.Equal(2, take.Count);
        Assert.Equal(1.0, take[0].Len, 3);
    }

    [Fact]
    public void A_higher_fret_pressed_soon_after_a_note_is_a_hammer_on()
    {
        var rec = new TakeRecorder(drums: false);
        rec.Frets(0.9, Frets(0));
        rec.Strum(1.0, Frets(0));
        rec.Frets(1.15, Frets(0, 2)); // hammer on yellow, no strum
        rec.Advance(1.3);
        rec.Finish(1.4);
        var take = rec.Take();
        Assert.Equal(2, take.Count);
        Assert.Equal(2, take[1].Lane);
        Assert.Equal(1.15, take[1].T, 3);
        Assert.True(take[1].Hopo);
    }

    [Fact]
    public void Lifting_the_top_fret_onto_a_lower_one_is_a_pull_off()
    {
        var rec = new TakeRecorder(drums: false);
        rec.Frets(0.9, Frets(0, 3));
        rec.Strum(1.0, Frets(0, 3)); // a chord, then pull off blue onto green
        rec.Frets(1.2, Frets(0));
        rec.Finish(1.5);
        var take = rec.Take();
        Assert.Equal(3, take.Count);
        Assert.Equal(0, take[^1].Lane);
        Assert.True(take[^1].Hopo);
    }

    [Fact]
    public void A_strum_right_after_moving_the_frets_plays_the_note_once()
    {
        // Changing frets to strum the next note isn't a hammer-on: the strum takes it over.
        var rec = new TakeRecorder(drums: false);
        rec.Frets(0.9, Frets(0));
        rec.Strum(1.0, Frets(0));
        rec.Frets(1.2, Frets(0, 2));
        rec.Strum(1.23, Frets(0, 2));
        rec.Finish(1.3);
        var take = rec.Take();
        Assert.Equal(3, take.Count); // green, then the green + yellow chord
        Assert.DoesNotContain(take, n => n.Hopo);
        Assert.Equal(2, rec.Count);
    }

    [Fact]
    public void Fret_changes_long_after_a_note_are_not_notes()
    {
        var rec = new TakeRecorder(drums: false);
        rec.Frets(0.9, Frets(0));
        rec.Strum(1.0, Frets(0));
        rec.Frets(2.0, Frets(0, 4));
        rec.Finish(3);
        Assert.Single(rec.Take());
    }

    [Fact]
    public void Taps_close_together_are_one_chord()
    {
        var rec = new TakeRecorder(drums: false);
        rec.Tap(1.0, 0);
        rec.Tap(1.02, 2);
        rec.Tap(1.5, 1);
        rec.Finish(1.6);
        var take = rec.Take();
        Assert.Equal(3, take.Count);
        Assert.Equal(1.0, take[1].T);
        Assert.Equal(2, rec.Count);
    }

    [Fact]
    public void Tap_mode_fret_changes_are_never_hammer_ons()
    {
        var rec = new TakeRecorder(drums: false);
        rec.Tap(1.0, 0);
        rec.Frets(1.0, Frets(0), hopos: false);
        rec.Tap(1.1, 3);
        rec.Frets(1.1, Frets(0, 3), hopos: false);
        rec.Finish(1.3);
        Assert.Equal(2, rec.Take().Count);
        Assert.DoesNotContain(rec.Take(), n => n.Hopo);
    }

    [Fact]
    public void Drum_hits_never_ring_and_land_together_as_one_chord()
    {
        var rec = new TakeRecorder(drums: true);
        rec.Tap(1.0, 0); // kick
        rec.Tap(1.01, 1); // snare with it
        rec.Frets(1.5, Frets());
        rec.Tap(2.0, 3);
        rec.Finish(3);
        var take = rec.Take();
        Assert.Equal(3, take.Count);
        Assert.All(take, n => Assert.Equal(0, n.Len));
        Assert.Equal(1.0, take[1].T);
        Assert.Equal(2, rec.Count);
    }
}

/// <summary>A saved take: a plain song folder that reads back as a recorded take, with every difficulty.</summary>
public class SavedTakeTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("riffover-take-");

    public void Dispose() => _root.Delete(recursive: true);

    [Fact]
    public void A_saved_take_reads_back_as_a_take_on_all_four_difficulties()
    {
        var rec = new TakeRecorder(drums: false);
        for (var i = 0; i < 32; i++)
        {
            var held = new bool[5];
            held[i % 5] = true;
            rec.Frets(1 + i * 0.25 - 0.05, held);
            rec.Strum(1 + i * 0.25, held);
        }

        rec.Finish(10);
        var chart = new Chart
        {
            Title = "Riffed Song",
            Artist = "Some Band",
            DurationSec = 30,
            Bpm = 120,
            Beats = Enumerable.Range(0, 70).Select(i => i * 0.5).ToList(),
        };
        chart.Parts["guitar"] = ChartReducer.Difficulties(rec.Take(), chart.BeatAt, drums: false);
        chart.Provenance = new Provenance
        {
            Origin = ChartOrigin.Authored,
            Generator = new GeneratorInfo { Id = TakeRecorder.GeneratorId, Game = "0.1.0" },
            Source = new SourceMedia { Title = "Riffed Song", Artist = "Some Band", DurationSec = 30, App = "Some App" },
            CreatedAt = new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc),
            Author = "Sample Player",
        };

        var dir = Path.Combine(_root.FullName, "song");
        Riffover.Charts.Export.SongFolder.Write(chart, dir);
        var back = Riffover.Charts.Import.ChartImporter.FromFolder(dir);

        Assert.Equal(TakeRecorder.GeneratorId, back.Provenance?.Generator?.Id);
        Assert.Equal(ChartOrigin.Authored, back.Provenance?.Origin);
        Assert.Equal(new[] { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert }, back.Difficulties(Instrument.Guitar));
        Assert.Equal(32, back.NotesFor(Instrument.Guitar, Difficulty.Expert).Count);
        Assert.Equal(1.0, back.NotesFor(Instrument.Guitar, Difficulty.Expert)[0].T, 2);
    }
}
