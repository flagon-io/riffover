using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// TOUR (<see cref="Tour"/>), from the band's page: eight stops through the player's own songs, drawn as three cards at a
/// time (Hud.Tour.cs): the gigs on offer, the boosts to pick from, or the set being played. A gig's song goes through part
/// select like any other, so a band on this PC tours together; the results say whether the goal was met and lead back here.
/// In a room, the host's tour takes everyone along (Main.RoomTour.cs). Kept in user://tour.json. MODIFIERS don't apply on tour; its own boosts go through <see cref="RunMods"/>.
/// </summary>
public partial class Main
{
    private Tour _tour = new();

    /// <summary>The song in part select or on stage is a gig's.</summary>
    private bool _onTour;

    /// <summary>How the gig's song just played went, while the results show it.</summary>
    private TourOutcome? _tourOutcome;

    /// <summary>Which songs a new tour books: "" for all, or a songlist.</summary>
    private string _tourFrom = "";

    private static string TourPath => ProjectSettings.GlobalizePath("user://tour.json");

    private void SaveTour()
    {
        if (ShotRequested)
        {
            return;
        }

        try
        {
            _tour.Save(TourPath);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[tour] couldn't save: {e.Message}");
        }
    }

    // --- Its songs ----------------------------------------------------------------------------------------------------

    /// <summary>What a tour can book: songs with something to play that can be played on this PC, over a minute long.</summary>
    private List<TourSong> TourSongs(string from)
    {
        if (_shotTourSongs != null)
        {
            return _shotTourSongs;
        }

        // The menus ask every frame, and a big library takes a while to go through.
        var together = TouringTogether;
        if (_tourSongsFor != (together, _library.Count) || Now - _tourSongsAt > 2)
        {
            _tourSongsKept.Clear();
            (_tourSongsFor, _tourSongsAt) = ((together, _library.Count), Now);
        }

        if (!_tourSongsKept.TryGetValue(from, out var kept))
        {
            _tourSongsKept[from] = kept = together && FindTourSongs(from, ShareableSongs()) is { Count: >= Tour.MinSongs } all ? all : FindTourSongs(from, _library);
        }

        return kept;
    }

    private readonly Dictionary<string, List<TourSong>> _tourSongsKept = new();
    private (bool Together, int Library) _tourSongsFor;
    private double _tourSongsAt;

    private List<TourSong> FindTourSongs(string from, IReadOnlyCollection<SongEntry> songs)
    {
        var on = from.Length == 0 ? null : _songlists.Songs(from).Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        return songs.Where(s => (on == null || on.Contains(s.TrackKey)) && s.DurationSec >= 60 && CanPlayHere(s))
            .Select(s => new TourSong(s.TrackKey, s.Title, s.Artist, s.DurationSec,
                s.Parts.Where(p => p.Key != Instrument.Vocals).Select(p => p.Value.LastOrDefault(n => n > 0) / s.DurationSec).DefaultIfEmpty(0).Max()))
            .Where(s => s.Nps > 0).ToList();
    }

    private List<TourSong>? _shotTourSongs;

    private List<TourSong> TourSongs() => TourSongs(_tour.Run?.From ?? _tourFrom) is { Count: >= Tour.MinSongs } mine ? mine : TourSongs("");

    // --- The page -----------------------------------------------------------------------------------------------------

    /// <summary>The band page's row.</summary>
    private MenuEntry TourEntry()
    {
        var enough = TourSongs("").Count >= Tour.MinSongs;
        return new MenuEntry("tour", new MenuItem("TOUR",
            _tour.Run is { } run ? $"STOP {run.Stop + 1} OF {Tour.Stops}" : _tour.Tours > 0 ? Tour.Ranks[_tour.Rank].Name : "",
            enough && InRoom ? "Your tour, with everyone here on stage. You pick the gigs, everyone's playing counts, and everyone wins the fans."
                : enough ? "Eight stops through your own songs, from a garage to a stadium. Pick a gig, meet its goal and win fans. Miss three goals and it's over."
                : $"Needs {Tour.MinSongs} songs on your setlist. EXPLORE has free ones.", Enabled: enough), () => EnterTour());
    }

