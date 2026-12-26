using Riffover.Charts;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests.Versions;

/// <summary>Scores per version of a song's chart, and the song's best on any version saying which one.</summary>
public sealed class VersionScoresTests
{
    private const string Key = "artist|title|200";
    private static readonly Part Expert = new(Instrument.Guitar, Difficulty.Expert);

    [Fact]
    public void A_better_score_on_an_older_version_stays_the_song_best()
    {
        var scores = new Scores();
        Assert.Equal(new ScoreRecord(true, true), scores.Record(Key, Expert, 900, 95, 300, version: 1));
        Assert.Equal(new ScoreRecord(false, true), scores.Record(Key, Expert, 700, 88, 200, version: 2));

        Assert.Equal(900, scores.Get(Key, Instrument.Guitar, Difficulty.Expert)!.Score);
        Assert.Equal(1, scores.Get(Key, Instrument.Guitar, Difficulty.Expert)!.Version);
        Assert.Equal(700, scores.GetVersion(Key, 2, Instrument.Guitar, Difficulty.Expert)!.Score);
        Assert.Equal(900, scores.GetVersion(Key, 1, Instrument.Guitar, Difficulty.Expert)!.Score);
    }

    [Fact]
    public void A_worse_run_on_the_same_version_is_no_best_at_all()
    {
        var scores = new Scores();
        scores.Record(Key, Expert, 900, 95, 300, version: 1);
        Assert.Equal(new ScoreRecord(false, false), scores.Record(Key, Expert, 800, 90, 250, version: 1));
    }

    [Fact]
    public void A_full_combo_is_kept_whatever_scores_higher_before_or_after()
    {
        var scores = new Scores();
        BestScore Best() => scores.Get(Key, Instrument.Guitar, Difficulty.Expert)!;
        scores.Record(Key, Expert, 900, 99, 300, version: 1);
        Assert.Equal("900 · 99%", Best().Line);

        // Lower than the best (less Surge), but nothing missed.
        Assert.Equal(new ScoreRecord(false, false), scores.Record(Key, Expert, 850, 100, 400, version: 1, fullCombo: true));
        Assert.Equal((900, "FULL COMBO"), (Best().Score, Best().Accuracy));
        Assert.True(scores.GetVersion(Key, 1, Instrument.Guitar, Difficulty.Expert)!.FullCombo);

        scores.Record(Key, Expert, 950, 99, 300, version: 1);
        Assert.Equal((950, "FULL COMBO"), (Best().Score, Best().Accuracy));
    }

    [Fact]
    public void Songs_without_versions_only_keep_the_song_best()
    {
        var scores = new Scores();
        Assert.Equal(new ScoreRecord(true, false), scores.Record(Key, Expert, 500, 80, 100));
        Assert.Null(scores.Get(Key, Instrument.Guitar, Difficulty.Expert)!.Version);
        Assert.Empty(scores.Versions);
    }

    [Fact]
    public void Forgetting_a_version_drops_its_bests_but_not_the_song_best()
    {
        var scores = new Scores();
        scores.Record(Key, Expert, 900, 95, 300, version: 1);
        scores.Record(Key, Expert, 700, 88, 200, version: 2);
        scores.ForgetVersion(Key, 1);

        Assert.Null(scores.GetVersion(Key, 1, Instrument.Guitar, Difficulty.Expert));
        Assert.Equal(900, scores.Get(Key, Instrument.Guitar, Difficulty.Expert)!.Score);
        Assert.NotNull(scores.TopVersion(Key, 2));
    }

    [Fact]
    public void Per_version_bests_survive_a_save_and_load()
    {
        var scores = new Scores();
        scores.Record(Key, Expert, 900, 95, 300, version: 1);
        scores.Record(Key, Expert, 700, 88, 200, version: 2);

        var loaded = Scores.Parse(scores.ToJson());
        Assert.Equal(1, loaded.Get(Key, Instrument.Guitar, Difficulty.Expert)!.Version);
        Assert.Equal(700, loaded.GetVersion(Key, 2, Instrument.Guitar, Difficulty.Expert)!.Score);
    }
}
