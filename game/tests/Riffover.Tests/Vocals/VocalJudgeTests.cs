using Riffover.Charts;
using Riffover.Game;
using Riffover.Game.Vocals;

namespace Riffover.Tests.Vocals;

/// <summary>Vocal scoring end to end: a virtual singer, the pitch reader, then the judge.</summary>
public class VocalJudgeTests
{
    private const int Rate = 16000;

    /// <summary>
    /// Four phrases at 120 BPM (a beat is 0.5 s), a two-second rest between the second and third:
    /// a climbing line, a line with a slide and a spoken word, a low line, a high one. The first
    /// two are Surge phrases.
    /// </summary>
    private static VocalPart Song()
    {
        var part = new VocalPart();
        void Line(double start, params (int Pitch, string Lyric, double Beats)[] notes)
        {
            var t = start;
            foreach (var (pitch, lyric, beats) in notes)
            {
                part.Notes.Add(new VocalNote { T = t, Len = beats * 0.5 - 0.05, Pitch = pitch, Lyric = lyric });
                t += beats * 0.5;
            }

            part.Phrases.Add(new Phrase { T = start, Len = t - start });
        }

        Line(1.0, (60, "Here", 1), (62, "we", 1), (64, "go", 1), (65, "a-", 1), (67, "gain", 2));
        Line(4.5, (67, "Slide", 1), (64, "+", 1), (62, "on", 1), (0, "hey#", 1), (60, "down", 2));
        Line(10.0, (48, "Low", 1), (50, "and", 1), (52, "slow", 2));
        Line(13.0, (72, "High", 1), (74, "and", 1), (76, "bright", 2));
        part.Surge.Add(new Phrase { T = 1.0, Len = 3.0 });
        part.Surge.Add(new Phrase { T = 4.5, Len = 3.0 });
        return part;
    }

    private static readonly double SongEnd = 17;

    /// <summary>Sings the part with <paramref name="singer"/> into a fresh judge; <paramref name="latency"/> is taken off each reading as the game would.</summary>
    private static VocalJudge Sing(VocalPart part, Difficulty difficulty, VirtualSinger singer, double latency = 0, Health? health = null,
        Action<VocalJudge, PitchReading>? each = null)
    {
        var judge = new VocalJudge { Health = health };
        health?.Reset(difficulty);
        judge.Load(part, difficulty);
        var tracker = new PitchTracker(Rate);
        var buffer = new float[512];
        for (var t = 0.0; t < SongEnd; t += buffer.Length / (double)Rate)
        {
            singer.Fill(buffer, t);
            tracker.Push(buffer, r =>
            {
                var shifted = r with { T = r.T - latency };
                judge.Sing(shifted);
                each?.Invoke(judge, shifted);
            });
        }

        judge.Advance(SongEnd + 1);
        return judge;
    }

    private static VirtualSinger Singer(VocalPart part, double offBy = 0, int octave = 0, double late = 0, double skip = 0, double loudness = 0.3) =>
        new(part, Rate) { OffBy = offBy, Octave = octave, Late = late, Skip = skip, Loudness = loudness };

    [Fact]
    public void Singing_every_note_in_tune_is_perfect()
    {
        var part = Song();
        var judge = Sing(part, Difficulty.Expert, Singer(part));

        Assert.All(judge.Phrases, p => Assert.Equal(VocalRating.Perfect, p.Rating));
        Assert.True(judge.Accuracy > 0.99);
        Assert.Equal(4, judge.Hits);
        Assert.Equal(0, judge.Misses);
        Assert.Equal(4, judge.Streak);
        // 1x, 2x, 3x, 4x on 5, 5, 3 and 3 notes.
        Assert.Equal(VocalJudge.NotePoints * (5 * 1 + 5 * 2 + 3 * 3 + 3 * 4), judge.Score);
        Assert.All(Enumerable.Range(0, part.Notes.Count), i => Assert.Equal(NoteMark.Hit, judge.Mark(i)));
    }

    [Fact]
    public void Any_octave_counts()
    {
        var part = Song();

        Assert.All(Sing(part, Difficulty.Expert, Singer(part, octave: -1)).Phrases, p => Assert.Equal(VocalRating.Perfect, p.Rating));
        Assert.All(Sing(part, Difficulty.Expert, Singer(part, octave: 1)).Phrases, p => Assert.True(p.Rating >= VocalRating.Great));
    }