    /// <summary>What a rank brings: something for every tour, and a highway design.</summary>
    private static string OpensAt(int rank) =>
        string.Join(", and ", new[] { Tour.Ranks[rank].Unlock, BoardDesigns.OpenedAt(rank) is { } b ? $"the {b.Label} highway" : "" }.Where(t => t.Length > 0));

    private void EnterTour()
    {
        SettleRoomTour(now: true);
        RoomTourUnpick();
        _tourSongsAt = -10; // look again
        (_onTour, _tourOutcome) = (false, null);
        if (_tour.Run is { SongInSet: 0, Gig: not null } run)
        {
            run.Gig = null; // backed out before playing: any of the three is still open
        }

        _tour.Refresh(TourSongs());
        SaveTour();
        _phase = Phase.Tour;
        _menuSel.Remove(Phase.Tour);
        _tourGo = _tour.Run is { SongInSet: > 0 };
        if (_tour.Run is { SongInSet: > 0 and var next })
        {
            _menuSel[Phase.Tour] = $"set{next}"; // mid-set, on the next song
        }
    }

    /// <summary>The tour itself is on screen, not the page before it (START or CONTINUE).</summary>
    private bool _tourGo;

    private void TourBack()
    {
        _crowd.MenuBack();
        if (_tourGo)
        {
            _tourGo = false;
            _menuSel.Remove(Phase.Tour);
            return;
        }

        _tour.Last = null;
        SaveTour();
        EnterRoomScreen(online: _room != null);
        _menuSel[Phase.Room] = "tour";
    }

    private void GoOnTour()
    {
        _tourGo = true;
        _menuSel.Remove(Phase.Tour);
    }

    private void StartTour()
    {
        if (TourSongs(_tourFrom).Count < Tour.MinSongs)
        {
            _tourFrom = ""; // the list has been emptied since it was picked
        }

        _tour.Start(Random.Shared.Next(), _tourFrom, TourSongs(_tourFrom));
        SaveTour();
        GoOnTour();
        GD.Print($"[tour] started: {TourSongs().Count} songs, rank {Tour.Ranks[_tour.Rank].Name}");
    }

    private List<MenuEntry> TourMenu()
    {
        if (!_tourGo || _tour.Run is not { } run)
        {
            return TourLobbyMenu();
        }

        var songs = TourSongs().ToDictionary(s => s.Key, StringComparer.Ordinal);
        if (run.BoostOffers.Count > 0)
        {
            return run.BoostOffers.Select((b, i) =>
            {
                var (name, text) = Tour.Describe(b);
                return new MenuEntry($"boost{i}", new MenuItem(name, "TAKE IT", $"{text} For the rest of the tour.", Badge: run.Count(b) > 0 ? "BOOST  ·  ONCE MORE" : "BOOST"), () =>
                {
                    _tour.TakeBoost(i, TourSongs());
                    SaveTour();
                    _menuSel.Remove(Phase.Tour);
                });
            }).ToList();
        }

        if (run.Gig is { } gig)
        {
            // Mid-set: its songs, the next one lit.
            return gig.Songs.Select((key, i) => new MenuEntry($"set{i}", new MenuItem(TitleOf(key), i == run.SongInSet ? "PLAY IT" : "",
                $"{SongLine(key)}\n\n{_tour.GoalOf(gig).Text}.", Enabled: i == run.SongInSet,
                Badge: i < run.SongInSet ? "PLAYED" : $"SONG {i + 1} OF {gig.Songs.Count}"), PlayGigSong)).ToList();
        }

        return run.Offers.Select((o, i) => new MenuEntry($"gig{i}", new MenuItem(
            o.Songs.Count == 1 ? TitleOf(o.Songs[0]) : $"{o.Songs.Count}-SONG SET", $"+{_tour.FansOf(o):N0} FANS",
            (o.Songs.Count == 1 ? SongLine(o.Songs[0]) : string.Join(", ", o.Songs.Select(TitleOf))) + $"\n\n{_tour.GoalOf(o).Text}{(o.Songs.Count > 1 ? ", every song" : "")}.",
            Badge: o.Venue.ToUpperInvariant()), () =>
            {
                _tour.Play(i);
                PlayGigSong();
            })).ToList();

        string TitleOf(string key) => songs.TryGetValue(key, out var s) ? s.Title : "?";
        string SongLine(string key) => songs.TryGetValue(key, out var s) ? $"{Short(s.Artist, 34)}  ·  {FormatTime(s.Seconds)}" : "";
    }

