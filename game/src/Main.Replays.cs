using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Runs played again. WATCH IT BACK on the results, and WATCH YOUR BEST from part select (F3, or Orange), put a run back on stage:
/// its replay's inputs go to player 1's judge at the moments they were pressed, so everything (the highway, Surge, the
/// score) plays as it did. RACE shows how far ahead of or behind another run you are at every
/// moment of the song (<see cref="GhostRun"/>): your best, or the friend's just above it, which the website judges again. For one player on this PC, on a part played as it was charted.
/// </summary>
public partial class Main
{
    private BestReplays? _bestReplays;
    private BestReplays Bests => _bestReplays ??= new BestReplays(ProjectSettings.GlobalizePath(ShotRequested ? "user://shot-replays/best" : "user://replays/best"));

    /// <summary>The run that just ended (played or watched), while the results are up.</summary>
    private Replay? _lastReplay;

    /// <summary>The run on stage is this one, played back: nobody's playing.</summary>
    private Replay? _watch;
    private Replay? _watchNext;
    private int _watchAt;
    private readonly bool[] _watchHeld = new bool[Seat.LaneCount];

    private Task<GhostRun?>? _ghost;

    private bool Rewatching => _watch != null;

    /// <summary>Watching and racing are for one player here, not in a room, the editor, RECORD or LEARN TO PLAY.</summary>
    private bool ReplaysAllowed => !Multi && (ModsAllowed || _onTour) && _practice == null && !AccountPlay.Seat.OnVocals;

    // --- Watching ---------------------------------------------------------------------------------------------------

    /// <summary>As a song starts (StartIntro): a run asked for takes the stage. False when it doesn't fit this chart.</summary>
    private bool TakeWatch(Chart chart)
    {
        (_watch, _watchNext) = (_watchNext, null);
        _watchAt = 0;
        Array.Clear(_watchHeld);
        _ghost = null;
        if (_watch != null && !SameChart(_watch, chart))
        {
            _watch = null;
            return false;
        }

        return true;
    }

    /// <summary>The notes are in: from the first input.</summary>
    private void StartWatched()
    {
        _run.Watch();
        _watchAt = 0;
        Array.Clear(_watchHeld);
    }

    private bool SameChart(Replay replay, Chart chart)
    {
        return replay.Chart.Fingerprint() == FingerprintOf(chart);
    }

    private string? FingerprintOf(Chart chart)
    {
        try
        {
            return JudgeChart.From(chart, P1.Part.Instrument, P1.Part.Difficulty).Fingerprint();
        }
        catch (Exception)
        {
            return null; // a chart or part a replay can't describe
        }
    }

    /// <summary>The replay's inputs up to now, each judged at the moment it was pressed.</summary>
    private void PlayWatched(double songTime)
    {
        _controls.ClearQueue();
        var events = _watch!.Events;
        while (_watchAt < events.Count && events[_watchAt].T / 1e6 <= songTime)
        {
            var e = events[_watchAt++];
            ReplayRunner.Apply(P1.Judge, e, _watchHeld);
            switch (e.Kind)
            {
                case ReplayEvent.Strum or ReplayEvent.TapOpen:
                    (P1.StrumAt, P1.StrumDir) = (Now, 1);
                    break;
                case ReplayEvent.Tap when e.A is >= 0 and < Seat.LaneCount:
                    P1.PressAt[e.A] = Now;
                    break;
            }
        }
    }

    /// <summary>A run that ended early (failed, or left) stops where it did.</summary>
    private bool WatchedOut(double songTime) => _watch is { Outcome: not "completed" } w && songTime >= w.EndedAt / 1e6;

    private MenuEntry? WatchLastEntry() => (_shotReplay ? new Replay() : _lastReplay) is not { } replay || !ReplaysAllowed ? null
        : new("watch", new MenuItem(_run.Watching ? "WATCH AGAIN" : "WATCH IT BACK", "", "See the run you just played, press for press."), () => Rewatch(replay));

    private void Rewatch(Replay replay)
    {
        _watchNext = replay;
        RestartSong();
    }

    /// <summary>Paused while watching: nothing to practice or switch.</summary>
    private System.Collections.Generic.List<MenuEntry> WatchPauseMenu() => new()
    {
        new("resume", new MenuItem("RESUME", "", "Keep watching from here."), BeginResume),
        new("restart", new MenuItem("WATCH FROM THE TOP"), () => Rewatch(_watch!)),
        new("part", new MenuItem("PLAY IT MYSELF", "", "Pick your part and play this song."), () => LeaveStage(toPart: true)),
        new("songs", new MenuItem("BACK TO SONGS", "", "The setlist opens on this song."), () => LeaveStage(toPart: false)),
        new("quit", new MenuItem("QUIT TO MENU"), () => EnterMenu("", "")),
    };

    // --- Your best run ----------------------------------------------------------------------------------------------