    [Fact]
    public void Silence_scores_nothing_and_drains_the_crowd()
    {
        var part = Song();
        var health = new Health();
        var judge = Sing(part, Difficulty.Expert, Singer(part, loudness: 0), health: health);

        Assert.Equal(0, judge.Score);
        Assert.All(judge.Phrases, p => Assert.Equal(VocalRating.Missed, p.Rating));
        Assert.Equal(4, judge.Misses);
        Assert.Equal(0, judge.Accuracy);
        Assert.True(health.Value < Health.Start);
        Assert.All(Enumerable.Range(0, part.Notes.Count), i => Assert.Equal(NoteMark.Missed, judge.Mark(i)));
    }

    [Fact]
    public void Off_key_singing_scores_low_on_expert_but_passes_on_easy()
    {
        var part = Song();

        var expert = Sing(part, Difficulty.Expert, Singer(part, offBy: 2.5));
        var easy = Sing(part, Difficulty.Easy, Singer(part, offBy: 2.5));

        // The spoken word still counts on Expert, but nothing sung does.
        Assert.True(expert.Accuracy < 0.2, $"expert accuracy {expert.Accuracy:0.00}");
        Assert.Equal(0, expert.Hits);
        Assert.True(easy.Accuracy > 0.95, $"easy accuracy {easy.Accuracy:0.00}");
    }

    [Fact]
    public void A_little_sharp_is_fine_on_every_difficulty()
    {
        var part = Song();

        foreach (var d in new[] { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert })
        {
            Assert.True(Sing(part, d, Singer(part, offBy: 0.4)).Accuracy > 0.95, d.ToString());
        }
    }

    [Fact]
    public void Missing_notes_costs_the_phrase()
    {
        var part = Song();
        var full = Sing(part, Difficulty.Expert, Singer(part));
        var half = Sing(part, Difficulty.Expert, Singer(part, skip: 0.5));

        Assert.True(half.Accuracy < full.Accuracy - 0.2, $"half {half.Accuracy:0.00}");
        Assert.True(half.Score < full.Score);
        Assert.Contains(Enumerable.Range(0, part.Notes.Count), i => half.Mark(i) == NoteMark.Missed);
    }

    [Fact]
    public void Microphone_latency_is_taken_off_before_judging()
    {
        var part = Song();

        var late = Sing(part, Difficulty.Expert, Singer(part, late: 0.25));
        var compensated = Sing(part, Difficulty.Expert, Singer(part, late: 0.25), latency: 0.25);

        Assert.True(late.Accuracy < 0.9, $"uncompensated {late.Accuracy:0.00}");
        Assert.True(compensated.Accuracy > 0.99, $"compensated {compensated.Accuracy:0.00}");
    }

    [Fact]
    public void Spoken_words_count_for_being_heard()
    {
        var part = Song();
        var spoken = part.Notes.FindIndex(n => n.Spoken);

        var judge = Sing(part, Difficulty.Expert, Singer(part));

        Assert.Equal(NoteMark.Hit, judge.Mark(spoken));
        Assert.True(judge.NoteFill(spoken) > 0.9);
    }

    [Fact]
    public void A_slide_glides_from_the_note_before()
    {
        var part = Song();
        var judge = new VocalJudge();
        judge.Load(part, Difficulty.Expert);
        var slide = part.Notes.FindIndex(n => n.Slide);
        var n = part.Notes[slide];

        Assert.Equal(67, judge.TargetAt(slide, n.T));
        Assert.Equal(65.5, judge.TargetAt(slide, n.T + n.Len / 2), 6);
        Assert.Equal(64, judge.TargetAt(slide, n.T + n.Len));
    }

