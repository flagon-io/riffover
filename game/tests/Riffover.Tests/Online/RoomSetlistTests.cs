using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>A songlist played as a room (docs/online-multiplayer.md, "Songlists"): the host's list reaching every PC.</summary>
public class RoomSetlistTests
{
    private double _t = 1_000;
    private readonly LoopbackRelay _relay;

    public RoomSetlistTests() => _relay = new LoopbackRelay(() => _t + 1_700_000_000_000, seed: 7) { PassesHost = true };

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

    private static RoomSetlist List(int at, int count = 3) =>
        new("Friday", Enumerable.Range(1, count).Select(i => new RoomSetlistSong($"artist|song {i}|200", $"Song {i}", "Artist")).ToList(), at);

    [Fact]
    public void The_hosts_list_reaches_every_pc_and_moves_along()
    {
        var (a, _) = Pc("Chase", token: "a");
        var (b, _) = Pc("Sam", a.Code);
        DrainAll(a, b);

        a.SetSetlist(List(0));
        Assert.Contains(Drain(b), e => e is RoomSetlistChanged);
        Assert.Equal(List(0).Songs, b.Setlist!.Songs);
        Assert.Equal(("Friday", 0, "Song 1", "Song 2"), (b.Setlist.Name, b.Setlist.At, b.Setlist.Current!.Title, b.Setlist.Next!.Title));

        a.SetSetlist(List(2));
        Drain(b);
        Assert.Equal(2, b.Setlist!.At);
        Assert.Null(b.Setlist.Next); // the last song

        a.SetSetlist(null);
        Assert.Contains(Drain(b), e => e is RoomSetlistChanged);
        Assert.Null(b.Setlist);
    }

    [Fact]
    public void A_pc_that_joins_hears_the_list_before_the_pick()
    {
        var (a, _) = Pc("Chase", token: "a");
        a.SetSetlist(List(1));
        a.PickSong(new RoomSong("artist|song 2|200", "Song 2", "Artist", "hash"));
        var (b, _) = Pc("Sam", a.Code);
        DrainAll(a, b);
        DrainAll(a, b);
        Assert.Equal(1, b.Setlist?.At);
        Assert.Equal("artist|song 2|200", b.Song?.Key);
    }

    [Fact]
    public void Only_the_host_sets_the_list()
    {
        var (a, _) = Pc("Chase", token: "a");
        var (b, bLine) = Pc("Sam", a.Code);
        DrainAll(a, b);
        a.SetSetlist(List(0));
        DrainAll(a, b);

        // A guest's setlist message: the relay drops it, and the host's list stands.
        bLine.Send(new JsonObject { ["type"] = "setlist" }.ToJsonString());
        DrainAll(a, b);
        Assert.Equal("Friday", a.Setlist?.Name);
        Assert.Equal("Friday", b.Setlist?.Name);
    }

    [Fact]
    public void A_new_host_carries_on_with_the_list()
    {
        var (a, _) = Pc("Chase", token: "a");
        var (b, _) = Pc("Sam", a.Code, token: "b");
        DrainAll(a, b);
        a.SetSetlist(List(1));
        DrainAll(a, b);
        a.Leave();
        DrainAll(b);
        Assert.True(b.IsHost);
        Assert.Equal(1, b.Setlist?.At);
    }

    [Fact]
    public void A_long_list_is_cut_to_what_a_message_carries()
    {
        var (a, _) = Pc("Chase", token: "a");
        var (b, _) = Pc("Sam", a.Code);
        DrainAll(a, b);
        a.SetSetlist(List(0, count: RoomSetlist.MaxSongs + 50));
        DrainAll(a, b);
        Assert.Equal(RoomSetlist.MaxSongs, a.Setlist!.Songs.Count);
        Assert.Equal(RoomSetlist.MaxSongs, b.Setlist!.Songs.Count);
    }
}
