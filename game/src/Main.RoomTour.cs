using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// A tour played as a room (docs/online-multiplayer.md, "Tours"): the host's own tour (Main.Tour.cs), with everyone in the
/// room on stage. The host picks the gigs and boosts; every PC hears the gig (<see cref="RoomClient.Tour"/>) before its
/// song's pick, so the goal, the boosts and the venue are the same for all. Everyone's playing counts towards the goal, and
/// everyone wins the fans, each for their own band. The host's game decides how it went a moment after the song, once the
/// other PCs' last notes are in.
/// </summary>
public partial class Main
{
    /// <summary>How long the host waits after a gig's song for the other PCs' last notes, in seconds.</summary>
    private const double RoomTourSettleSec = 1.5;

    /// <summary>The host's gig this PC is at (a guest's, or one that watches), kept from its pick until the menus.</summary>
    private RoomTour? _roomTour;

    /// <summary>This PC's players played the gig <see cref="_roomTourKey"/>, so its fans are theirs too. Kept until they're in, also past the results.</summary>
    private bool _roomTourFans;

    private string _roomTourKey = "";

    /// <summary>When the host's game decides how the gig's song went (seconds), or 0.</summary>
    private double _tourSettleAt;

    /// <summary>The rank a guest's band rose to with the gig's fans, for the results.</summary>
    private string _roomTourRank = "";

    /// <summary>A room to tour with: the gigs keep to songs the others can get.</summary>
    private bool TouringTogether => _room is { InRoom: true, IsHost: true, Pcs.Count: > 1 };

    /// <summary>The goal of the song on stage: this PC's own tour, or the host's.</summary>
    private TourGoal? GoalNow => _onTour ? _tour.Run?.Gig is { } gig ? _tour.GoalOf(gig) : null
        : _roomTour is { Result: null } t && _room is { InRoom: true, Tour: not null } ? t.Goal : null;

    /// <summary>The songs the other PCs can get if they haven't got them: free ones from Explore, and folders with their own audio.</summary>
    private List<SongEntry> ShareableSongs()
    {
        var free = _catalog.Installed.Values.Select(KeyOfCatalog).ToHashSet(StringComparer.Ordinal);
        return _library.Where(s => free.Contains(s.TrackKey) || HasOwnAudioFiles(s)).ToList();
    }

    /// <summary>The host's pick is a gig's song, or isn't: the room hears which before the pick.</summary>
    private void RoomTourPick(SongEntry song)
    {
        if (_room is not { InRoom: true, IsHost: true } room)
        {
            return;
        }

        if (_onTour && _tour.Run is { Gig: { } gig } run)
        {
            if (room.Setlist != null)
            {
                StopRoomSetlist(); // one or the other
            }

            var mods = TourMods();
            room.SetTour(new RoomTour(song.TrackKey, gig.Venue, run.Stop, run.SongInSet, gig.Songs.Count, _tour.GoalOf(gig), mods.SurgeStart, mods.ExtraMs, LoyalCrowd));
        }
        else
        {
            room.SetTour(null);
        }
    }

    /// <summary>The host went back to choose another gig: the one that was picked is off.</summary>
    private void RoomTourUnpick()
    {
        if (_room is { InRoom: true, IsHost: true, Tour: not null } room)
        {
            room.SetTour(null);
            room.ClearSong();
        }
    }

    /// <summary>A guest opens or starts a song: it's the host's gig, or it isn't.</summary>
    private void TakeRoomTour(string songKey, bool starting)
    {
        _roomTour = _room is { InRoom: true, IsHost: false, Tour: { Result: null } t } && t.Key == songKey ? t : null;
        _roomTourFans = starting && _roomTour != null && !Spectating;
        _roomTourKey = _roomTour?.Key ?? "";
        _roomTourRank = "";
    }