    [Fact]
    public void Surge_phrases_fill_the_meter_and_singing_out_between_phrases_starts_it()
    {
        var part = Song();
        var completed = 0;
        var started = -1.0;
        var judge = Sing(part, Difficulty.Expert, Singer(part), each: (j, r) =>
        {
            if (started < 0 && j.SurgeActive)
            {
                started = r.T;
            }
        });
        judge.SurgePhraseCompleted += () => completed++;

        // Two Surge phrases sung well fill half the meter: ready, but the virtual singer is quiet between phrases.
        Assert.False(judge.SurgeActive);
        Assert.Equal(0.5f, judge.SurgeMeter);

        // Again, with a shout in the rest between the second and third phrases.
        var again = new VocalJudge();
        again.Load(part, Difficulty.Expert);
        again.SurgePhraseCompleted += () => completed++;
        var tracker = new PitchTracker(Rate);
        var singer = Singer(part);
        var buffer = new float[512];
        for (var t = 0.0; t < SongEnd; t += buffer.Length / (double)Rate)
        {
            singer.Fill(buffer, t);
            tracker.Push(buffer, again.Sing);
            if (t is > 8.4 and < 8.6)
            {
                again.Sing(new PitchReading(t, 60, 1, -12));
            }
        }

        again.Advance(SongEnd + 1);
        Assert.Equal(2, completed);
        Assert.True(again.Score > Sing(part, Difficulty.Expert, Singer(part)).Score, "Surge doubled the last phrases");
        Assert.True(again.SurgeMeter < 0.5f);
    }

    [Fact]
    public void Surge_can_be_turned_on_by_a_button_and_drains_with_the_beat()
    {
        var judge = new VocalJudge();
        judge.Load(Song(), Difficulty.Expert, _ => 0.5);
        Assert.False(judge.ActivateSurge());

        var part = Song();
        judge = Sing(part, Difficulty.Expert, Singer(part));
        Assert.True(judge.ActivateSurge());
        Assert.Equal(8, judge.Multiplier); // a 4x streak, doubled
        judge.Advance(SongEnd + 1 + 0.5 * 32 * 0.5 - 0.01); // half the meter is 16 beats at 0.5 s
        Assert.True(judge.SurgeActive);
        judge.Advance(SongEnd + 1 + 0.5 * 32 * 0.5 + 0.01);
        Assert.False(judge.SurgeActive);
    }

    [Fact]
    public void A_broken_streak_is_reported()
    {
        var part = Song();
        part.Notes.Where(n => n.T >= 10).ToList().ForEach(n => n.Pitch += 6); // the singer sings the old line: a tritone off
        var broken = new List<int>();

        var judge = new VocalJudge();
        judge.StreakBroken += broken.Add;
        judge.Load(part, Difficulty.Expert);
        var tracker = new PitchTracker(Rate);
        var singer = Singer(Song());
        var buffer = new float[512];
        for (var t = 0.0; t < SongEnd; t += buffer.Length / (double)Rate)
        {
            singer.Fill(buffer, t);
            tracker.Push(buffer, judge.Sing);
        }

        judge.Advance(SongEnd + 1);
        Assert.Equal(new[] { 2 }, broken);
        Assert.Equal(2, judge.MaxStreak);
        Assert.Equal(0, judge.Streak);
    }

    [Fact]
    public void The_same_singing_always_scores_the_same()
    {
        var part = Song();
        var a = Sing(part, Difficulty.Hard, Singer(part, offBy: 1.2, skip: 0.2));
        var b = Sing(part, Difficulty.Hard, Singer(part, offBy: 1.2, skip: 0.2));

        Assert.Equal(a.Score, b.Score);
        Assert.Equal(a.Phrases.Select(p => p.Credit), b.Phrases.Select(p => p.Credit));
    }

    [Fact]
    public void A_part_without_phrases_is_split_where_the_singer_breathes()
    {
        var part = Song();
        part.Phrases.Clear();
        var judge = new VocalJudge();
        judge.Load(part, Difficulty.Expert);

        // The rest before the third line is the only gap over 1.5 s.
        Assert.Equal(2, judge.Phrases.Count);
        Assert.Equal(part.Notes.Count, judge.Phrases.Sum(p => p.Notes.Count));
    }

    [Theory]
    [InlineData(1.0, VocalRating.Perfect)]
    [InlineData(0.85, VocalRating.Great)]
    [InlineData(0.6, VocalRating.Good)]
    [InlineData(0.45, VocalRating.Okay)]
    [InlineData(0.2, VocalRating.Messy)]
    [InlineData(0.05, VocalRating.Missed)]
    public void Ratings_follow_the_fill(double fill, VocalRating rating) => Assert.Equal(rating, VocalJudge.RatingFor(fill));
}
