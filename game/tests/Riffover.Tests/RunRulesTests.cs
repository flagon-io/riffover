using Riffover.Charts;
using Riffover.Game;

namespace Riffover.Tests;

/// <summary>What a run may keep: only the account seat uploads, and a mid-song difficulty change makes the run unranked.</summary>
public class RunRulesTests
{
    private static Lobby Band()
    {
        var lobby = new Lobby();
        lobby.Used(0);
        lobby.Join(InputDevices.Keyboard);
        lobby.SeatRemote(2, "peer-1", "Alex");
        return lobby;
    }

    [Fact]
    public void Only_the_account_seat_uploads_and_every_local_seat_saves_here()
    {
        var lobby = Band();
        var rules = new RunRules();
        Assert.True(rules.Ranked);
        Assert.True(rules.Uploads(lobby, 0));
        Assert.False(rules.Uploads(lobby, 1)); // player 2 on this PC: saved here only
        Assert.False(rules.Uploads(lobby, 2)); // a remote player's account is their own PC's
        Assert.True(rules.SavesBest(lobby, 0, finished: true));
        Assert.True(rules.SavesBest(lobby, 1, finished: true));
        Assert.False(rules.SavesBest(lobby, 2, finished: true));
        Assert.False(rules.SavesBest(lobby, 0, finished: false));
    }

    [Fact]
    public void The_account_seat_can_move_to_another_local_seat()
    {
        var lobby = Band();
        Assert.True(lobby.SetAccountSeat(1));
        var rules = new RunRules();
        Assert.False(rules.Uploads(lobby, 0));
        Assert.True(rules.Uploads(lobby, 1));
    }

    [Fact]
    public void A_mid_song_difficulty_change_blocks_upload_and_best_saving_until_the_next_run()
    {
        var lobby = Band();
        var rules = new RunRules();
        rules.ChangeDifficulty();
        Assert.False(rules.Ranked);
        Assert.False(rules.Uploads(lobby, 0));
        Assert.False(rules.SavesBest(lobby, 0, finished: true));
        Assert.False(rules.SavesBest(lobby, 1, finished: true)); // anyone's change makes the whole run unranked
        rules.Begin(); // restart / play again
        Assert.True(rules.Uploads(lobby, 0));
        Assert.True(rules.SavesBest(lobby, 1, finished: true));
    }

    private static List<Note> Notes(params (double T, int Lane)[] notes) => notes.Select(n => new Note { T = n.T, Lane = n.Lane }).ToList();

    [Fact]
    public void Switching_part_mid_song_keeps_the_score_streak_and_surge_and_judges_on_from_there()
    {
        var expert = Notes((1, 0), (2, 1), (3, 2), (4, 3), (5, 4), (6, 0));
        var easy = Notes((1, 0), (3, 1), (5, 2), (5.5, 2), (6, 1));
        var judge = new Judge();
        judge.SetLeniency(Leniency.Standard, Difficulty.Expert);
        judge.Load(expert, 0, _ => 0.5, hopos: false);
        judge.Strum(1, new[] { true, false, false, false, false });
        judge.Strum(2, new[] { false, true, false, false, false });
        judge.Update(3.5, 1, new bool[5]); // the note at 3 goes by
        judge.DebugSetSurge(0.5f, false);
        var before = (judge.Score, judge.Hits, judge.Misses, judge.Streak);
        Assert.Equal((2, 1, 0), (before.Hits, before.Misses, before.Streak));

        // Paused at 3.6 and switched to Easy.
        var tally = judge.Tally();
        judge.SetLeniency(Leniency.Standard, Difficulty.Easy);
        judge.Load(easy, playableFrom: 3.6, _ => 0.5, hopos: false);
        judge.Resume(tally);

        Assert.Equal(before.Score, judge.Score);
        Assert.Equal(before.Hits, judge.Hits);
        Assert.Equal(before.Misses, judge.Misses);
        Assert.Equal(0.5f, judge.SurgeMeter);
        Assert.Equal(3 + 3, judge.Playable); // three judged before, three easy notes after
        Assert.True(judge.Notes.Where(n => n.T < 3.6).All(n => n.Skipped));

        judge.Strum(5, new[] { false, false, true, false, false });
        Assert.Equal(3, judge.Hits);
        Assert.Equal(1, judge.Streak);
        Assert.True(judge.Score > before.Score);
        Assert.True(judge.HitWindow > 0.07); // Easy's wider window
    }

    [Fact]
    public void A_streak_carries_across_the_switch()
    {
        var judge = new Judge();
        judge.Load(Notes((1, 0), (2, 0)), 0, _ => 0.5, hopos: false);
        judge.Strum(1, new[] { true, false, false, false, false });
        judge.Strum(2, new[] { true, false, false, false, false });
        var tally = judge.Tally();
        judge.Load(Notes((1, 0), (3, 1)), playableFrom: 2.5, _ => 0.5, hopos: false);
        judge.Resume(tally);
        judge.Strum(3, new[] { false, true, false, false, false });
        Assert.Equal(3, judge.Streak);
        Assert.Equal(3, judge.MaxStreak);
    }
}
