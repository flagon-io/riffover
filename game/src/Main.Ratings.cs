using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Riffover.Online;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Rating a chart (👍/👎) on the results screen, after finishing a run of a chart from Riffover's own listings. The vote
/// is sent once that run's replay has uploaded (the server only takes votes from players with a finished run of it), in
/// the background, never during a song; offline it waits and tries again. Signed out, the row says how to sign in.
/// </summary>
public partial class Main
{
    /// <summary>The listing the results screen can rate ("official:…" / "community:…"), or null.</summary>
    private string? _rateRef;

    /// <summary>The player's vote on each listing, as far as this session knows (the server's, once read).</summary>
    private readonly Dictionary<string, Vote> _myVotes = new(StringComparer.Ordinal);

    /// <summary>Votes waiting to be sent, by listing (the latest wins).</summary>
    private readonly Dictionary<string, Vote> _pendingVotes = new(StringComparer.Ordinal);

    private Task<(string Ref, Vote Vote, RateOutcome Outcome, RatingState? State)>? _voteTask;
    private Task<(string Ref, RatingState? State)>? _voteReadTask;
    private double _voteRetryAt;

    /// <summary>On the results screen of a finished run: which listing it can rate, and the player's vote on it so far.</summary>
    private void OfferRating(string? source)
    {
        _rateRef = source != null && Ratings.Rateable(source) ? source : null;
        if (_rateRef is { } r && _account.SignedIn && !_myVotes.ContainsKey(r) && _voteReadTask == null && _shot == null)
        {
            var account = _account;
            _voteReadTask = Task.Run(async () => (r, await Ratings.GetAsync(account, r, _accountCts.Token)));
        }
    }

    private Vote MyVote(string songRef) => _myVotes.GetValueOrDefault(songRef);

    /// <summary>The results screen's rating rows: GOOD CHART and BAD CHART, or how to sign in to rate.</summary>
    private IEnumerable<MenuEntry> RatingEntries()
    {
        if (_rateRef is not { } songRef)
        {
            yield break;
        }

        if (!_account.SignedIn && _shot != "results-rate")
        {
            yield return new MenuEntry("rate", new MenuItem("RATE THIS CHART", "SIGN IN",
                "Sign in (SETTINGS → ACCOUNT) to rate charts. Ratings help everyone pick the best chart of a song in EXPLORE."),
                () => Toast("Sign in to rate charts", "SETTINGS → ACCOUNT. Then rate this one the next time you finish it."));
            yield break;
        }

        var mine = MyVote(songRef);
        var waiting = _pendingVotes.ContainsKey(songRef) ? " Sending it once your run has uploaded." : "";
        yield return new MenuEntry("rate-up", new MenuItem("▲ GOOD CHART", mine == Vote.Up ? "YOUR RATING" : "",
            mine == Vote.Up ? $"You rated it good.{waiting} Press again to take it back." : "Fun to play and matches the song. Ratings help everyone pick the best chart in EXPLORE."),
            () => CastVote(songRef, mine == Vote.Up ? Vote.None : Vote.Up));
        yield return new MenuEntry("rate-down", new MenuItem("▼ BAD CHART", mine == Vote.Down ? "YOUR RATING" : "",
            mine == Vote.Down ? $"You rated it bad.{waiting} Press again to take it back." : "Off the beat, wrong notes or no fun. Ratings help everyone pick the best chart in EXPLORE."),
            () => CastVote(songRef, mine == Vote.Down ? Vote.None : Vote.Down));
    }

    private void CastVote(string songRef, Vote vote)
    {
        _myVotes[songRef] = vote;
        _pendingVotes[songRef] = vote;
        _voteRetryAt = 0;
        GD.Print($"[rating] {songRef}: {vote} (queued)");
    }

    /// <summary>Every frame: send waiting votes once the replays have uploaded, and take in answers.</summary>
    private void TickRatings()
    {
        if (_voteReadTask is { IsCompleted: true } read)
        {
            _voteReadTask = null;
            if (read.Result.State is { } state && !_pendingVotes.ContainsKey(read.Result.Ref))
            {
                _myVotes[read.Result.Ref] = state.Mine;
            }
        }

        if (_voteTask is { IsCompleted: true } done)
        {
            _voteTask = null;
            FinishVote(done.Result);
        }

        // Quiet moments only, after the run's replay has gone up (the server needs it to take the vote).
        if (_voteTask != null || _pendingVotes.Count == 0 || !_account.SignedIn || Now < _voteRetryAt
            || _phase is Phase.Playing or Phase.Intro or Phase.Paused
            || _replayQueue.PendingCount > 0 || _uploadTask is { IsCompleted: false })
        {
            return;
        }

        var (songRef, vote) = First(_pendingVotes);
        _pendingVotes.Remove(songRef);
        var account = _account;
        var ct = _accountCts.Token;
        _voteTask = Task.Run(async () =>
        {
            var (outcome, state) = await Ratings.SetAsync(account, songRef, vote, ct);
            return (songRef, vote, outcome, state);
        }, ct);
    }

    private static KeyValuePair<string, Vote> First(Dictionary<string, Vote> d)
    {
        foreach (var kv in d)
        {
            return kv;
        }

        throw new InvalidOperationException("empty");
    }

    private void FinishVote((string Ref, Vote Vote, RateOutcome Outcome, RatingState? State) r)
    {
        GD.Print($"[rating] {r.Ref}: {r.Vote} → {r.Outcome}{(r.State is { } s ? $" (▲{s.Up} ▼{s.Down})" : "")}");
        switch (r.Outcome)
        {
            case RateOutcome.Ok:
                if (!_pendingVotes.ContainsKey(r.Ref))
                {
                    _myVotes[r.Ref] = r.State?.Mine ?? r.Vote;
                }

                break;
            case RateOutcome.Offline:
                _pendingVotes.TryAdd(r.Ref, r.Vote); // try again in a while, unless a newer vote is waiting
                _voteRetryAt = Now + 60;
                break;
            case RateOutcome.NeedsRun:
                _myVotes.Remove(r.Ref);
                Toast("Couldn't rate that chart", "Riffover didn't get your finished run of it. Finish it again, signed in, and rate it then.");
                break;
            case RateOutcome.SignedOut:
                _myVotes.Remove(r.Ref);
                Toast("Sign in to rate charts", "SETTINGS → ACCOUNT.");
                break;
            default:
                _myVotes.Remove(r.Ref);
                Toast("Couldn't rate that chart", "Riffover didn't take the rating. Try again later.");
                break;
        }
    }
}