    private void OnRoomTour(RoomClient room, RoomTour? heard)
    {
        if (room.IsHost || heard is not { } t)
        {
            return;
        }

        if (t.Result is not { } result)
        {
            Toast($"{room.NameOf(room.Host)}'s tour: {t.Venue}", $"{t.Goal.Text}, all of you together.");
            return;
        }

        var here = _roomTour?.Key == t.Key;
        if (here)
        {
            _roomTour = t;
        }

        if (here && _phase is Phase.Intro or Phase.Playing or Phase.Paused && !result.Met)
        {
            Toast($"{room.NameOf(room.Host)} left the gig", "That's a missed goal for the tour. Play on: the song still counts for you.");
        }

        if (!_roomTourFans || _roomTourKey != t.Key)
        {
            return;
        }

        _roomTourFans = false;
        _roomTourRank = _tour.PlayedWith(t.Stop, result.Fans);
        SaveTour();
        if (!here && result.Met)
        {
            Toast($"Goal met: +{result.Fans:N0} fans", _roomTourRank.Length > 0 ? $"Your band is now {_roomTourRank}." : $"From {room.NameOf(room.Host)}'s tour."); // already off the results
        }

        GD.Print($"[tour] with {room.NameOf(room.Host)}: {(result.Met ? "met" : "missed")} {t.Goal.Kind} {result.Percent}/{t.Goal.Percent}, +{result.Fans} fans");
    }

    /// <summary>The host's song ended: wait for the others' last notes, unless there's nobody to wait for.</summary>
    private bool RoomTourWaits(bool finished)
    {
        if (!finished || _room is not { InRoom: true } || !OnStage.Any(p => p.Remote))
        {
            return false;
        }

        _tourSettleAt = Now + RoomTourSettleSec;
        return true;
    }

    /// <summary>Decides a gig that's waiting for the others' last notes: when it's time, or when the host moves on sooner.</summary>
    private void SettleRoomTour(bool now = false)
    {
        if (_tourSettleAt > 0 && (now || Now >= _tourSettleAt))
        {
            _tourSettleAt = 0;
            DecideGig(finished: true);
        }
    }

    /// <summary>The host tells the room how the gig's song went.</summary>
    private void ShareTourResult(TourOutcome o)
    {
        if (_room is { InRoom: true, IsHost: true, Tour: { } t } room)
        {
            room.SetTour(t with { Result = new RoomTourResult(o.Met, o.Percent, o.Fans, o.ChancesLeft, o.TourDone) });
        }
    }

    /// <summary>The results' first row: the host's way on, and what a guest is waiting for.</summary>
    private void RoomTourResultsEntries(List<MenuEntry> list)
    {
        if (_tourSettleAt > 0)
        {
            list.Add(new MenuEntry("tour", new MenuItem("COUNTING EVERYONE'S NOTES", Hint: "The last ones are coming in from the other PCs.", Enabled: false), () => { }));
        }
        else if (TourResultsEntry() is { } mine)
        {
            list.Add(mine);
        }
        else if (_roomTour != null && _room is { InRoom: true, IsHost: false, Tour: not null } room)
        {
            var host = room.NameOf(room.Host);
            list.Add(new MenuEntry("tourwait", new MenuItem(_roomTour.Result is { TourOver: true } ? "THE TOUR'S OVER" : "ON TOUR", _roomTour.Result is { TourOver: true } ? "" : $"STOP {_roomTour.Stop + 1} OF {Tour.Stops}",
                _roomTour.Result is { TourOver: true } ? $"{host} picks what's next." : $"{host} picks the next gig, and it opens here.", Enabled: false)));
        }
    }

    /// <summary>How the gig went, on a guest's results.</summary>
    private TourResultHud? RoomTourResultHud()
    {
        if (_phase != Phase.Results || _roomTour is not { Result: { } r } t)
        {
            return null;
        }

        return new TourResultHud(r.Met, r.Met ? "GOAL MET" : r.TourOver ? "THE TOUR'S OVER" : "GOAL MISSED", $"{t.Goal.Text}. {(r.Met ? "You did" : "You got to")} {r.Percent}%.",
            r.Met ? $"+{r.Fans:N0} FANS{(_roomTourRank.Length > 0 ? $"  ·  NOW {_roomTourRank}" : "")}"
                : r.TourOver ? "NO CHANCES LEFT" : $"{r.Chances} CHANCE{(r.Chances == 1 ? "" : "S")} LEFT");
    }

    /// <summary>A player on another PC, as the goal counts them.</summary>
    private TourSeat RemoteTourSeat(SeatPlay p, bool over)
    {
        var s = StateOf(p) as SeatSnapshot ?? SeatSnapshot.Empty(p.Index, p.Part);
        var judged = s.Hits + s.Misses;
        return new TourSeat(s.Hits, over && s.Out ? Math.Max(judged, s.Marks.Count) : judged, Math.Max(judged, s.Marks.Count), s.MaxStreak, s.Perfects, s.Out ? 0 : s.Health, p.Part.Difficulty);
    }
}
