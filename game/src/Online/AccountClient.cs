using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Online;

/// <summary>A sign-in in progress: what to show the player (the code, the page and a QR of the page with the code filled in).</summary>
public sealed record DeviceAuthorization(string DeviceCode, string UserCode, string VerificationUri, string VerificationUriComplete, DateTime ExpiresAt, int IntervalSec);

public enum SignInOutcome
{
    SignedIn,
    Denied,
    Expired,
    Cancelled,
    Failed,
}

public enum RefreshOutcome
{
    Ok,

    /// <summary>The session is gone (signed out on the website, or an old token was reused): sign in again.</summary>
    SignedOut,

    /// <summary>Couldn't reach Riffover: try again later, the sign-in still stands.</summary>
    Offline,
}

/// <summary>
/// Signing the game in to a Riffover account with the OAuth 2.0 device authorization flow (RFC 8628), and
/// keeping its tokens fresh. The game shows the code (and a QR code) and opens riffover.com/link in the
/// browser; the player approves there, and <see cref="PollAsync"/> finishes by itself. No local web
/// server, no custom URL scheme. Endpoints: docs/api.md. Engine-free; the HttpClient is injectable.
///
/// Riffover is never needed to play: every call here can fail and the game carries on (see
/// docs/works-without-riffover.md).
/// </summary>
public sealed class AccountClient
{
    public const string DeviceCodeGrant = "urn:ietf:params:oauth:grant-type:device_code";

    private readonly HttpClient _http;
    private readonly ITokenStore _store;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Func<DateTime> _now;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private AccountTokens? _tokens;

    public AccountClient(HttpClient http, string apiBase, ITokenStore store, Func<TimeSpan, CancellationToken, Task>? delay = null, Func<DateTime>? now = null)
    {
        _http = http;
        ApiBase = apiBase.TrimEnd('/');
        _store = store;
        _delay = delay ?? Task.Delay;
        _now = now ?? (() => DateTime.UtcNow);
        _tokens = store.Load();
    }

    /// <summary>https://api.riffover.com, or RIFFOVER_API for a local copy of the website (http://localhost:3102/api).</summary>
    public static string DefaultApiBase => Environment.GetEnvironmentVariable("RIFFOVER_API") is { Length: > 0 } api ? api : "https://api.riffover.com";

    public string ApiBase { get; }

    public bool SignedIn => _tokens != null;

    public string Username => _tokens?.Username ?? "";

    public string DisplayName => _tokens is { } t ? (t.DisplayName.Length > 0 ? t.DisplayName : t.Username) : "";

    /// <summary>The id of the player's picture on riffover.com, from /me, or "" (none, or not read yet).</summary>
    public string Picture => _tokens?.Picture ?? "";

    /// <summary>A picture's id from its address ("https://www.riffover.com/avatars/&lt;id&gt;/512"), or "".</summary>
    public static string PictureIdOf(string? url) =>
        url != null && System.Text.RegularExpressions.Regex.Match(url, "/avatars/([0-9a-f]{32})(?:/|$)") is { Success: true } m ? m.Groups[1].Value : "";

    /// <summary>Where riffover.com serves a picture, at 48, 128 or 512 px: the website beside this API.</summary>
    public string PictureUrl(string id, int size) => $"{SiteBase}/avatars/{id}/{size}";

    /// <summary>The website's origin for this API: https://api.riffover.com → https://www.riffover.com; http://localhost:3100/api → http://localhost:3100.</summary>
    public string SiteBase
    {
        get
        {
            var api = new Uri(ApiBase.TrimEnd('/') + "/");
            if (api.AbsolutePath.StartsWith("/api", StringComparison.Ordinal))
            {
                return api.GetLeftPart(UriPartial.Authority);
            }

            var host = api.Host.StartsWith("api.", StringComparison.Ordinal) ? "www." + api.Host[4..] : api.Host;
            return $"{api.Scheme}://{host}{(api.IsDefaultPort ? "" : ":" + api.Port)}";
        }
    }

    public bool Persistent => _store.Persistent;

    /// <summary>Fires when the website ended this device's session (signed out there, or a copied token was caught).</summary>
    public event Action? SignedOutRemotely;

    private string Url(string path) => ApiBase + path;

    private static StringContent Json(object body) => new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");