    /// <summary>Before a tour, between tours, and coming back to one.</summary>
    private List<MenuEntry> TourLobbyMenu()
    {
        if (_tour.Run is { } run)
        {
            var others = !TouringTogether || run.BoostOffers.Count > 0 ? null : new MenuEntry("others", new MenuItem("OTHER SONGS", "SWAP THEM",
                run.SongInSet > 0 ? "Someone here can't play the next song? This puts another in its place. It costs nothing." : "Someone here can't play what's on offer? This draws three other gigs. It costs nothing.", Badge: "THE ROOM"), () =>
            {
                _tour.OtherSongs(TourSongs());
                SaveTour();
                GoOnTour();
            });
            var menu = new List<MenuEntry>
            {
                new("go", new MenuItem("BACK ON THE ROAD", "CONTINUE",
                    $"Stop {run.Stop + 1} of {Tour.Stops}, {run.Chances} chance{(run.Chances == 1 ? "" : "s")} left and {run.Fans:N0} fans won so far.", Badge: "YOUR TOUR"), GoOnTour),
                new("end", new MenuItem("CALL IT OFF", "END THIS TOUR", "Ends this tour here so you can start another. The fans you've won stay yours.", Badge: "START OVER"),
                    () => AskFirst(new ConfirmQuestion("END THIS TOUR?", $"It ends at stop {run.Stop + 1} of {Tour.Stops}. Your {run.Fans:N0} fans stay yours.", "END IT", "", "Tour"), () =>
                    {
                        _tour.Stop();
                        SaveTour();
                        _menuSel.Remove(Phase.Tour);
                    })),
            };
            if (others != null)
            {
                menu.Insert(1, others);
            }

            return menu;
        }

        var count = TourSongs(_tourFrom).Count;
        var name = _tourFrom.Length == 0 ? "ALL YOUR SONGS" : _songlists.Find(_tourFrom)?.Name.ToUpperInvariant() ?? "ALL YOUR SONGS";
        return new List<MenuEntry>
        {
            new("start", new MenuItem(_tour.Last == null ? "HIT THE ROAD" : "GO AGAIN", "START THE TOUR",
                "Eight stops. At each, pick one of three gigs and meet its goal. Win, and take a boost with you. Miss three goals and the tour's over.", Badge: "NEW TOUR"), StartTour),
            new("from", new MenuItem(name, "CHANGE", $"{count} songs to book from, the easy ones first. Tour with everything, your favorites, or any songlist with {Tour.MinSongs} songs or more.",
                Badge: "SONGS", Adjustable: false), StepTourFrom),
        };
    }

    private void StepTourFrom()
    {
        var from = new List<string> { "" };
        from.AddRange(_songlists.Lists.Where(l => TourSongs(l.Id).Count >= Tour.MinSongs).Select(l => l.Id));
        if (from.Count == 1)
        {
            Toast("No songlist is long enough yet", $"Put {Tour.MinSongs} songs in FAVORITES or a list of yours: F3 or Orange on the setlist.");
        }

        _tourFrom = from[(from.IndexOf(_tourFrom) + 1) % from.Count];
    }

