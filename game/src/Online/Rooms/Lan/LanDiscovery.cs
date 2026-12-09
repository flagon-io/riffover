using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Online.Rooms.Lan;

/// <summary>What a room's host tells PCs looking for rooms on the network: its code, a name to show, the port its rooms listen on, and who's in it.</summary>
public sealed record LanRoomInfo(string Code, string Name, int Port, int Players, int Pcs, string Build);

/// <summary>A room found on the network: where to connect (<see cref="Url"/>), what its host said about it, and when it last answered.</summary>
public sealed record LanRoomFound(IPAddress Address, int Port, string Code, string Name, int Players, int Pcs, string Build, DateTime LastSeen)
{
    /// <summary>The address a <see cref="WebSocketRoomTransport"/> connects to for this room.</summary>
    public Uri Url => new($"ws://{(Address.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{Address}]" : Address.ToString())}:{Port}/rooms");
}

/// <summary>
/// Finding rooms on the local network with UDP: a PC looking for rooms sends <c>{"riffover":"find"}</c> to every PC on its
/// networks (<see cref="LanFinder"/>), and a PC hosting a room answers it with the room's details (<see cref="LanBeacon"/>).
/// </summary>
public static class LanDiscovery
{
    /// <summary>The UDP port beacons listen on.</summary>
    public const int DefaultPort = 47820;

    /// <summary>The biggest datagram either side reads; anything bigger isn't Riffover's.</summary>
    public const int MaxDatagram = 1024;

    internal const string Probe = "{\"riffover\":\"find\"}";

    /// <summary>
    /// The IPv6 group beacons join and finders probe, on every link (IPv6 has no broadcast): link-local scope, so a
    /// probe never leaves the network it's sent on.
    /// </summary>
    public static readonly IPAddress Group6 = IPAddress.Parse("ff02::7269:6666");

    /// <summary>The IPv6 interfaces that are up (not loopback), by index: where the group is joined and probed.</summary>
    internal static IReadOnlyList<int> Ipv6Interfaces()
    {
        var list = new List<int>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback
                    || !nic.Supports(NetworkInterfaceComponent.IPv6) || !nic.SupportsMulticast)
                {
                    continue;
                }

                var index = nic.GetIPProperties().GetIPv6Properties()?.Index ?? -1;
                if (index > 0)
                {
                    list.Add(index);
                }
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or NotSupportedException)
        {
            // none
        }

        return list;
    }

    /// <summary>An IPv6 socket on every network (the beacon's port, or any for a finder), in the group on each link; null without IPv6.</summary>
    internal static UdpClient? OpenIpv6(int port, bool join)
    {
        if (!Socket.OSSupportsIPv6)
        {
            return null;
        }

        UdpClient? udp = null;
        try
        {
            udp = new UdpClient(AddressFamily.InterNetworkV6);
            udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            udp.Client.Bind(new IPEndPoint(IPAddress.IPv6Any, port));
            udp.MulticastLoopback = true; // two games on one PC find each other
            if (join)
            {
                foreach (var index in Ipv6Interfaces())
                {
                    try
                    {
                        udp.JoinMulticastGroup(index, Group6);
                    }
                    catch (SocketException)
                    {
                        // that link can't: the others still can
                    }
                }
            }

            IgnoreUnreachable(udp);
            return udp;
        }
        catch (Exception ex) when (ex is SocketException or NotSupportedException or PlatformNotSupportedException)
        {
            udp?.Dispose();
            return null;
        }
    }

    internal static JsonObject? Parse(byte[] datagram)
    {
        if (datagram.Length > MaxDatagram)
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(Encoding.UTF8.GetString(datagram)) as JsonObject;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    internal static string? Text(JsonObject o, string key, int max) =>
        o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s[..Math.Min(max, s.Length)] : null;

    internal static int? Number(JsonObject o, string key) =>
        o[key] is JsonValue v && v.TryGetValue<int>(out var n) ? n : null;

    /// <summary>Stops Windows reporting an unreachable earlier reply as an error on the next receive (SIO_UDP_CONNRESET off).</summary>
    internal static void IgnoreUnreachable(UdpClient udp)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            udp.Client.IOControl(unchecked((int)0x9800000C), new byte[4], null);
        }
        catch (Exception ex) when (ex is SocketException or PlatformNotSupportedException or NotSupportedException)
        {
            // receive errors are skipped anyway
        }
    }
}