    /// <summary>The run just recorded beat this PC's best on the part: its replay is the one to race now.</summary>
    private void KeepBestReplay(string scoreKey, Part part)
    {
        if (_lastReplay is not { Outcome: "completed" } replay)
        {
            return;
        }

        try
        {
            Bests.Save(scoreKey, part, replay);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[replay] couldn't keep the best run: {e.Message}");
        }
    }

    /// <summary>As the notes load: judge the best run again in the background, for its score at every moment.</summary>
    private void RaiseGhost(Chart chart)
    {
        if (_shot != null)
        {
            return; // a shot brings its own (--look=ghost)
        }

        _ghost = null;
        if (_onTour || _settings.Race == Rival.Off || !ReplaysAllowed || ModsFor(P1.Part.Instrument).Any || Rewatching)
        {
            return;
        }

        var best = Bests.Load(ScoreKeyFor(P1, _songKey), P1.Part) is { } kept && SameChart(kept, chart) ? kept : null;
        if (_settings.Race == Rival.Friend && _account.SignedIn && FingerprintOf(chart) is { } fingerprint)
        {
            var (friends, ct) = (Friends, _friendsCts.Token);
            _ghost = Task.Run(async () =>
            {
                GhostRun? friend = null;
                try
                {
                    friend = await friends.GhostAsync(fingerprint, best?.ClaimedScore ?? 0, ct);
                }
                catch (Exception e) when (e is System.Net.Http.HttpRequestException or OperationCanceledException)
                {
                    // Offline: race your own best instead.
                }

                return friend ?? (best == null ? null : GhostRun.From(best, "YOUR BEST"));
            });
        }
        else if (best != null)
        {
            _ghost = Task.Run(() => (GhostRun?)GhostRun.From(best, "YOUR BEST"));
        }
    }

    /// <summary>The rows on part select's MODIFIERS: race a run, or watch your best.</summary>
    private MenuEntry[] ReplayEntries()
    {
        if (_partSong is not { } song || Multi)
        {
            return Array.Empty<MenuEntry>();
        }

        // The part under the cursor: the difficulty is the one it would open on until that's being picked.
        var row = P1.Step == 0 ? PartRowOf(P1, P1.Part.Difficulty) : P1.Difficulty;
        var have = PartDifficulties(P1);
        var part = new Part(_partChoices[Math.Clamp(P1.Instrument, 0, _partChoices.Count - 1)].Instrument, have[Math.Clamp(row, 0, have.Count - 1)]);
        var mods = ModsFor(part.Instrument);
        var has = !mods.Any && Bests.Has(song.TrackKey, part);
        var why = mods.Any && (mods with { Feel = HitFeel.Standard }).Any == false ? "Only with the standard HIT FEEL. It's in Settings → GAMEPLAY."
            : mods.Any ? "Only on a song played as it was charted: take the modifiers off."
            : $"Finish {PartLabel(part)} once and your best run is kept to race and to watch.";
        return new[]
        {
            new MenuEntry("ghost", new MenuItem("RACE", _settings.Race switch { Rival.Best => "MY BEST", Rival.Friend => "A FRIEND", _ => "OFF" }, _settings.Race switch
                {
                    _ when mods.Any => why,
                    Rival.Friend when !_account.SignedIn => "Sign in to race your friends. Until then you race your own best run.",
                    Rival.Friend => "The friend whose best is just above yours. If none of them have played it, you race your own best.",
                    Rival.Best => has ? "See how far ahead of your best run you are, all the way through." : why,
                    _ => "Nobody to race: just your score.",
                }, Adjustable: true),
                () => StepRace(1), StepRace),
            new MenuEntry("watchbest", new MenuItem("WATCH MY BEST", "", has ? $"Your best run on {PartLabel(part)}, press for press." : why, Enabled: has), () => WatchBest(song, part)),
        };
    }

    private void StepRace(int d)
    {
        _settings.Race = (Rival)(((int)_settings.Race + Math.Sign(d) + 3) % 3);
        _settings.Save();
    }

    private void WatchBest(SongEntry song, Part part)
    {
        if (Bests.Load(song.TrackKey, part) is not { } best)
        {
            Toast("That run can't be read", "Your next best run replaces it.");
            return;
        }

        CloseMods();
        P1.Part = part;
        _partSong = null;
        _watchNext = best;
        StartSong(song);
    }

    // --- On stage ---------------------------------------------------------------------------------------------------

    private void ApplyReplayToHud(HudModel m)
    {
        m.Ghost = "";
        if (Rewatching && _phase is Phase.Intro or Phase.Playing or Phase.Paused)
        {
            m.ModsLabel = "WATCHING YOUR RUN";
        }

        if (_phase != Phase.Playing || _ghost is not { IsCompletedSuccessfully: true, Result: { Final: > 0 } ghost })
        {
            return;
        }

        var ahead = P1.Judge.Score - ghost.At(SongTimeAt(Now));
        m.Ghost = $"{(ahead > 0 ? "+" : ahead < 0 ? "−" : "")}{Math.Abs(ahead):N0} VS {ghost.Name.ToUpperInvariant()}";
        m.GhostAhead = Math.Sign(ahead);
    }
}
