using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Online;

/// <summary>What a friend is doing, as the website knows it (docs/api.md, /me/presence). Only friends' presence is ever sent.</summary>
public sealed record FriendPresence(bool Online, string? Activity, string? RoomCode, DateTime? LastSeen);

/// <summary>
/// Someone the player follows or who follows them. <see cref="Friend"/>: both follow each other.
/// <see cref="YouFollow"/> and <see cref="FollowsYou"/> say which way it goes when it's one way.
/// </summary>
public sealed record Person(string Username, string DisplayName, bool Friend, bool YouFollow, bool FollowsYou, FriendPresence? Presence)
{
    public bool Online => Presence?.Online == true;

    /// <summary>A room code to join: they're in a room with a free place.</summary>
    public string? Room => Presence is { Online: true, Activity: "room", RoomCode: { Length: 6 } code } ? code : null;
}

/// <summary>A friend asking the player into their room (docs/api.md, invites): live for 10 minutes.</summary>
public sealed record RoomInvite(string Id, string Username, string DisplayName, string RoomCode, DateTime ExpiresAt);

/// <summary>What the player is doing, for friends: "menu", "playing" or "room" (with the room's code while it has a free place).</summary>
public readonly record struct Activity(string Kind, string? Room = null);

/// <summary>
/// Friends in the game (docs/accounts-and-scores.md): who the player follows and who follows them, with friends'
/// presence; following, following back and removing; and telling friends the player is online. The website keeps
/// the lists; the game reads them when FRIENDS is open. Every call can fail, and the game carries on
/// (docs/works-without-riffover.md). Engine-free.
/// </summary>
public sealed class FriendsClient
{
    private readonly AccountClient _account;

    public FriendsClient(AccountClient account)
    {
        _account = account;
    }

    private string Url(string path) => _account.ApiBase + path;