/// <summary>
/// The host's side of finding rooms: listens on UDP and answers each <c>{"riffover":"find"}</c> with the room's details,
/// sent back to the PC that asked. The details come from the game (<c>info</c>, called on a background thread, so it
/// must read values that are safe to read from there); while it returns null nothing is answered. Anything else that
/// arrives is ignored. A port that's taken or no network sets <see cref="Error"/> and never throws into the game.
/// </summary>
public sealed class LanBeacon : IDisposable
{
    private readonly Func<LanRoomInfo?> _info;
    private readonly UdpClient? _udp;
    private readonly UdpClient? _udp6; // IPv6 networks: probes to the group (only on every network, not when bound for tests)
    private readonly CancellationTokenSource _cts = new();
    private volatile string? _error;

    /// <param name="info">The room's details as they are now, or null while there's nothing to show.</param>
    /// <param name="port">The UDP port to listen on (0 for any free port, as tests use).</param>
    /// <param name="bind">The address to listen on: every network by default (tests use loopback).</param>
    public LanBeacon(Func<LanRoomInfo?> info, int port = LanDiscovery.DefaultPort, IPAddress? bind = null)
    {
        _info = info;
        try
        {
            var udp = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true); // two games hosting on one PC both hear the broadcast
                udp.Client.Bind(new IPEndPoint(bind ?? IPAddress.Any, port));
            }
            catch
            {
                udp.Dispose();
                throw;
            }

            LanDiscovery.IgnoreUnreachable(udp);
            _udp = udp;
            Port = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
            _ = Task.Run(() => Listen(udp, true));
            if (bind == null && LanDiscovery.OpenIpv6(Port, join: true) is { } udp6)
            {
                _udp6 = udp6;
                _ = Task.Run(() => Listen(udp6, false));
            }
        }
        catch (SocketException ex)
        {
            _error = $"Other PCs can't find this room on the network ({ex.SocketErrorCode}); they can still join with its address.";
        }
    }

    /// <summary>The UDP port it listens on (0 when it couldn't).</summary>
    public int Port { get; }

    /// <summary>Why other PCs can't find the room by looking, for the player; null while it's answering.</summary>
    public string? Error => _error;

    public void Dispose()
    {
        _cts.Cancel();
        _udp?.Dispose();
        _udp6?.Dispose();
    }

    /// <param name="main">The IPv4 socket, whose trouble is the player's to know; IPv6's is quiet (IPv4 still finds the room).</param>
    private async Task Listen(UdpClient udp, bool main)
    {
        var failures = 0;
        while (!_cts.IsCancellationRequested)
        {
            UdpReceiveResult got;
            try
            {
                got = await udp.ReceiveAsync(_cts.Token);
                failures = 0;
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException ex)
            {
                if (++failures >= 50)
                {
                    if (main)
                    {
                        _error = $"Other PCs can't find this room on the network ({ex.SocketErrorCode}); they can still join with its address.";
                    }

                    return;
                }

                await Pause();
                continue;
            }

            if (LanDiscovery.Parse(got.Buffer) is not { } probe || LanDiscovery.Text(probe, "riffover", 16) != "find")
            {
                continue;
            }

            LanRoomInfo? info;
            try
            {
                info = _info();
            }
            catch (Exception)
            {
                continue; // the game's details weren't ready; it'll be asked again in a moment
            }

            if (info == null || string.IsNullOrEmpty(info.Code))
            {
                continue;
            }

            var reply = new JsonObject
            {
                ["riffover"] = "room", ["code"] = info.Code, ["name"] = info.Name, ["port"] = info.Port,
                ["players"] = info.Players, ["pcs"] = info.Pcs, ["build"] = info.Build,
            }.ToJsonString();
            try
            {
                await udp.SendAsync(Encoding.UTF8.GetBytes(reply), got.RemoteEndPoint, _cts.Token);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // that PC can ask again
            }
        }
    }

    private async Task Pause()
    {
        try
        {
            await Task.Delay(100, _cts.Token);
        }
        catch (OperationCanceledException)
        {
            // closing
        }
    }
}

