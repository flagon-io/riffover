using System;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Online;

/// <summary>
/// riffover.com telling an old build to update (docs/api.md, "Old game builds"): <c>Deprecation</c> (RFC 9745, "@" and
/// unix seconds), <c>Sunset</c> (RFC 8594, an HTTP date), <c>Riffover-Minimum-Build</c> (the build to get to) and a
/// <c>Link</c> with rel="successor-version" (where to get it). Nothing here stops anything working: the game says
/// which build to update to, more firmly once the sunset date has passed.
/// </summary>
public sealed record SupportNotice(DateTimeOffset? DeprecatedAt, DateTimeOffset? Sunset, int MinimumBuild, string Successor)
{
    public bool PastSunset(DateTimeOffset now) => Sunset is { } s && now >= s;

    /// <summary>Whether a player would be told something different: the build to get to or the sunset (not when it was deprecated).</summary>
    public bool SaysTheSameAs(SupportNotice? other) => other is not null && other.MinimumBuild == MinimumBuild && other.Sunset == Sunset;
}

/// <summary>Reads support headers from Riffover's API responses and keeps the latest notice. Engine-free, thread-safe.</summary>
public static class ServerSupport
{
    private static SupportNotice? _notice;

    /// <summary>The latest notice from riffover.com, or null (this build is supported, or nothing has been heard).</summary>
    public static SupportNotice? Notice => Volatile.Read(ref _notice);

    /// <summary>Raised (on whatever thread the response came in on) when a notice first arrives or changes.</summary>
    public static event Action<SupportNotice>? Changed;

    public static void Observe(HttpResponseMessage res)
    {
        SupportNotice? notice;
        try
        {
            notice = Read(res);
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException)
        {
            return; // a header we can't read never breaks the call it came with
        }

        if (notice is null || notice == Notice)
        {
            return;
        }

        Volatile.Write(ref _notice, notice);
        Changed?.Invoke(notice);
    }

    /// <summary>Forget what was heard (tests).</summary>
    public static void Reset() => Volatile.Write(ref _notice, null);

    /// <summary>The notice in one response, or null when it carries none.</summary>
    public static SupportNotice? Read(HttpResponseMessage res)
    {
        var deprecated = First(res, "Deprecation") is { } d ? ParseDeprecation(d) : null;
        var sunset = First(res, "Sunset") is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when) ? when : (DateTimeOffset?)null;
        var minimum = int.TryParse(First(res, "Riffover-Minimum-Build"), NumberStyles.None, CultureInfo.InvariantCulture, out var m) ? m : 0;
        if (deprecated == null && sunset == null && minimum <= 0)
        {
            return null;
        }

        var successor = res.Headers.TryGetValues("Link", out var links) ? Successor(string.Join(",", links)) : "";
        return new SupportNotice(deprecated, sunset, minimum, successor);
    }

    /// <summary>RFC 9745's "@1767225600"; also an HTTP date, as the older drafts sent.</summary>
    public static DateTimeOffset? ParseDeprecation(string value)
    {
        var v = value.Trim();
        if (v.StartsWith('@') && long.TryParse(v[1..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var secs)
            && secs >= DateTimeOffset.MinValue.ToUnixTimeSeconds() && secs <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return DateTimeOffset.FromUnixTimeSeconds(secs);
        }

        return DateTimeOffset.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var when) ? when : null;
    }

    /// <summary>The rel="successor-version" target in a Link header, or "".</summary>
    public static string Successor(string link)
    {
        foreach (Match m in Regex.Matches(link, "<([^>]+)>\\s*((?:;\\s*[^;,]+)*)"))
        {
            if (Regex.IsMatch(m.Groups[2].Value, "rel\\s*=\\s*\"?[^\";,]*\\bsuccessor-version\\b", RegexOptions.IgnoreCase))
            {
                return m.Groups[1].Value;
            }
        }

        return "";
    }

    private static string? First(HttpResponseMessage res, string name) =>
        res.Headers.TryGetValues(name, out var v) ? v.FirstOrDefault() : null;
}

/// <summary>An HTTP handler for Riffover's API clients: every response is read for a support notice on its way back.</summary>
public sealed class ServerSupportHandler : DelegatingHandler
{
    public ServerSupportHandler(HttpMessageHandler inner) : base(inner)
    {
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var res = await base.SendAsync(request, ct);
        ServerSupport.Observe(res);
        return res;
    }
}