    /// <summary>Everyone, merged: friends first (online ones on top), then people who follow the player, then people they follow. Null when signed out.</summary>
    public async Task<IReadOnlyList<Person>?> PeopleAsync(CancellationToken ct)
    {
        using var following = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Get, Url("/me/following")), ct);
        using var followers = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Get, Url("/me/followers")), ct);
        if (following == null || followers == null)
        {
            return null;
        }

        following.EnsureSuccessStatusCode();
        followers.EnsureSuccessStatusCode();
        return Merge(Parse(await following.Content.ReadAsStringAsync(ct)), Parse(await followers.Content.ReadAsStringAsync(ct)));
    }

    /// <summary>One list (/me/following or /me/followers), as the API sends it.</summary>
    public static IReadOnlyList<(string Username, string DisplayName, bool Friend, FriendPresence? Presence)> Parse(string json)
    {
        var list = new List<(string, string, bool, FriendPresence?)>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return list;
            }

            foreach (var it in items.EnumerateArray())
            {
                if (Str(it, "username") is not { Length: > 0 } username)
                {
                    continue;
                }

                var display = Str(it, "display_name") is { Length: > 0 } d ? d : username;
                FriendPresence? presence = null;
                if (it.TryGetProperty("presence", out var p) && p.ValueKind == JsonValueKind.Object)
                {
                    var online = p.TryGetProperty("online", out var o) && o.ValueKind == JsonValueKind.True;
                    var seen = DateTime.TryParse(Str(p, "last_seen_at"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : (DateTime?)null;
                    presence = new FriendPresence(online, online ? Str(p, "activity") : null, online ? Str(p, "room_code") : null, seen);
                }

                list.Add((username, display, it.TryGetProperty("friend", out var f) && f.ValueKind == JsonValueKind.True, presence));
            }
        }
        catch (JsonException)
        {
            // Nothing usable.
        }

        return list;
    }

    public static IReadOnlyList<Person> Merge(
        IReadOnlyList<(string Username, string DisplayName, bool Friend, FriendPresence? Presence)> following,
        IReadOnlyList<(string Username, string DisplayName, bool Friend, FriendPresence? Presence)> followers)
    {
        var people = new Dictionary<string, Person>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in following)
        {
            people[f.Username] = new Person(f.Username, f.DisplayName, f.Friend, true, f.Friend, f.Presence);
        }

        foreach (var f in followers)
        {
            if (people.TryGetValue(f.Username, out var known))
            {
                people[f.Username] = known with { FollowsYou = true, Friend = true, Presence = known.Presence ?? f.Presence };
            }
            else
            {
                people[f.Username] = new Person(f.Username, f.DisplayName, f.Friend, f.Friend, true, f.Presence);
            }
        }

        return people.Values
            .OrderBy(p => p.Friend ? 0 : p.FollowsYou ? 1 : 2)
            .ThenBy(p => p.Room != null ? 0 : p.Online ? 1 : 2)
            .ThenByDescending(p => p.Presence?.LastSeen ?? DateTime.MinValue)
            .ThenBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Follows someone by username. The message is the website's reason when it can't (no such player, yourself).</summary>
    public async Task<(bool Ok, string Message)> FollowAsync(string username, CancellationToken ct)
    {
        var name = username.Trim().TrimStart('@');
        if (name.Length == 0 || name.Length > 64 || name.Any(c => !(char.IsLetterOrDigit(c) || c is '-' or '_' or '.')))
        {
            return (false, "That isn't a username.");
        }

        using var res = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Put, Url($"/me/following/{Uri.EscapeDataString(name)}")), ct);
        if (res == null)
        {
            return (false, "Sign in first.");
        }

        if (res.IsSuccessStatusCode)
        {
            return (true, "");
        }

        return (false, await MessageOf(res, ct) ?? (res.StatusCode == HttpStatusCode.NotFound ? "No player by that name." : $"Riffover answered {(int)res.StatusCode}."));
    }

    /// <summary>Unfollows someone (removing a friend unfollows them; they aren't told).</summary>
    public async Task<bool> UnfollowAsync(string username, CancellationToken ct)
    {
        using var res = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Delete, Url($"/me/following/{Uri.EscapeDataString(username)}")), ct);
        return res is { IsSuccessStatusCode: true } or { StatusCode: HttpStatusCode.NotFound };
    }

    /// <summary>Tells friends what the player is doing. False when it couldn't (signed out, offline).</summary>
    public async Task<bool> ReportAsync(Activity activity, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, string?> { ["activity"] = activity.Kind, ["room"] = activity.Kind == "room" ? activity.Room : null });
        using var res = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Put, Url("/me/presence")) { Content = new StringContent(body, Encoding.UTF8, "application/json") }, ct);
        return res is { IsSuccessStatusCode: true };
    }

    /// <summary>Invites a friend into the player's room. The message is the website's reason when it can't.</summary>
    public async Task<(bool Ok, string Message)> InviteAsync(string username, string roomCode, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new Dictionary<string, string> { ["to"] = username, ["room"] = roomCode });
        using var res = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Post, Url("/me/invites")) { Content = new StringContent(body, Encoding.UTF8, "application/json") }, ct);
        if (res == null)
        {
            return (false, "Sign in first.");
        }

        return res.IsSuccessStatusCode ? (true, "") : (false, await MessageOf(res, ct) ?? $"Riffover answered {(int)res.StatusCode}.");
    }

    /// <summary>Invites to the player that are still live. Null when signed out or unreachable.</summary>
    public async Task<IReadOnlyList<RoomInvite>?> InvitesAsync(CancellationToken ct)
    {
        using var res = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Get, Url("/me/invites")), ct);
        if (res is not { IsSuccessStatusCode: true })
        {
            return null;
        }

        return ParseInvites(await res.Content.ReadAsStringAsync(ct));
    }

    /// <summary>A friend's best run on a chart part, to race: the one just above a score, else their best. Null when there's none, or no reaching it.</summary>
    public async Task<GhostRun?> GhostAsync(string fingerprint, int above, CancellationToken ct)
    {
        using var res = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Get, Url($"/me/friends/ghosts/{fingerprint}?above={above}")), ct);
        return res is { IsSuccessStatusCode: true } ? ParseGhost(await res.Content.ReadAsStringAsync(ct)) : null;
    }

    public static GhostRun? ParseGhost(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var player = doc.RootElement.GetProperty("player");
            var name = Str(player, "display_name") is { Length: > 0 } d ? d : Str(player, "username");
            var steps = doc.RootElement.GetProperty("steps").EnumerateArray().Select(s => (s[0].GetInt64() / 1000.0, s[1].GetInt32())).OrderBy(s => s.Item1).ToList();
            return string.IsNullOrEmpty(name) || steps.Count == 0 ? null : new GhostRun(name.Length > 18 ? name[..17] + "…" : name, steps);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException)
        {
            return null; // not an answer this build understands
        }
    }

    public static IReadOnlyList<RoomInvite> ParseInvites(string json)
    {
        var list = new List<RoomInvite>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return list;
            }

            foreach (var it in items.EnumerateArray())
            {
                var from = it.TryGetProperty("from", out var f) ? f : default;
                if (Str(it, "id") is not { Length: > 0 } id || Str(from, "username") is not { Length: > 0 } username
                    || Str(it, "room_code") is not { Length: 6 } code)
                {
                    continue;
                }

                var expires = DateTime.TryParse(Str(it, "expires_at"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : DateTime.UtcNow.AddMinutes(10);
                list.Add(new RoomInvite(id, username, Str(from, "display_name") is { Length: > 0 } d ? d : username, code, expires));
            }
        }
        catch (JsonException)
        {
            // Nothing usable.
        }

        return list;
    }

    /// <summary>Done with an invite (joined, or not now): it stops showing.</summary>
    public async Task DismissAsync(string id, CancellationToken ct)
    {
        using var res = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Delete, Url($"/me/invites/{Uri.EscapeDataString(id)}")), ct);
    }

    /// <summary>The game is closing, or the player stopped showing they're online.</summary>
    public async Task SignOffAsync(CancellationToken ct)
    {
        using var res = await _account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Delete, Url("/me/presence")), ct);
    }

    private static async Task<string?> MessageOf(HttpResponseMessage res, CancellationToken ct)
    {
        try
        {
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            return Str(doc.RootElement, "message");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>"ONLINE", "IN A ROOM", "PLAYING", "SEEN 3 H AGO", "NEVER ON": what a person's row says.</summary>
    public static string StatusOf(Person p, DateTime now)
    {
        if (p.Presence is not { } pr)
        {
            return p.Friend ? "OFFLINE" : p.FollowsYou ? "FOLLOWS YOU" : "YOU FOLLOW THEM";
        }

        if (pr.Online)
        {
            return pr.Activity switch
            {
                "room" when p.Room != null => "IN A ROOM · JOIN",
                "room" => "IN A ROOM",
                "playing" => "PLAYING",
                _ => "ONLINE",
            };
        }

        return Explore.SongShare.Seen(pr.LastSeen, now).Replace("NEVER ONLINE", "NEVER ON");
    }

    private static string? Str(JsonElement o, string k) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