/// <summary>
/// The joining side of finding rooms: every <c>probeEvery</c> (1.5 s) it sends <c>{"riffover":"find"}</c> to every PC on
/// this PC's networks (255.255.255.255 and each network's own broadcast address), and keeps the rooms that answer in
/// <see cref="Rooms"/>, one per address and port, forgetting a room it hasn't heard from for <c>forgetAfter</c> (5 s).
/// The game reads <see cref="Rooms"/> each frame; it never waits. No network, or a send that fails, sets
/// <see cref="Error"/> instead of throwing, and it keeps trying.
/// </summary>
public sealed class LanFinder : IDisposable
{
    private readonly int _beaconPort;
    private readonly IReadOnlyList<IPEndPoint>? _targets;
    private readonly TimeSpan _probeEvery;
    private readonly TimeSpan _forgetAfter;
    private readonly UdpClient? _udp;
    private readonly UdpClient? _udp6; // IPv6 networks: probes the group on each link (not when given targets, as tests do)
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private readonly Dictionary<(IPAddress, int), LanRoomFound> _found = new();
    private volatile IReadOnlyList<LanRoomFound> _rooms = Array.Empty<LanRoomFound>();
    private volatile string? _error;

    /// <param name="beaconPort">The port beacons listen on.</param>
    /// <param name="targets">Where to send the probe instead of every network's broadcast address (tests use 127.0.0.1).</param>
    /// <param name="bind">The address to send from and hear answers on: every network by default (tests use loopback).</param>
    /// <param name="probeEvery">How often to ask (1.5 s by default).</param>
    /// <param name="forgetAfter">How long a room that stopped answering stays listed (5 s by default).</param>
    public LanFinder(int beaconPort = LanDiscovery.DefaultPort, IReadOnlyList<IPEndPoint>? targets = null, IPAddress? bind = null,
        TimeSpan? probeEvery = null, TimeSpan? forgetAfter = null)
    {
        _beaconPort = beaconPort;
        _targets = targets;
        _probeEvery = probeEvery ?? TimeSpan.FromSeconds(1.5);
        _forgetAfter = forgetAfter ?? TimeSpan.FromSeconds(5);
        try
        {
            var udp = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                udp.EnableBroadcast = true;
                udp.Client.Bind(new IPEndPoint(bind ?? IPAddress.Any, 0));
            }
            catch
            {
                udp.Dispose();
                throw;
            }

            LanDiscovery.IgnoreUnreachable(udp);
            _udp = udp;
            if (targets == null && bind == null && LanDiscovery.OpenIpv6(0, join: false) is { } udp6)
            {
                _udp6 = udp6;
                _ = Task.Run(() => Listen(udp6));
            }

            _ = Task.Run(() => Listen(udp));
            _ = Task.Run(Ask);
        }
        catch (SocketException ex)
        {
            _error = $"Can't look for rooms on this network ({ex.SocketErrorCode}).";
        }
    }

    /// <summary>The rooms that answered lately, by name (so the list doesn't reorder as answers come in). Safe to read from any thread.</summary>
    public IReadOnlyList<LanRoomFound> Rooms => _rooms;

    /// <summary>Why rooms can't be looked for right now, for the player; null while looking works.</summary>
    public string? Error => _error;

    public void Dispose()
    {
        _cts.Cancel();
        _udp?.Dispose();
        _udp6?.Dispose();
    }

    /// <summary>Where the probe goes: every IPv4 network this PC is on, by its broadcast address, and the everywhere address.</summary>
    public static IReadOnlyList<IPEndPoint> BroadcastTargets(int port)
    {
        var targets = new List<IPEndPoint> { new(IPAddress.Broadcast, port) };
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.IPv4Mask is not { } mask)
                    {
                        continue;
                    }

                    var a = unicast.Address.GetAddressBytes();
                    var m = mask.GetAddressBytes();
                    if (m.All(b => b == 255))
                    {
                        continue; // a /32 (a VPN's own address) has no one else on it
                    }

                    var b = new byte[4];
                    for (var i = 0; i < 4; i++)
                    {
                        b[i] = (byte)(a[i] | ~m[i]);
                    }

                    var target = new IPEndPoint(new IPAddress(b), port);
                    if (!targets.Contains(target))
                    {
                        targets.Add(target);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException)
        {
            // the everywhere address alone
        }

        return targets;
    }

    private async Task Ask()
    {
        var probe = Encoding.UTF8.GetBytes(LanDiscovery.Probe);
        var tick = TimeSpan.FromMilliseconds(Math.Min(250, _probeEvery.TotalMilliseconds));
        var nextProbe = DateTime.MinValue;
        while (!_cts.IsCancellationRequested)
        {
            var now = DateTime.UtcNow;
            if (now >= nextProbe)
            {
                nextProbe = now + _probeEvery;
                string? error = null;
                var sent = 0;
                foreach (var target in _targets ?? BroadcastTargets(_beaconPort))
                {
                    try
                    {
                        await _udp!.SendAsync(probe, target, _cts.Token);
                        sent++;
                    }
                    catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
                    {
                        return;
                    }
                    catch (SocketException ex)
                    {
                        error = $"Can't look for rooms on this network ({ex.SocketErrorCode}).";
                    }
                }

                if (_udp6 != null)
                {
                    foreach (var index in LanDiscovery.Ipv6Interfaces())
                    {
                        try
                        {
                            await _udp6.SendAsync(probe, new IPEndPoint(new IPAddress(LanDiscovery.Group6.GetAddressBytes(), index), _beaconPort), _cts.Token);
                            sent++;
                        }
                        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
                        {
                            return;
                        }
                        catch (SocketException)
                        {
                            // that link can't: IPv4 or the others still can
                        }
                    }
                }

                _error = sent > 0 ? null : error;
            }

            Forget(now);
            try
            {
                await Task.Delay(tick, _cts.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private void Forget(DateTime now)
    {
        lock (_gate)
        {
            var stale = _found.Where(f => now - f.Value.LastSeen > _forgetAfter).Select(f => f.Key).ToList();
            if (stale.Count == 0)
            {
                return;
            }

            foreach (var key in stale)
            {
                _found.Remove(key);
            }

            Publish();
        }
    }

    private async Task Listen(UdpClient udp)
    {
        var failures = 0;
        while (!_cts.IsCancellationRequested)
        {
            UdpReceiveResult got;
            try
            {
                got = await udp.ReceiveAsync(_cts.Token);
                failures = 0;
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException ex)
            {
                if (++failures >= 50 && udp == _udp)
                {
                    _error = $"Can't look for rooms on this network ({ex.SocketErrorCode}).";
                }

                try
                {
                    await Task.Delay(100, _cts.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                continue;
            }

            if (LanDiscovery.Parse(got.Buffer) is not { } reply || LanDiscovery.Text(reply, "riffover", 16) != "room"
                || LanDiscovery.Text(reply, "code", 16) is not { Length: > 0 } code
                || LanDiscovery.Number(reply, "port") is not { } port || port is < 1 or > 65535)
            {
                continue;
            }

            var address = got.RemoteEndPoint.Address.IsIPv4MappedToIPv6 ? got.RemoteEndPoint.Address.MapToIPv4() : got.RemoteEndPoint.Address;
            var room = new LanRoomFound(address, port, code, LanDiscovery.Text(reply, "name", 48) ?? "", Math.Max(0, LanDiscovery.Number(reply, "players") ?? 0),
                Math.Max(0, LanDiscovery.Number(reply, "pcs") ?? 0), LanDiscovery.Text(reply, "build", 32) ?? "", DateTime.UtcNow);
            lock (_gate)
            {
                _found[(address, port)] = room;
                Publish();
            }
        }
    }

    /// <summary>
    /// The list the game reads: a new one each time it changes, so a reader never sees it half changed. A room that
    /// answered on both IPv4 and IPv6 is listed once, at its IPv4 address. Under the lock.
    /// </summary>
    private void Publish() => _rooms = _found.Values
        .GroupBy(r => (r.Code, r.Port, r.Name))
        .Select(g => g.OrderBy(r => r.Address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).First())
        .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Code, StringComparer.Ordinal)
        .ThenBy(r => r.Address.ToString(), StringComparer.Ordinal).ThenBy(r => r.Port).ToArray();
}
