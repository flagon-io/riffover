using Riffover.Online;

namespace Riffover.Tests.Online;

/// <summary>
/// Friends against a real copy of the website (cd web &amp;&amp; npm run dev), with two players' game tokens. Runs only
/// when RIFFOVER_TEST_API (e.g. http://localhost:3100/api), RIFFOVER_TEST_TOKEN_A/_B and RIFFOVER_TEST_USER_A/_B are set:
/// the two follow each other, see each other online and in a room, and one removes the other.
/// </summary>
public sealed class FriendsLiveTests
{
    private static FriendsClient? Client(string which, out string username)
    {
        username = Environment.GetEnvironmentVariable($"RIFFOVER_TEST_USER_{which}") ?? "";
        if (Environment.GetEnvironmentVariable("RIFFOVER_TEST_API") is not { Length: > 0 } api
            || Environment.GetEnvironmentVariable($"RIFFOVER_TEST_TOKEN_{which}") is not { Length: > 0 } token || username.Length == 0)
        {
            return null;
        }

        var store = new MemoryTokenStore();
        store.Save(new AccountTokens { AccessToken = token, RefreshToken = "unused", AccessExpiresAt = DateTime.UtcNow.AddMinutes(50), Username = username });
        return new FriendsClient(new AccountClient(new HttpClient(), api, store));
    }

    [Fact]
    public async Task Two_players_become_friends_see_each_other_online_and_one_removes_the_other()
    {
        if (Client("A", out var userA) is not { } a || Client("B", out var userB) is not { } b)
        {
            return;
        }

        var ct = CancellationToken.None;
        await a.UnfollowAsync(userB, ct);
        await b.UnfollowAsync(userA, ct);

        Assert.Equal((true, ""), await a.FollowAsync(userB, ct));
        var bSees = (await b.PeopleAsync(ct))!.Single(p => p.Username == userA);
        Assert.True(bSees is { FollowsYou: true, Friend: false, Presence: null });

        Assert.Equal((true, ""), await b.FollowAsync(userA, ct));
        Assert.True(await b.ReportAsync(new Activity("room", "ABC234"), ct));
        var aSees = (await a.PeopleAsync(ct))!.Single(p => p.Username == userB);
        Assert.True(aSees.Friend);
        Assert.Equal("ABC234", aSees.Room);
        Assert.Equal("IN A ROOM · JOIN", FriendsClient.StatusOf(aSees, DateTime.UtcNow));

        await b.SignOffAsync(ct);
        aSees = (await a.PeopleAsync(ct))!.Single(p => p.Username == userB);
        Assert.False(aSees.Online);
        Assert.Equal("SEEN JUST NOW", FriendsClient.StatusOf(aSees, DateTime.UtcNow));

        Assert.True(await a.UnfollowAsync(userB, ct));
        aSees = (await a.PeopleAsync(ct))!.Single(p => p.Username == userB);
        Assert.True(aSees is { Friend: false, FollowsYou: true, Presence: null });
        Assert.Equal((false, "No player by that name."), await a.FollowAsync("nobody-by-this-name-xyz", ct));
    }
}
