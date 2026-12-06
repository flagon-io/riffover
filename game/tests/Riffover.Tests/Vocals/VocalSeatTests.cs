using Riffover.Charts;
using Riffover.Game;
using Riffover.Game.Vocals;

namespace Riffover.Tests.Vocals;

/// <summary>A seat on vocals reports what its vocal judge says, wherever the HUD, the results or a feed read it.</summary>
public class VocalSeatTests
{
    /// <summary>Two phrases: C4 then E4 from 1 s, and G4 from 3 s.</summary>
    private static VocalPart Part()
    {
        var part = new VocalPart();
        part.Notes.Add(new VocalNote { T = 1.0, Len = 0.5, Pitch = 60, Lyric = "One" });
        part.Notes.Add(new VocalNote { T = 1.5, Len = 0.5, Pitch = 64, Lyric = "two" });
        part.Phrases.Add(new Phrase { T = 1.0, Len = 1.0 });
        part.Notes.Add(new VocalNote { T = 3.0, Len = 0.5, Pitch = 67, Lyric = "three" });
        part.Phrases.Add(new Phrase { T = 3.0, Len = 0.5 });
        return part;
    }

    private static Seat Singer(Difficulty difficulty = Difficulty.Expert)
    {
        var seat = new Seat(new LobbySeat(0, new Part(Instrument.Vocals, difficulty)));
        seat.Vocal.Load(Part(), difficulty);
        seat.Vocal.Health = seat.Health;
        seat.Health.Reset(difficulty);
        return seat;
    }

    private static void SingPhraseOne(Seat seat)
    {
        for (var t = 1.0; t < 2.0; t += 0.01)
        {
            seat.Vocal.Sing(new PitchReading(t, t < 1.5 ? 60 : 64, 1, -20));
        }

        seat.Vocal.Advance(2.5);
    }

    [Fact]
    public void A_singers_numbers_come_from_the_vocal_judge()
    {
        var seat = Singer();
        SingPhraseOne(seat);

        Assert.True(seat.OnVocals);
        Assert.Equal(seat.Vocal.Score, seat.Score);
        Assert.True(seat.Score > 0);
        Assert.Equal(1, seat.Hits);
        Assert.Equal(1, seat.Streak);
        Assert.Equal(2, seat.Playable); // phrases, not notes
        Assert.Equal(100, seat.AccuracyPct);
        Assert.Null(seat.MeanOffsetSec);
        Assert.Equal(NoteMark.Hit, seat.Mark(0));
        Assert.Equal(NoteMark.Pending, seat.Mark(2));
        Assert.Equal(3, seat.NoteCount);
    }

    [Fact]
    public void A_singers_snapshot_carries_their_note_marks()
    {
        var seat = Singer();
        SingPhraseOne(seat);
        seat.Vocal.Advance(4.0); // the second phrase passes unsung

        var snap = seat.Snapshot(1);

        Assert.Equal(new[] { NoteMark.Hit, NoteMark.Hit, NoteMark.Missed }, snap.Marks);
        Assert.Equal(seat.Score, snap.Score);
        Assert.Equal(1, snap.Misses);
    }

    [Fact]
    public void A_kept_phrase_never_costs_the_crowd()
    {
        var seat = Singer();
        var before = seat.Health.Value;
        // Two thirds of the first phrase in tune: kept, though not all of it.
        for (var t = 1.0; t < 2.0; t += 0.01)
        {
            seat.Vocal.Sing(t < 1.62 ? new PitchReading(t, t < 1.5 ? 60 : 64, 1, -20) : PitchReading.Unvoiced(t, -70));
        }

        seat.Vocal.Advance(2.5);

        Assert.Equal(1, seat.Hits);
        Assert.True(seat.Health.Value > before);
    }

    [Fact]
    public void A_difficulty_change_mid_song_keeps_what_was_sung()
    {
        var seat = Singer(Difficulty.Expert);
        SingPhraseOne(seat);
        var score = seat.Score;

        seat.Vocal.SetDifficulty(Difficulty.Easy);

        Assert.Equal(score, seat.Score);
        Assert.Equal(VocalJudge.ToleranceFor(Difficulty.Easy), seat.Vocal.Tolerance);
        Assert.Equal(VocalJudge.NeedFor(Difficulty.Easy), seat.Vocal.Need);
    }

    [Fact]
    public void Off_vocals_the_seat_is_its_note_judge_again()
    {
        var seat = Singer();
        SingPhraseOne(seat);
        seat.Part = new Part(Instrument.Guitar, Difficulty.Expert);

        Assert.False(seat.OnVocals);
        Assert.Equal(0, seat.Score);
        Assert.Equal(seat.Judge.Playable, seat.Playable);
    }
}