    // --- A gig --------------------------------------------------------------------------------------------------------

    /// <summary>The gig's next song: the band picks parts, and it starts.</summary>
    private void PlayGigSong()
    {
        if (_tour.SongNow is not { } key || _library.FirstOrDefault(s => s.TrackKey == key) is not { } song)
        {
            _tour.Refresh(TourSongs());
            return;
        }

        SaveTour();
        EnterPartSelect(song, Phase.Tour);
    }

    /// <summary>What the tour's boosts change about playing. The rest change the goals and the fans.</summary>
    private RunMods TourMods() => RunMods.None with
    {
        Feel = InRoom ? HitFeel.Standard : _settings.HitFeel, // a room plays by one feel
        SurgeStart = Math.Min(100, 50 * (_tour.Run?.Count(TourBoost.HotStart) ?? 0)),
        ExtraMs = 10 * (_tour.Run?.Count(TourBoost.LooseHands) ?? 0),
    };

    private bool LoyalCrowd => _onTour ? _tour.Run?.Count(TourBoost.LoyalCrowd) > 0 : _roomTour?.Loyal == true;

    /// <summary>Everyone on stage, but players on other PCs who dropped out or left the song.</summary>
    private List<TourSeat> TourBand(bool over) => OnStage.Where(p => !p.Remote || _room?.IsQuiet(p.Index) == false)
        .Select(p => p.Remote ? RemoteTourSeat(p, over) : new TourSeat(p.Seat.Hits, over ? p.Seat.Playable : p.Seat.Hits + StateOf(p).Misses, p.Seat.Playable,
        p.Seat.MaxStreak, p.Seat.Perfects, p.Seat.Out ? 0 : p.Health.Value, p.Part.Difficulty)).ToList();

    /// <summary>The results are coming up (or the band walked off): did they meet the goal?</summary>
    private void TourSongEnded(bool finished)
    {
        if (_onTour && !Rewatching && !RoomTourWaits(finished))
        {
            DecideGig(finished);
        }
    }

    private void DecideGig(bool finished)
    {
        _tourSettleAt = 0;
        _tourOutcome = _tour.SongEnded(TourBand(over: true), finished, TourSongs());
        _onTour = false;
        SaveTour();
        if (_tourOutcome is { } o)
        {
            ShareTourResult(o);
            GD.Print($"[tour] {(o.Met ? "met" : "missed")} {o.Goal.Kind} {o.Percent}/{o.Goal.Percent}, +{o.Fans} fans, {o.ChancesLeft} chances{(o.TourDone ? ", over" : "")}");
        }
    }

    /// <summary>Paused at a gig: keep playing, or walk off. No restart or practice: a gig is played once.</summary>
    private List<MenuEntry> TourPauseMenu() => new()
    {
        new("resume", new MenuItem("RESUME", "", "Count back in from here."), BeginResume),
        new("leave", new MenuItem("LEAVE THE GIG", "", "Walks off stage. It counts as a missed goal: one chance gone."), () =>
        {
            LogJudge();
            FinishReplay("quit", SongTimeAt(Now));
            TourSongEnded(finished: false);
            var left = _tourOutcome;
            EnterMenu("", "");
            EnterTour();
            _tourGo = _tour.Run != null;
            Toast("You left the gig", ChancesLine(left));
        }),
    };

    private static string ChancesLine(TourOutcome? o) => o is { ChancesLeft: > 0 and var n } ? $"{n} chance{(n == 1 ? "" : "s")} left." : "That was the last chance. The tour's over.";

    /// <summary>The results' way on.</summary>
    private MenuEntry? TourResultsEntry() => _tourOutcome is not { } o ? null
        : new MenuEntry("tour", new MenuItem(o.TourDone ? "THE TOUR'S OVER" : !o.GigDone ? "NEXT SONG" : o.Met ? "PICK A BOOST" : "PICK ANOTHER GIG",
            o.Met ? "GOAL MET" : "GOAL MISSED"), () =>
            {
                EnterTour();
                _tourGo = _tour.Run != null;
            });

