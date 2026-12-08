using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Riffover.Explore;

/// <summary>What the relay says about a share without asking the PC behind it (GET …/shares/&lt;code&gt;/status).</summary>
public sealed record ShareStatus(string Code, bool Online, string? Name, int Songs, DateTime? LastSeen)
{
    /// <summary>Never came online: an unused code, or one that was replaced. Nothing to show.</summary>
    public bool NeverSeen => !Online && LastSeen == null;
}

/// <summary>Someone the player follows who shares songs (GET /me/following/shares).</summary>
public sealed record FollowedShare(string Username, string DisplayName, bool Friend, string Name, string Url, string Code);

/// <summary>
/// "Share my songs" (docs/song-server.md): a player's song server connects out to Riffover's rooms relay and
/// friends reach it as an ordinary https source at https://rooms.riffover.com/shares/&lt;code&gt;. A code is 8
/// characters with no 0/O/1/I/L, usually shown as "3DCH-MPMW"; the relay takes it in any case and with the dash.
/// Engine-free.
/// </summary>
public static class SongShare
{
    public const string DefaultRelay = "https://rooms.riffover.com/shares";
    public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
    public const int CodeLength = 8;

    /// <summary>Where shares live: RIFFOVER_SHARES_URL for a local relay (http://127.0.0.1:8787/shares), else Riffover's.</summary>
    public static string RelayBase => Environment.GetEnvironmentVariable("RIFFOVER_SHARES_URL") is { Length: > 0 } u ? u.TrimEnd('/') : DefaultRelay;

    /// <summary>A share code as typed or pasted ("3dch-mpmw", "3DCH MPMW", or the share's link), normalized to "3DCHMPMW".</summary>
    public static bool TryCode(string? text, out string code)
    {
        code = "";
        var t = (text ?? "").Trim();
        if (t.Length == 0 || t.Length > 200)
        {
            return false;
        }

        // The share's link: …/shares/<code>, with or without a trailing slash.
        var at = t.LastIndexOf("/shares/", StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            t = t[(at + "/shares/".Length)..].TrimEnd('/');
        }

        var chars = new List<char>(CodeLength);
        foreach (var ch in t)
        {
            if (ch is '-' or ' ')
            {
                continue;
            }

            var c = char.ToUpperInvariant(ch);
            if (Alphabet.IndexOf(c) < 0 || chars.Count >= CodeLength)
            {
                return false;
            }

            chars.Add(c);
        }

        if (chars.Count != CodeLength)
        {
            return false;
        }

        code = new string(chars.ToArray());
        return true;
    }

    /// <summary>The source address for a code.</summary>
    public static string UrlOf(string code, string? relayBase = null) => $"{relayBase ?? RelayBase}/{code}";

    /// <summary>"3DCHMPMW" as "3DCH-MPMW".</summary>
    public static string Display(string code) => code.Length == CodeLength ? $"{code[..4]}-{code[4..]}" : code;

    /// <summary>A source address that is a share on the relay: its code.</summary>
    public static bool IsShareUrl(string url, out string code, string? relayBase = null)
    {
        code = "";
        var b = (relayBase ?? RelayBase) + "/";
        return url.StartsWith(b, StringComparison.OrdinalIgnoreCase) && TryCode(url[b.Length..], out code);
    }

    public static ShareStatus? ParseStatus(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || !TryCode(Str(r, "code"), out var code))
            {
                return null;
            }

            var songs = r.TryGetProperty("songs", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt32(out var n) ? Math.Max(0, n) : 0;
            var online = r.TryGetProperty("online", out var o) && o.ValueKind == JsonValueKind.True;
            return new ShareStatus(code, online, CleanName(Str(r, "name")), songs, Time(Str(r, "last_seen_at")));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A share's 503 answer while its PC is away: its name and when it was last seen. Null for any other body.</summary>
    public static (string? Name, DateTime? LastSeen)? ParseOffline(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object || Str(r, "code") != "share_offline")
            {
                return null;
            }

            return (CleanName(Str(r, "name")), Time(Str(r, "last_seen_at")));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static IReadOnlyList<FollowedShare> ParseFollowing(string json)
    {
        var list = new List<FollowedShare>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return list;
            }

            foreach (var it in items.EnumerateArray())
            {
                if (it.ValueKind != JsonValueKind.Object || !it.TryGetProperty("share", out var share) || share.ValueKind != JsonValueKind.Object
                    || !TryCode(Str(share, "code"), out var code))
                {
                    continue;
                }

                var url = Str(share, "url") ?? "";
                if (!SourceUrl.TryNormalize(url, allowLocal: Environment.GetEnvironmentVariable("RIFFOVER_SHARES_URL") != null, out url, out _, out _))
                {
                    url = UrlOf(code);
                }

                var username = SourceProtocol.Clip(SourceProtocol.Clean(Str(it, "username")), 40);
                var display = SourceProtocol.Clip(SourceProtocol.Clean(Str(it, "display_name")), 40);
                list.Add(new FollowedShare(username, display.Length > 0 ? display : username, it.TryGetProperty("friend", out var f) && f.ValueKind == JsonValueKind.True,
                    CleanName(Str(share, "name")) ?? $"{(display.Length > 0 ? display : username)}'s songs", url, code));
                if (list.Count >= 200)
                {
                    break;
                }
            }
        }
        catch (JsonException)
        {
            // Nothing usable: no one to show.
        }

        return list;
    }

    /// <summary>"SEEN JUST NOW", "SEEN 5 MIN AGO", "SEEN 3 H AGO", "SEEN YESTERDAY", "SEEN 4 DAYS AGO", "SEEN 12 MAR"; "NEVER ONLINE" without a time.</summary>
    public static string Seen(DateTime? lastSeen, DateTime now)
    {
        if (lastSeen is not { } at)
        {
            return "NEVER ONLINE";
        }

        var ago = now - at.ToUniversalTime();
        if (ago < TimeSpan.FromMinutes(1))
        {
            return "SEEN JUST NOW";
        }

        if (ago < TimeSpan.FromHours(1))
        {
            return $"SEEN {(int)ago.TotalMinutes} MIN AGO";
        }

        if (ago < TimeSpan.FromHours(24))
        {
            return $"SEEN {(int)ago.TotalHours} H AGO";
        }

        if (ago < TimeSpan.FromHours(48))
        {
            return "SEEN YESTERDAY";
        }

        return ago < TimeSpan.FromDays(14)
            ? $"SEEN {(int)ago.TotalDays} DAYS AGO"
            : $"SEEN {at.ToLocalTime().ToString("d MMM", CultureInfo.InvariantCulture).ToUpperInvariant()}";
    }

    private static string? Str(JsonElement o, string key) => o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? CleanName(string? s) => SourceProtocol.Clip(SourceProtocol.Clean(s), SourceProtocol.MaxNameLength) is { Length: > 0 } n ? n : null;

    private static DateTime? Time(string? s) =>
        DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : null;
}
