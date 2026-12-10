using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Riffover.Online.Rooms.Lan;

namespace Riffover.Tests.Online.Lan;

/// <summary>Finding rooms on the network: a beacon and a finder on loopback, the finder probing 127.0.0.1 instead of broadcasting.</summary>
public class LanDiscoveryTests
{
    // Up to 15 s: a busy Windows runner took over 5 s to answer on loopback (CI after dev build #18). Returns as soon as it's true.
    private static bool Until(Func<bool> done, int ms = 15000)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < ms)
        {
            if (done())
            {
                return true;
            }

            Thread.Sleep(10);
        }

        return false;
    }

    private static LanFinder Finder(int port, TimeSpan? forgetAfter = null) =>
        new(port, new[] { new IPEndPoint(IPAddress.Loopback, port) }, IPAddress.Loopback, TimeSpan.FromMilliseconds(100), forgetAfter);

    [Fact]
    public void The_finder_finds_the_beacons_room()
    {
        var info = new LanRoomInfo("K7Q2MX", "Chase's room", 47821, 3, 2, "0.9.0");
        using var beacon = new LanBeacon(() => info, port: 0, bind: IPAddress.Loopback);
        Assert.Null(beacon.Error);
        using var finder = Finder(beacon.Port);

        Assert.True(Until(() => finder.Rooms.Count == 1), "found");
        var room = finder.Rooms[0];
        Assert.Equal(IPAddress.Loopback, room.Address);
        Assert.Equal((47821, "K7Q2MX", "Chase's room", 3, 2, "0.9.0"), (room.Port, room.Code, room.Name, room.Players, room.Pcs, room.Build));
        Assert.Equal(new Uri("ws://127.0.0.1:47821/rooms"), room.Url);
        Assert.Null(finder.Error);

        // What the host says changes as players come and go.
        info = info with { Players = 4, Pcs = 3 };
        Assert.True(Until(() => finder.Rooms is [{ Players: 4, Pcs: 3 }]), "updated");
    }

    [Fact]
    public void A_room_that_stops_answering_is_forgotten()
    {
        var beacon = new LanBeacon(() => new LanRoomInfo("K7Q2MX", "Chase's room", 47821, 1, 1, "0.9.0"), port: 0, bind: IPAddress.Loopback);
        using var finder = Finder(beacon.Port, forgetAfter: TimeSpan.FromMilliseconds(400));
        Assert.True(Until(() => finder.Rooms.Count == 1), "found");

        beacon.Dispose();
        Assert.True(Until(() => finder.Rooms.Count == 0), "forgotten");
    }

    [Fact]
    public void A_beacon_with_nothing_to_show_stays_quiet()
    {
        LanRoomInfo? info = null;
        using var beacon = new LanBeacon(() => info, port: 0, bind: IPAddress.Loopback);
        using var finder = Finder(beacon.Port);
        Assert.False(Until(() => finder.Rooms.Count > 0, 400));

        info = new LanRoomInfo("K7Q2MX", "Chase's room", 47821, 1, 1, "0.9.0");
        Assert.True(Until(() => finder.Rooms.Count == 1), "found once the room is open");
    }

    [Fact]
    public async Task The_beacon_answers_only_the_probe()
    {
        using var beacon = new LanBeacon(() => new LanRoomInfo("K7Q2MX", "Chase's room", 47821, 1, 1, "0.9.0"), port: 0, bind: IPAddress.Loopback);
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var to = new IPEndPoint(IPAddress.Loopback, beacon.Port);
        await udp.SendAsync(Encoding.UTF8.GetBytes("hello?"), to);
        await udp.SendAsync(Encoding.UTF8.GetBytes("{\"riffover\":\"room\",\"code\":\"X\"}"), to);
        await udp.SendAsync(new byte[LanDiscovery.MaxDatagram + 1], to);
        await udp.SendAsync(Encoding.UTF8.GetBytes("{\"riffover\":\"find\"}"), to);

        using var timeout = new CancellationTokenSource(5000);
        var reply = await udp.ReceiveAsync(timeout.Token);
        var text = Encoding.UTF8.GetString(reply.Buffer);
        Assert.Contains("\"riffover\":\"room\"", text);
        Assert.Contains("\"code\":\"K7Q2MX\"", text);

        using var none = new CancellationTokenSource(300);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await udp.ReceiveAsync(none.Token)); // one answer, to the one probe
    }

    [Fact]
    public void Broadcast_targets_include_the_everywhere_address()
    {
        var targets = LanFinder.BroadcastTargets(LanDiscovery.DefaultPort);
        Assert.Contains(new IPEndPoint(IPAddress.Broadcast, LanDiscovery.DefaultPort), targets);
        Assert.All(targets, t => Assert.Equal(AddressFamily.InterNetwork, t.AddressFamily));
    }
}