    // --- On screen ----------------------------------------------------------------------------------------------------

    private void ApplyTourToHud(HudModel m)
    {
        m.TourResult = _phase == Phase.Results && _tourOutcome is { } o
            ? new TourResultHud(o.Met, o.Met ? "GOAL MET" : o.TourDone ? "THE TOUR'S OVER" : "GOAL MISSED",
                $"{o.Goal.Text}. {(o.Met ? "You did" : "You got to")} {o.Percent}%.",
                o.NewRank.Length > 0 ? $"+{o.Fans:N0} FANS  ·  NOW {o.NewRank}" : o.Met ? $"+{o.Fans:N0} FANS" : o.TourDone ? "NO CHANCES LEFT" : $"{o.ChancesLeft} CHANCE{(o.ChancesLeft == 1 ? "" : "S")} LEFT")
            : RoomTourResultHud(); // Main.RoomTour.cs
        if (_phase == Phase.Playing && GoalNow is { } goal)
        {
            var at = goal.Of(TourBand(over: false));
            m.Ghost = $"GOAL {goal.Percent}% {goal.Short}  ·  {at}%";
            m.GhostAhead = at >= goal.Percent ? 1 : goal.Kind == GoalKind.Streak ? 0 : -1; // a streak only ever grows: not behind, not there yet
        }

        if (_shotGoal)
        {
            (m.Ghost, m.GhostAhead) = ("GOAL 72% PERFECT  ·  81%", 1);
        }

        if (_phase != Phase.Tour)
        {
            m.Tour = null;
            return;
        }

        var run = _tour.Run;
        var rank = _tour.Rank;
        var next = rank + 1 < Tour.Ranks.Length ? Tour.Ranks[rank + 1] : default;
        var (from, to) = (Tour.Ranks[rank].Fans, next.Fans);
        var stopName = run == null ? "" : Tour.SizeOf(run.Stop) switch { var s => Tour.SizeName(s) };
        m.Tour = new TourHud(
            run == null ? _tour.Last is { } last ? last.Finished ? "YOU PLAYED THE STADIUM" : $"THE TOUR ENDED AT STOP {last.Stop}" : "YOUR SONGS, ON THE ROAD"
                : !_tourGo ? "YOUR SONGS, ON THE ROAD"
                : run.BoostOffers.Count > 0 ? run.Stop == 0 && run.Boosts.Count == 0 ? "BEFORE YOU GO" : "GIG WON"
                : run.Gig != null ? run.Gig.Venue.ToUpperInvariant() : $"STOP {run.Stop + 1} OF {Tour.Stops}  ·  {stopName}",
            run == null ? _tour.Last is { Fans: var won } ? $"{won:N0} FANS WON" : "TOUR"
                : !_tourGo ? "TOUR" : run.BoostOffers.Count > 0 ? "PICK A BOOST" : run.Gig != null ? $"SONG {run.SongInSet + 1} OF {run.Gig.Songs.Count}" : "PICK A GIG",
            run?.Stop ?? (_tour.Last is { Finished: true } ? Tour.Stops : -1), run?.Chances ?? 0,
            $"{_tour.Fans:N0}", Tour.Ranks[rank].Name,
            to > from ? (float)((_tour.Fans - from) / (double)(to - from)) : 1,
            to > from ? $"{to - _tour.Fans:N0} MORE FOR {next.Name}: {OpensAt(rank + 1)}" : OpensAt(rank),
            run == null || run.Boosts.Count == 0 ? "" : string.Join("  ·  ", run.Boosts.GroupBy(b => b).Select(g => Tour.Describe(g.Key).Name + (g.Count() > 1 ? $" ×{g.Count()}" : ""))));
    }
}
