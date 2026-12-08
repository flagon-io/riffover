using System.Net;
using System.Text;
using Riffover.Online;

namespace Riffover.Tests.Online;

public sealed class FriendsClientTests
{
    private static readonly DateTime Now = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    private static (FriendsClient, FakeHttp) Make(Func<FakeHttp.Seen, HttpResponseMessage> answer)
    {
        var http = new FakeHttp(answer);
        var store = new MemoryTokenStore();
        store.Save(new AccountTokens { AccessToken = "rva_1", RefreshToken = "rvr_1", AccessExpiresAt = Now.AddHours(1), Username = "me" });
        return (new FriendsClient(new AccountClient(new HttpClient(http), "https://api.example.com", store, now: () => Now)), http);
    }

    private const string Following = """
        {"items":[
          {"username":"ben","display_name":"Ben","friend":true,"presence":{"online":true,"activity":"room","room_code":"ABC234","last_seen_at":"2026-12-07T11:59:30Z"}},
          {"username":"cat","display_name":"Cat","friend":true,"presence":{"online":false,"activity":null,"room_code":null,"last_seen_at":"2026-12-07T09:00:00Z"}},
          {"username":"dan","display_name":"Dan","friend":false},
          {"username":"eve","display_name":"Eve","friend":true,"presence":{"online":true,"activity":"playing","room_code":null,"last_seen_at":"2026-12-07T11:59:50Z"}}
        ]}
        """;

    private const string Followers = """
        {"items":[
          {"username":"ben","display_name":"Ben","friend":true},
          {"username":"fay","display_name":"Fay","friend":false}
        ]}
        """;

    [Fact]
    public async Task Merges_both_lists_friends_first_with_rooms_to_join_on_top()
    {
        var (client, http) = Make(s => FakeHttp.Json(HttpStatusCode.OK, s.Path == "/me/following" ? Following : Followers));
        var people = (await client.PeopleAsync(CancellationToken.None))!;
        Assert.Equal(new[] { "ben", "eve", "cat", "fay", "dan" }, people.Select(p => p.Username));
        Assert.Equal("ABC234", people[0].Room);
        Assert.True(people[0].Friend && people[0].YouFollow && people[0].FollowsYou);
        Assert.True(people[3] is { Friend: false, FollowsYou: true, YouFollow: false });
        Assert.True(people[4] is { Friend: false, FollowsYou: false, YouFollow: true });
        Assert.Equal("rva_1", http.Requests[0].Bearer);
    }

    [Fact]
    public async Task Rows_say_what_each_person_is_doing()
    {
        var (client, _) = Make(s => FakeHttp.Json(HttpStatusCode.OK, s.Path == "/me/following" ? Following : Followers));
        var people = (await client.PeopleAsync(CancellationToken.None))!;
        Assert.Equal(new[] { "IN A ROOM · JOIN", "PLAYING", "SEEN 3 H AGO", "FOLLOWS YOU", "YOU FOLLOW THEM" }, people.Select(p => FriendsClient.StatusOf(p, Now)));
    }

    [Fact]
    public async Task Following_and_removing_go_to_the_website_with_its_reasons()
    {
        var (client, http) = Make(s => s.Path == "/me/following/nobody"
            ? FakeHttp.Json(HttpStatusCode.NotFound, """{"message":"No player by that name."}""")
            : new HttpResponseMessage(HttpStatusCode.NoContent));
        Assert.Equal((true, ""), await client.FollowAsync("@ben", CancellationToken.None));
        Assert.Equal(HttpMethod.Put, http.Requests[0].Method);
        Assert.Equal("/me/following/ben", http.Requests[0].Path);
        Assert.Equal((false, "No player by that name."), await client.FollowAsync("nobody", CancellationToken.None));
        Assert.Equal((false, "That isn't a username."), await client.FollowAsync("a/b", CancellationToken.None));
        Assert.True(await client.UnfollowAsync("ben", CancellationToken.None));
        Assert.Equal(HttpMethod.Delete, http.Requests[^1].Method);
    }

    [Fact]
    public async Task Tells_friends_what_the_player_is_doing_and_signs_off()
    {
        var (client, http) = Make(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        Assert.True(await client.ReportAsync(new Activity("room", "ABC234"), CancellationToken.None));
        Assert.Equal("""{"activity":"room","room":"ABC234"}""", Encoding.UTF8.GetString(http.Requests[0].Body));
        Assert.True(await client.ReportAsync(new Activity("playing", "ABC234"), CancellationToken.None));
        Assert.Equal("""{"activity":"playing","room":null}""", Encoding.UTF8.GetString(http.Requests[1].Body));
        await client.SignOffAsync(CancellationToken.None);
        Assert.Equal(HttpMethod.Delete, http.Requests[2].Method);
        Assert.Equal("/me/presence", http.Requests[2].Path);
    }

    [Fact]
    public void Lists_that_arent_lists_are_empty()
    {
        Assert.Empty(FriendsClient.Parse("{}"));
        Assert.Empty(FriendsClient.Parse("nope"));
        Assert.Single(FriendsClient.Parse("""{"items":[{"username":"a"},{"display_name":"no name"}]}"""));
    }

    [Fact]
    public void Invites_are_read_as_the_api_sends_them()
    {
        var invites = FriendsClient.ParseInvites("""
            {"items":[
              {"id":"a1","from":{"username":"sam","display_name":"Sam","avatar_url":null,"url":"x"},"room_code":"K7Q2MX","created_at":"2026-12-07T18:00:00.000Z","expires_at":"2026-12-07T18:10:00.000Z"},
              {"id":"","from":{"username":"lee"},"room_code":"K7Q2MX"},
              {"id":"b2","from":{"username":"alex"},"room_code":"SHORT"}
            ]}
            """);
        var only = Assert.Single(invites);
        Assert.Equal(("a1", "sam", "Sam", "K7Q2MX"), (only.Id, only.Username, only.DisplayName, only.RoomCode));
        Assert.Equal(new DateTime(2026, 12, 7, 18, 10, 0, DateTimeKind.Utc), only.ExpiresAt);
        Assert.Empty(FriendsClient.ParseInvites("not json"));
    }
}