    /// <summary>Step 1: ask for a code to show. Throws HttpRequestException when Riffover can't be reached.</summary>
    public async Task<DeviceAuthorization> StartAsync(string deviceName, string platform, CancellationToken ct)
    {
        using var res = await _http.PostAsync(Url("/devices/authorizations"), Json(new { device_name = deviceName, platform }), ct);
        var doc = await ReadJson(res, ct);
        if (!res.IsSuccessStatusCode)
        {
            throw new HttpRequestException(Message(doc, $"Riffover answered {(int)res.StatusCode}."));
        }

        var r = doc.RootElement;
        return new DeviceAuthorization(
            r.GetProperty("device_code").GetString()!,
            r.GetProperty("user_code").GetString()!,
            r.GetProperty("verification_uri").GetString()!,
            r.GetProperty("verification_uri_complete").GetString()!,
            _now().AddSeconds(r.GetProperty("expires_in").GetInt32()),
            Math.Max(1, r.GetProperty("interval").GetInt32()));
    }

    /// <summary>
    /// Step 2: poll until the player approves (or turns it down, or the code runs out). Waits the interval
    /// between polls, five seconds longer after each slow_down. On success the tokens are stored and the
    /// player's name is read from /me.
    /// </summary>
    public async Task<SignInOutcome> PollAsync(DeviceAuthorization auth, CancellationToken ct)
    {
        var interval = auth.IntervalSec;
        try
        {
            while (true)
            {
                await _delay(TimeSpan.FromSeconds(interval), ct);
                if (_now() > auth.ExpiresAt)
                {
                    return SignInOutcome.Expired;
                }

                HttpResponseMessage res;
                try
                {
                    res = await _http.PostAsync(Url("/devices/tokens"), Json(new { grant_type = DeviceCodeGrant, device_code = auth.DeviceCode }), ct);
                }
                catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
                {
                    interval = Math.Min(60, interval * 2); // the network blinked: keep trying until the code expires
                    continue;
                }

                using (res)
                {
                    var doc = await ReadJson(res, ct);
                    if (res.IsSuccessStatusCode)
                    {
                        Store(doc.RootElement, username: "", displayName: "");
                        await RefreshProfileAsync(ct);
                        return SignInOutcome.SignedIn;
                    }

                    switch (ErrorCode(doc))
                    {
                        case "authorization_pending":
                            break;
                        case "slow_down":
                            interval += 5;
                            break;
                        case "access_denied":
                            return SignInOutcome.Denied;
                        case "expired_token":
                            return SignInOutcome.Expired;
                        default:
                            if ((int)res.StatusCode >= 500)
                            {
                                interval = Math.Min(60, interval * 2);
                                break;
                            }

                            return SignInOutcome.Failed;
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            return SignInOutcome.Cancelled;
        }
    }

    private void Store(JsonElement r, string username, string displayName)
    {
        var tokens = new AccountTokens
        {
            AccessToken = r.GetProperty("access_token").GetString()!,
            RefreshToken = r.GetProperty("refresh_token").GetString()!,
            AccessExpiresAt = _now().AddSeconds(r.GetProperty("expires_in").GetInt32()),
            Username = username.Length > 0 ? username : _tokens?.Username ?? "",
            DisplayName = displayName.Length > 0 ? displayName : _tokens?.DisplayName ?? "",
            Picture = _tokens?.Picture ?? "",
        };
        _tokens = tokens;
        _store.Save(tokens);
    }

    /// <summary>
    /// Trade the refresh token for a new pair (the old one stops working). Signed out for good on invalid_grant.
    /// <paramref name="stale"/>: the access token the caller found wanting. The API keeps one access token a device,
    /// and each refresh replaces it, so when another request already refreshed while this one waited, its new token is
    /// used as it is: refreshing again would cancel it under that request's retry, which then got a 401.
    /// </summary>
    public async Task<RefreshOutcome> RefreshAsync(CancellationToken ct, string? stale = null)
    {
        await _refreshLock.WaitAsync(ct);
        try
        {
            var current = _tokens;
            if (current == null)
            {
                return RefreshOutcome.SignedOut;
            }

            if (stale != null && current.AccessToken != stale)
            {
                return RefreshOutcome.Ok;
            }

            HttpResponseMessage res;
            try
            {
                res = await _http.PostAsync(Url("/devices/tokens"), Json(new { grant_type = "refresh_token", refresh_token = current.RefreshToken }), ct);
            }
            catch (HttpRequestException)
            {
                return RefreshOutcome.Offline;
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                return RefreshOutcome.Offline; // timed out
            }

            using (res)
            {
                var doc = await ReadJson(res, ct);
                if (res.IsSuccessStatusCode)
                {
                    Store(doc.RootElement, current.Username, current.DisplayName);
                    return RefreshOutcome.Ok;
                }

                if (ErrorCode(doc) == "invalid_grant")
                {
                    ForgetSignIn();
                    SignedOutRemotely?.Invoke();
                    return RefreshOutcome.SignedOut;
                }

                return RefreshOutcome.Offline;
            }
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>A usable access token, refreshed first when it's about to expire. Null when signed out or offline.</summary>
    public async Task<string?> AccessTokenAsync(CancellationToken ct)
    {
        if (_tokens == null)
        {
            return null;
        }

        if (_tokens.AccessExpiresAt - _now() < TimeSpan.FromMinutes(1) && await RefreshAsync(ct, _tokens.AccessToken) != RefreshOutcome.Ok)
        {
            return null;
        }

        return _tokens?.AccessToken;
    }

    /// <summary>The player's name, from /me. False if it couldn't be read (offline is fine: the sign-in stands).</summary>
    public async Task<bool> RefreshProfileAsync(CancellationToken ct)
    {
        try
        {
            using var res = await SendAuthorized(() => new HttpRequestMessage(HttpMethod.Get, Url("/me")), ct);
            if (res == null || !res.IsSuccessStatusCode)
            {
                return false;
            }

            var r = (await ReadJson(res, ct)).RootElement;
            if (_tokens is { } t)
            {
                _tokens = t with
                {
                    Username = Text(r, "username") ?? t.Username,
                    DisplayName = Text(r, "display_name") ?? t.DisplayName,
                    Picture = PictureIdOf(Text(r, "avatar_url")),
                };
                _store.Save(_tokens);
            }

            return true;
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            // Offline or timed out: the sign-in stands, the name is read next time. (A timeout must not
            // escape as a cancellation: PollAsync would report a sign-in that worked as cancelled.)
            return false;
        }
    }

    /// <summary>
    /// Sends a request with the access token, refreshing and retrying once on a 401. Null when signed out
    /// (or when the refresh couldn't reach Riffover). Network errors throw HttpRequestException.
    /// </summary>
    public async Task<HttpResponseMessage?> SendAuthorized(Func<HttpRequestMessage> make, CancellationToken ct)
    {
        var token = await AccessTokenAsync(ct);
        if (token == null)
        {
            return null;
        }

        var req = make();
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var res = await _http.SendAsync(req, ct);
        if (res.StatusCode != HttpStatusCode.Unauthorized)
        {
            return res;
        }

        res.Dispose();
        if (await RefreshAsync(ct, token) != RefreshOutcome.Ok || _tokens == null)
        {
            return null;
        }

        var retry = make();
        retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokens.AccessToken);
        return await _http.SendAsync(retry, ct);
    }

    /// <summary>Sign out here: tell Riffover (best effort, so the session also leaves the website's device list) and forget the tokens.</summary>
    public async Task SignOutAsync(CancellationToken ct)
    {
        var tokens = _tokens;
        ForgetSignIn();
        if (tokens == null)
        {
            return;
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Delete, Url("/sessions/current"));
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
            using var _ = await _http.SendAsync(req, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            // Offline: the website signs this device out by itself once it goes unused.
        }
    }

    private void ForgetSignIn()
    {
        _tokens = null;
        _store.Clear();
    }

    private static async Task<JsonDocument> ReadJson(HttpResponseMessage res, CancellationToken ct)
    {
        var text = await res.Content.ReadAsStringAsync(ct);
        try
        {
            return JsonDocument.Parse(text.Length > 0 ? text : "{}");
        }
        catch (JsonException)
        {
            return JsonDocument.Parse("{}");
        }
    }

    private static string? Text(JsonElement r, string name) =>
        r.ValueKind == JsonValueKind.Object && r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string ErrorCode(JsonDocument doc) =>
        doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString()! : "";

    internal static string Message(JsonDocument doc, string fallback) =>
        doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString()! : fallback;
}
