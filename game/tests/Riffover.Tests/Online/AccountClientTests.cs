using System.Net;
using System.Text;
using System.Text.Json;
using Riffover.Online;

namespace Riffover.Tests.Online;

/// <summary>The device sign-in and the token lifecycle against a scripted API (docs/api.md).</summary>
public class AccountClientTests
{
    private const string Api = "https://api.example.com";

    private static readonly string MeJson = """{"username":"sample-player","display_name":"Sample Player","avatar_url":null,"profile_url":"https://example.com/u/sample-player","private":false,"scope":"scores"}""";

    private sealed class Clock
    {
        public DateTime Now = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
    }

    private static (AccountClient Client, FakeHttp Http, List<TimeSpan> Delays, Clock Clock) Make(Func<FakeHttp.Seen, HttpResponseMessage> answer, ITokenStore store)
    {
        var http = new FakeHttp(answer);
        var delays = new List<TimeSpan>();
        var clock = new Clock();
        var client = new AccountClient(new HttpClient(http), Api, store, (d, _) =>
        {
            delays.Add(d);
            clock.Now += d;
            return Task.CompletedTask;
        }, () => clock.Now);
        return (client, http, delays, clock);
    }

    private static MemoryTokenStore SignedIn(string access = "rva_old", string refresh = "rvr_old", DateTime? expires = null)
    {
        var store = new MemoryTokenStore();
        store.Save(new AccountTokens
        {
            AccessToken = access,
            RefreshToken = refresh,
            AccessExpiresAt = expires ?? new DateTime(2026, 12, 5, 13, 0, 0, DateTimeKind.Utc),
            Username = "sample-player",
            DisplayName = "Sample Player",
        });
        return store;
    }

    private static JsonElement Body(FakeHttp.Seen s) => JsonDocument.Parse(Encoding.UTF8.GetString(s.Body)).RootElement;

    [Fact]
    public async Task Device_flow_signs_in_even_when_reading_the_profile_times_out_or_is_odd()
    {
        foreach (var me in new Func<HttpResponseMessage>[]
        {
            () => throw new TaskCanceledException("timed out"),
            () => FakeHttp.Json(HttpStatusCode.OK, """{"username":null}"""),
        })
        {
            var store = new MemoryTokenStore();
            var (client, _, _, _) = Make(req => req.Path switch
            {
                "/devices/tokens" => FakeHttp.Tokens("rva_new", "rvr_new"),
                "/me" => me(),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            }, store);
            var auth = new DeviceAuthorization("dc_1", "WDJB-MJHT", "https://example.com/link", "https://example.com/link?code=WDJB-MJHT",
                new DateTime(2026, 12, 5, 12, 10, 0, DateTimeKind.Utc), 5);

            Assert.Equal(SignInOutcome.SignedIn, await client.PollAsync(auth, CancellationToken.None));
            Assert.True(client.SignedIn);
            Assert.Equal("rva_new", store.Load()?.AccessToken);
        }
    }

