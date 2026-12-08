using System;
using System.Net;
using System.Net.Sockets;

namespace Riffover.Explore;

/// <summary>
/// Source URLs: the base URL a source answers at (docs/search-protocol.md). Players type these or open a
/// riffover://add-source link, so they're untrusted, and checked strictly:
///  - absolute https, at most 512 characters, no user info, no query, no fragment;
///  - not a private or local address (localhost, 10.x, 192.168.x, link-local, .local, a Tailscale name …), unless the player
///    typed it in Settings and so explicitly added it as local; only then is plain http allowed too.
/// The same address checks run again on every connection (<see cref="IsPublicAddress"/>), against what the
/// host name actually resolves to.
/// </summary>
public static class SourceUrl
{
    public const int MaxLength = 512;

    /// <summary>The normalized base URL ("https://charts.example.com/api", no trailing slash), or an error a player can read.</summary>
    public static bool TryNormalize(string? text, bool allowLocal, out string url, out bool isLocal, out string error)
    {
        url = "";
        isLocal = false;
        error = "";
        var s = (text ?? "").Trim();
        if (s.Length == 0)
        {
            error = "Enter the source's address.";
            return false;
        }

        if (s.Length > MaxLength)
        {
            error = "That address is too long.";
            return false;
        }

        foreach (var c in s)
        {
            if (c <= ' ' || c > '~')
            {
                error = "That address has spaces or characters a web address can't have.";
                return false;
            }
        }

        if (!s.Contains("://", StringComparison.Ordinal))
        {
            s = "https://" + s;
        }

        if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || u.Host.Length == 0)
        {
            error = "That isn't a web address.";
            return false;
        }

        if (u.UserInfo.Length > 0)
        {
            error = "Source addresses can't carry a user name or password.";
            return false;
        }

        if (u.Query.Length > 0 || u.Fragment.Length > 0 || s.Contains('?') || s.Contains('#'))
        {
            error = "A source address is just the base URL, without ? or #.";
            return false;
        }

        var local = IsLocalHost(u.Host);
        if (u.Scheme == Uri.UriSchemeHttp)
        {
            if (!(allowLocal && local))
            {
                error = local ? "Plain http only works for a source on this PC or your home network, added in Settings." : "Sources must use https.";
                return false;
            }
        }
        else if (u.Scheme != Uri.UriSchemeHttps)
        {
            error = "Sources must use https.";
            return false;
        }

        if (local && !allowLocal)
        {
            error = "That's a local address. Sources on this PC or your home network can only be added in Settings.";
            return false;
        }

        isLocal = local;
        var path = u.AbsolutePath.TrimEnd('/');
        url = $"{u.Scheme}://{u.Authority.ToLowerInvariant()}{path}";
        return true;
    }

    /// <summary>
    /// Whether the game may request this URL for a source (its endpoints, or a redirect target): https without
    /// user info to a host that isn't a local name; for a local source, http too, and local hosts.
    /// </summary>
    public static bool TryNormalizeTarget(string url, bool local)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.UserInfo.Length > 0 || u.Host.Length == 0)
        {
            return false;
        }

        if (local)
        {
            return u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp;
        }

        return u.Scheme == Uri.UriSchemeHttps && !IsLocalHost(u.Host);
    }

    /// <summary>A path of the source: "{base}/songs" with the query added (values escaped).</summary>
    public static string Endpoint(string baseUrl, string path, params (string Key, string? Value)[] query)
    {
        var sb = new System.Text.StringBuilder(baseUrl.TrimEnd('/'));
        if (path.Length > 0)
        {
            sb.Append('/').Append(path.TrimStart('/'));
        }

        var first = true;
        foreach (var (k, v) in query)
        {
            if (string.IsNullOrEmpty(v))
            {
                continue;
            }

            sb.Append(first ? '?' : '&').Append(Uri.EscapeDataString(k)).Append('=').Append(Uri.EscapeDataString(v));
            first = false;
        }

        return sb.ToString();
    }

    /// <summary>
    /// localhost, *.localhost, *.local, *.internal, *.lan, *.home.arpa, *.ts.net (Tailscale names, which only resolve
    /// to addresses on the player's tailnet), or a private/loopback/link-local IP literal.
    /// </summary>
    public static bool IsLocalHost(string host)
    {
        var h = host.Trim('[', ']').TrimEnd('.').ToLowerInvariant();
        if (h is "localhost" || h.EndsWith(".localhost", StringComparison.Ordinal) || h.EndsWith(".local", StringComparison.Ordinal)
            || h.EndsWith(".internal", StringComparison.Ordinal) || h.EndsWith(".lan", StringComparison.Ordinal) || h.EndsWith(".home.arpa", StringComparison.Ordinal)
            || h.EndsWith(".ts.net", StringComparison.Ordinal))
        {
            return true;
        }

        return IPAddress.TryParse(h, out var ip) && !IsPublicAddress(ip);
    }

    /// <summary>False for loopback, private (RFC 1918, ULA), link-local, CGNAT, multicast, unspecified and other non-public addresses.</summary>
    public static bool IsPublicAddress(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.None) || ip.Equals(IPAddress.IPv6None))
        {
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return !(b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224
                || (b[0] == 100 && b[1] >= 64 && b[1] < 128) // CGNAT
                || (b[0] == 169 && b[1] == 254) // link-local
                || (b[0] == 172 && b[1] >= 16 && b[1] < 32)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 192 && b[1] == 0 && b[2] == 0)
                || (b[0] == 198 && (b[1] == 18 || b[1] == 19)));
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = ip.GetAddressBytes();
            return !(ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || (b[0] & 0xfe) == 0xfc);
        }

        return false;
    }
}
