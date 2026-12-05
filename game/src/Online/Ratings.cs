using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Online;

/// <summary>A player's vote on a chart: thumbs up, thumbs down, or none.</summary>
public enum Vote
{
    None,
    Up,
    Down,
}

/// <summary>A listing's votes, and the player's own (when signed in).</summary>
public sealed record RatingState(int Up, int Down, Vote Mine);

public enum RateOutcome
{
    Ok,

    /// <summary>The server has no finished run of this chart from the player (yet): it only takes votes after one.</summary>
    NeedsRun,
    SignedOut,

    /// <summary>Riffover couldn't be reached: worth trying again later.</summary>
    Offline,
    Failed,
}

/// <summary>
/// Chart ratings: 👍/👎 on Riffover's own listings ("official:&lt;id&gt;", "community:&lt;id&gt;"), only after finishing a
/// run of the chart (the server checks for the uploaded run). Ranked by the lower bound of the Wilson score interval on
/// the 👍 share, so two votes, both 👍, don't outrank two hundred at 95%. No Godot here: unit tested.
/// </summary>
public static class Ratings
{
    /// <summary>The listings that take votes: Riffover's own source.</summary>
    public static bool Rateable(string songRef) =>
        songRef.StartsWith("official:", StringComparison.Ordinal) || songRef.StartsWith("community:", StringComparison.Ordinal);

    /// <summary>The lower bound of the 95% Wilson interval on the 👍 share (0 with no votes).</summary>
    public static double Rank(int up, int down)
    {
        var n = up + down;
        if (n <= 0)
        {
            return 0;
        }

        const double z = 1.96;
        var p = (double)up / n;
        var z2 = z * z;
        return (p + z2 / (2 * n) - z * Math.Sqrt((p * (1 - p) + z2 / (4 * n)) / n)) / (1 + z2 / n);
    }

    /// <summary>"94% ▲ · 210", or "" with no votes.</summary>
    public static string Label(int up, int down)
    {
        var n = up + down;
        return n <= 0 ? "" : $"{(int)Math.Round(100.0 * up / n)}% ▲ · {n:N0}";
    }

    private static string Wire(Vote v) => v == Vote.Up ? "up" : "down";

    private static Vote Parse(JsonElement e) =>
        e.ValueKind == JsonValueKind.String ? e.GetString() switch { "up" => Vote.Up, "down" => Vote.Down, _ => Vote.None } : Vote.None;

    private static string Url(AccountClient account, string songRef) => $"{account.ApiBase.TrimEnd('/')}/explore/{Uri.EscapeDataString(songRef)}/rating";

    /// <summary>The listing's votes and the player's own. Null when it can't be read (signed out, offline, unknown listing).</summary>
    public static async Task<RatingState?> GetAsync(AccountClient account, string songRef, CancellationToken ct)
    {
        try
        {
            using var res = await account.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Get, Url(account, songRef)), ct);
            return res is { IsSuccessStatusCode: true } ? await ReadState(res, ct) : null;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Votes (or, with <see cref="Vote.None"/>, takes the vote back).</summary>
    public static async Task<(RateOutcome Outcome, RatingState? State)> SetAsync(AccountClient account, string songRef, Vote vote, CancellationToken ct)
    {
        try
        {
            using var res = await account.SendAuthorized(() => vote == Vote.None
                ? new HttpRequestMessage(HttpMethod.Delete, Url(account, songRef))
                : new HttpRequestMessage(HttpMethod.Put, Url(account, songRef))
                {
                    Content = new StringContent($$"""{"vote":"{{Wire(vote)}}"}""", Encoding.UTF8, "application/json"),
                }, ct);
            if (res == null)
            {
                return (RateOutcome.SignedOut, null);
            }

            if (res.IsSuccessStatusCode)
            {
                return (RateOutcome.Ok, await ReadState(res, ct));
            }

            return res.StatusCode switch
            {
                HttpStatusCode.Forbidden => (RateOutcome.NeedsRun, null),
                HttpStatusCode.Unauthorized => (RateOutcome.SignedOut, null),
                HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError => (RateOutcome.Offline, null),
                _ => (RateOutcome.Failed, null),
            };
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return (RateOutcome.Offline, null);
        }
        catch (JsonException)
        {
            return (RateOutcome.Failed, null);
        }
    }

    private static async Task<RatingState> ReadState(HttpResponseMessage res, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        int Count(string name) => root.TryGetProperty(name, out var v) && v.TryGetInt32(out var n) ? Math.Max(0, n) : 0;
        return new RatingState(Count("up"), Count("down"), root.TryGetProperty("vote", out var mine) ? Parse(mine) : Vote.None);
    }
}