    [Fact]
    public async Task Device_flow_waits_through_pending_and_slow_down_then_signs_in()
    {
        var polls = 0;
        var store = new MemoryTokenStore();
        var (client, http, delays, _) = Make(req => req.Path switch
        {
            "/devices/authorizations" => FakeHttp.Json(HttpStatusCode.Created,
                """{"device_code":"dc_1","user_code":"WDJB-MJHT","verification_uri":"https://example.com/link","verification_uri_complete":"https://example.com/link?code=WDJB-MJHT","expires_in":600,"interval":5}"""),
            "/devices/tokens" => ++polls switch
            {
                1 => FakeHttp.Error(HttpStatusCode.BadRequest, "authorization_pending"),
                2 => FakeHttp.Error(HttpStatusCode.BadRequest, "slow_down"),
                _ => FakeHttp.Tokens("rva_new", "rvr_new"),
            },
            "/me" => FakeHttp.Json(HttpStatusCode.OK, MeJson),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, store);

        var auth = await client.StartAsync("Riffover on Windows", "windows", CancellationToken.None);
        Assert.Equal("WDJB-MJHT", auth.UserCode);
        Assert.Equal("https://example.com/link?code=WDJB-MJHT", auth.VerificationUriComplete);
        Assert.Equal("windows", Body(http.Requests[0]).GetProperty("platform").GetString());

        var outcome = await client.PollAsync(auth, CancellationToken.None);

        Assert.Equal(SignInOutcome.SignedIn, outcome);
        Assert.Equal(new[] { 5, 5, 10 }, delays.Select(d => (int)d.TotalSeconds));
        Assert.All(http.Requests.Where(r => r.Path == "/devices/tokens"), r =>
        {
            Assert.Equal(AccountClient.DeviceCodeGrant, Body(r).GetProperty("grant_type").GetString());
            Assert.Equal("dc_1", Body(r).GetProperty("device_code").GetString());
        });
        Assert.Equal("rva_new", http.Requests.Single(r => r.Path == "/me").Bearer);
        Assert.True(client.SignedIn);
        Assert.Equal("Sample Player", client.DisplayName);
        Assert.Equal("sample-player", client.Username);
        Assert.Equal("rvr_new", store.Load()!.RefreshToken);
    }

    [Theory]
    [InlineData("access_denied", SignInOutcome.Denied)]
    [InlineData("expired_token", SignInOutcome.Expired)]
    public async Task Device_flow_stops_when_turned_down_or_expired(string error, SignInOutcome expected)
    {
        var (client, _, _, _) = Make(_ => FakeHttp.Error(HttpStatusCode.BadRequest, error), new MemoryTokenStore());
        var auth = new DeviceAuthorization("dc", "AAAA-BBBB", "u", "u?code", new DateTime(2026, 12, 5, 12, 10, 0, DateTimeKind.Utc), 5);
        Assert.Equal(expected, await client.PollAsync(auth, CancellationToken.None));
        Assert.False(client.SignedIn);
    }

    [Fact]
    public async Task Requests_that_find_the_token_stale_together_refresh_it_once()
    {
        // The API keeps one access token a device: a second refresh would cancel the first's under its retry.
        var refreshes = 0;
        var (client, http, _, _) = Make(req => req.Path switch
        {
            "/devices/tokens" => ++refreshes == 1 ? FakeHttp.Tokens("rva_2", "rvr_2") : FakeHttp.Tokens("rva_3", "rvr_3"),
            _ => req.Bearer == (refreshes == 1 ? "rva_2" : "rva_3") ? FakeHttp.Json(HttpStatusCode.OK, "{}") : new HttpResponseMessage(HttpStatusCode.Unauthorized),
        }, SignedIn());

        // Both were sent with rva_old and turned away; the second gets to refresh after the first already has.
        Assert.Equal(RefreshOutcome.Ok, await client.RefreshAsync(CancellationToken.None, "rva_old"));
        Assert.Equal(RefreshOutcome.Ok, await client.RefreshAsync(CancellationToken.None, "rva_old"));
        Assert.Equal(1, refreshes);

        using var res = await client.SendAuthorized(() => new HttpRequestMessage(HttpMethod.Get, $"{Api}/me/following/shares"), CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, res!.StatusCode);
        Assert.Equal("rva_2", http.Requests.Last().Bearer);
    }

    [Fact]
    public async Task Refresh_rotates_and_stores_the_new_pair()
    {
        var store = SignedIn();
        var (client, http, _, _) = Make(_ => FakeHttp.Tokens("rva_2", "rvr_2"), store);

        Assert.Equal(RefreshOutcome.Ok, await client.RefreshAsync(CancellationToken.None));

        var sent = Body(http.Requests.Single());
        Assert.Equal("refresh_token", sent.GetProperty("grant_type").GetString());
        Assert.Equal("rvr_old", sent.GetProperty("refresh_token").GetString());
        var saved = store.Load()!;
        Assert.Equal("rva_2", saved.AccessToken);
        Assert.Equal("rvr_2", saved.RefreshToken);
        Assert.Equal("Sample Player", saved.DisplayName); // who it is survives the rotation
    }

    [Fact]
    public async Task Invalid_grant_signs_out_and_clears_the_store()
    {
        var store = SignedIn();
        var (client, _, _, _) = Make(_ => FakeHttp.Error(HttpStatusCode.BadRequest, "invalid_grant"), store);
        var told = 0;
        client.SignedOutRemotely += () => told++;

        Assert.Equal(RefreshOutcome.SignedOut, await client.RefreshAsync(CancellationToken.None));

        Assert.False(client.SignedIn);
        Assert.Null(store.Load());
        Assert.Equal(1, told);
    }

    [Fact]
    public async Task Refresh_offline_keeps_the_sign_in()
    {
        var store = SignedIn();
        var (client, _, _, _) = Make(_ => throw new HttpRequestException("no network"), store);

        Assert.Equal(RefreshOutcome.Offline, await client.RefreshAsync(CancellationToken.None));
        Assert.True(client.SignedIn);
        Assert.Equal("rvr_old", store.Load()!.RefreshToken);
    }

    [Fact]
    public async Task A_401_refreshes_once_and_retries_with_the_new_token()
    {
        var store = SignedIn();
        var (client, http, _, _) = Make(req => req.Path switch
        {
            "/devices/tokens" => FakeHttp.Tokens("rva_2", "rvr_2"),
            "/me" when req.Bearer == "rva_old" => FakeHttp.Error(HttpStatusCode.Unauthorized, "invalid_token"),
            "/me" => FakeHttp.Json(HttpStatusCode.OK, MeJson),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }, store);

        Assert.True(await client.RefreshProfileAsync(CancellationToken.None));
        Assert.Equal(new[] { "/me", "/devices/tokens", "/me" }, http.Requests.Select(r => r.Path));
        Assert.Equal("rva_2", http.Requests[^1].Bearer);
    }

    [Fact]
    public async Task An_access_token_about_to_expire_is_refreshed_first()
    {
        var store = SignedIn(expires: new DateTime(2026, 12, 5, 12, 0, 30, DateTimeKind.Utc));
        var (client, http, _, _) = Make(_ => FakeHttp.Tokens("rva_2", "rvr_2"), store);

        Assert.Equal("rva_2", await client.AccessTokenAsync(CancellationToken.None));
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Sign_out_ends_the_session_on_the_server_and_forgets_it_here()
    {
        var store = SignedIn();
        var (client, http, _, _) = Make(_ => new HttpResponseMessage(HttpStatusCode.NoContent), store);

        await client.SignOutAsync(CancellationToken.None);

        var req = http.Requests.Single();
        Assert.Equal(HttpMethod.Delete, req.Method);
        Assert.Equal("/sessions/current", req.Path);
        Assert.Equal("rva_old", req.Bearer);
        Assert.False(client.SignedIn);
        Assert.Null(store.Load());
    }

    [Fact]
    public void Tokens_never_show_up_in_ToString()
    {
        var text = SignedIn("rva_secret_access", "rvr_secret_refresh").Load()!.ToString();
        Assert.DoesNotContain("secret", text);
    }
}
