using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>A tour played as a room (docs/online-multiplayer.md, "Tours"): the host's gig reaching every PC, and how it went.</summary>
public class RoomTourTests
{
    private double _t = 1_000;
    private readonly LoopbackRelay _relay;

    public RoomTourTests() => _relay = new LoopbackRelay(() => _t + 1_700_000_000_000, seed: 7) { PassesHost = true };

    private static readonly RoomTour Gig = new("artist|song|200", "The Sticky Floor", 2, 0, 1, new TourGoal(GoalKind.Streak, 14), 50, 10, true);

    private (RoomClient Client, IRoomTransport Line) Pc(string name, string? code = null, string? token = null)
    {
        var line = _relay.Connect();
        var pc = new RoomClient(line, () => _t, name, token, "test", code);
        Drain(pc);
        return (pc, line);
    }

    private static List<RoomEvent> Drain(RoomClient c)
    {
        c.Poll();
        var events = new List<RoomEvent>();
        while (c.TryEvent(out var e))
        {
            events.Add(e);
        }

        return events;
    }

    private static void DrainAll(params RoomClient[] pcs)
    {
        for (var i = 0; i < 3; i++)
        {
            foreach (var pc in pcs)
            {
                Drain(pc);
            }
        }
    }

    [Fact]
    public void The_hosts_gig_and_how_it_went_reach_every_pc()
    {
        var (a, _) = Pc("Alex", token: "a");
        var (b, _) = Pc("Sam", a.Code);
        DrainAll(a, b);

        a.SetTour(Gig);
        Assert.Contains(Drain(b), e => e is RoomTourChanged);
        Assert.Equal(Gig, b.Tour);

        a.SetTour(Gig); // nothing new
        Assert.DoesNotContain(Drain(b), e => e is RoomTourChanged);

        var played = Gig with { Result = new RoomTourResult(true, 31, 420, 3, false) };
        a.SetTour(played);
        Drain(b);
        Assert.Equal(played, b.Tour);

        a.SetTour(null);
        Drain(b);
        Assert.Null(b.Tour);
    }

    [Fact]
    public void A_pc_that_joins_hears_the_gig()
    {
        var (a, _) = Pc("Alex", token: "a");
        a.SetTour(Gig);
        a.PickSong(new RoomSong(Gig.Key, "Song", "Artist", "hash"));
        var (b, _) = Pc("Sam", a.Code);
        DrainAll(a, b);
        DrainAll(a, b);
        Assert.Equal(Gig, b.Tour);
        Assert.Equal(Gig.Key, b.Song?.Key);
    }

    [Fact]
    public void Only_the_host_takes_the_room_on_tour()
    {
        var (a, _) = Pc("Alex", token: "a");
        var (b, bLine) = Pc("Sam", a.Code);
        var (c, _) = Pc("Kim", a.Code);
        DrainAll(a, b, c);
        b.SetTour(Gig);
        Assert.Null(b.Tour);
        bLine.Send(RoomTour.Message(Gig, null).ToJsonString());
        DrainAll(a, b, c);
        Assert.Null(a.Tour);
        Assert.Null(c.Tour);
    }

    [Fact]
    public void A_new_host_starts_off_tour()
    {
        var (a, _) = Pc("Alex", token: "a");
        var (b, _) = Pc("Sam", a.Code, "b");
        a.SetTour(Gig);
        DrainAll(a, b);
        a.PassHost(b.You);
        DrainAll(a, b);
        Assert.True(b.IsHost);
        Assert.Null(b.Tour);
        Assert.Null(a.Tour);
    }

    [Fact]
    public void Numbers_past_what_a_tour_asks_are_held_to_it()
    {
        var m = RoomTour.Message(Gig with { Stop = 90, ExtraMs = 5_000, SurgeStart = -4, Goal = new TourGoal(GoalKind.Crowd, 900), Result = new RoomTourResult(true, 9_000, int.MaxValue, 99, false) }, null);
        var t = RoomTour.Parse(m)!;
        Assert.Equal((Tour.Stops - 1, 20, 0, 100), (t.Stop, t.ExtraMs, t.SurgeStart, t.Goal.Percent));
        Assert.Equal((100, RoomTour.MaxFans, Tour.MaxChances), (t.Result!.Percent, t.Result.Fans, t.Result.Chances));
        m["goal"] = "juggling"; // a newer game's
        Assert.Null(RoomTour.Parse(m));
        Assert.Null(RoomTour.Parse(new JsonObject { ["type"] = "tour" }));
    }

    [Fact]
    public void No_song_pays_more_than_a_room_passes_on()
    {
        var songs = Enumerable.Range(0, 9).Select(i => new TourSong($"s{i}", $"S{i}", "A", 200, 3 + i)).ToList();
        var tour = new Tour { Fans = 2_000_000 };
        tour.Start(1, "", songs);
        tour.Run!.Stop = Tour.Stops - 1;
        tour.Run.Boosts.AddRange(new[] { TourBoost.WordOfMouth, TourBoost.WordOfMouth, TourBoost.LongShot });
        tour.DrawGigs(songs);
        tour.Play(2);
        var o = tour.SongEnded(new[] { new TourSeat(400, 400, 400, 400, 400, 1, Difficulty.ExpertPlus) }, true, songs)!;
        Assert.InRange(o.Fans, 10_000, RoomTour.MaxFans);
    }

    [Fact]
    public void Playing_another_bands_gig_brings_its_fans_and_opens_its_venues()
    {
        var mine = new Tour { Fans = 400 };
        Assert.Equal("LOCAL HEROES", mine.PlayedWith(4, 150));
        Assert.Equal(550, mine.Fans);
        Assert.Equal(5, mine.Furthest);
        Assert.Contains(VenueSize.Theater, mine.Rooms());
        Assert.Equal("", mine.PlayedWith(0, 0)); // missed: still been there
        Assert.Equal((550, 5, 0), (mine.Fans, mine.Furthest, mine.Tours));
    }

    [Fact]
    public void Snapshots_carry_what_streak_and_perfect_goals_count()
    {
        var (a, _) = Pc("Alex", token: "a");
        var (b, _) = Pc("Sam", a.Code);
        DrainAll(a, b);
        a.MapSeats(new Dictionary<int, (int, int)> { [1] = (b.You, 0) });
        b.Publish(new SeatSnapshot(0, 1, new Part(Instrument.Guitar, Difficulty.Hard), true, 500, 4, 2, 0.6f, 0, false, 90, false, 40, 2, new NoteMark[42], MaxStreak: 31, Perfects: 25));
        _t += 100;
        DrainAll(b, a);
        Assert.True(a.TryLatest(1, out var s));
        Assert.Equal((31, 25), (s.MaxStreak, s.Perfects));
    }
}
