using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Riffover.Game;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>
/// The game's room client against the real relay over a WebSocket (services/rooms). Runs only when
/// RIFFOVER_TEST_RELAY names one, e.g. ws://localhost:8787/rooms after `npm run dev` in services/rooms.
/// </summary>
public class RoomRelayTests
{
    private static readonly string? Relay = Environment.GetEnvironmentVariable("RIFFOVER_TEST_RELAY");

    private static double Now() => Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency;

    private static List<RoomEvent> Until(RoomClient c, Func<RoomClient, bool> done, List<RoomEvent>? into = null)
    {
        var events = into ?? new List<RoomEvent>();
        var watch = Stopwatch.StartNew();
        do
        {
            c.Poll();
            while (c.TryEvent(out var e))
            {
                events.Add(e);
            }

            if (done(c))
            {
                break;
            }

            Thread.Sleep(10);
        }
        while (watch.ElapsedMilliseconds < 5000);

        return events;
    }

    [Fact]
    public void Two_pcs_share_a_room_through_the_relay()
    {
        if (string.IsNullOrEmpty(Relay))
        {
            return; // no relay to talk to
        }

        using var host = new RoomClient(new WebSocketRoomTransport(new Uri(Relay)), Now, "Chase", Environment.GetEnvironmentVariable("RIFFOVER_TEST_RELAY_TOKEN"), "test", null);
        Until(host, c => c.InRoom || c.Closed);
        Assert.True(host.InRoom, "host in a room");

        using var guest = new RoomClient(new WebSocketRoomTransport(new Uri(Relay)), Now, "Sam", null, "test", RoomClient.Pretty(host.Code));
        Until(guest, c => c.InRoom || c.Closed);
        Assert.Equal(host.Code, guest.Code);

        Until(host, c => c.Pcs.Count == 2);
        Until(guest, c => c.Clock.Samples >= RelayClock.Keep);
        Assert.True(guest.Clock.Synced);
        Assert.InRange(guest.Clock.RoundTripMs, 0, 200);

        host.PickSong(new RoomSong("bug-eyes", "Bug Eyes", "Dredg", "abc"));
        var events = Until(guest, c => c.Song != null);
        Assert.Equal("abc", guest.Song!.Chart);

        guest.SendSeats(new[] { new RoomSeat(0, new Part(Riffover.Charts.Instrument.Drums, Riffover.Charts.Difficulty.Hard), true, "Sam") });
        guest.Publish(new SeatSnapshot(0, 1, new Part(Riffover.Charts.Instrument.Drums, Riffover.Charts.Difficulty.Hard), true, 500, 4, 2, 0.6f, 0, false, 90, false, 4, 0,
            new[] { NoteMark.Hit, NoteMark.Hit, NoteMark.Pending }));
        host.MapSeats(new() { [1] = (guest.You, 0) });
        var h = new List<RoomEvent>();
        for (var i = 0; i < 300 && !(host.TryLatest(1, out var s0) && s0.Score == 500); i++)
        {
            guest.Poll();
            Until(host, _ => true, h);
            Thread.Sleep(10);
        }

        Assert.True(host.TryLatest(1, out var snap), $"host events {string.Join(",", h.Select(e => e.ToString()))} guest closed {guest.Closed} host closed {host.Closed}");
        Assert.Equal((500, NoteMark.Hit), (snap.Score, snap.Mark(1)));

        var zip = new byte[120_000];
        new Random(5).NextBytes(zip);
        host.SendChart("bug-eyes", guest.You, zip);
        Until(guest, _ => events.OfType<RoomChartReceived>().Any(), events);
        Assert.Equal(zip, events.OfType<RoomChartReceived>().Single().Zip);

        host.Leave();
        Until(guest, c => c.Closed, events);
        Assert.Contains(events, e => e is RoomClosed { Code: "host-left" });
    }

    /// <summary>
    /// The host pushes a song folder to a guest who asked for it, paced under the relay's limit, and a third PC joins
    /// the same lobby; a PC the host removes is told. RIFFOVER_TEST_RELAY_TOKEN signs the host in, for a relay that
    /// needs an account to open a room (Riffover's own).
    /// </summary>
    [Fact]
    public void The_host_sends_a_song_folder_and_more_pcs_join_the_lobby()
    {
        if (string.IsNullOrEmpty(Relay))
        {
            return;
        }

        var token = Environment.GetEnvironmentVariable("RIFFOVER_TEST_RELAY_TOKEN");
        using var host = new RoomClient(new WebSocketRoomTransport(new Uri(Relay)), Now, "Chase", token, "test", null);
        Until(host, c => c.InRoom || c.Closed);
        Assert.True(host.InRoom, "host in a room");
        using var guest = new RoomClient(new WebSocketRoomTransport(new Uri(Relay)), Now, "Sam", null, "test", host.Code);
        using var third = new RoomClient(new WebSocketRoomTransport(new Uri(Relay)), Now, "Alex", null, "test", host.Code);
        Until(guest, c => c.InRoom || c.Closed);
        Until(third, c => c.InRoom || c.Closed);
        Until(host, c => c.Pcs.Count == 3);
        Assert.Equal(3, host.Pcs.Count);
        Until(third, c => c.Pcs.Count == 3);
        // A signed-in host shows by their account name, guests by the name they gave.
        Assert.Equal(new[] { "Alex", "Sam" }, third.Pcs.Where(p => p.Id != host.You).Select(p => p.Name).OrderBy(n => n));

        host.PickSong(new RoomSong("ffa-song", "Song", "Artist", "abc"));
        Until(guest, c => c.Song != null);
        guest.RequestSong("ffa-song");
        var hostEvents = Until(host, c => false, null);
        var zip = new byte[600_000];
        new Random(11).NextBytes(zip);
        host.SendSong("ffa-song", guest.You, zip);
        var events = new List<RoomEvent>();
        var watch = Stopwatch.StartNew();
        while (!events.OfType<RoomSongReceived>().Any() && watch.ElapsedMilliseconds < 60_000)
        {
            host.Poll();
            while (host.TryEvent(out var e))
            {
                hostEvents.Add(e);
            }

            third.Poll();
            while (third.TryEvent(out _))
            {
            }

            guest.Poll();
            while (guest.TryEvent(out var e))
            {
                events.Add(e);
            }

            Thread.Sleep(5);
        }

        Assert.Equal(zip, events.OfType<RoomSongReceived>().Single().Zip);
        Assert.False(guest.Closed);

        host.Remove(third.You);
        var thirdEvents = Until(third, c => c.Closed);
        Assert.Contains(thirdEvents, e => e is RoomClosed);
        Until(host, c => c.Pcs.Count == 2);
        Assert.Equal(2, host.Pcs.Count);
        host.Leave();
    }
}
