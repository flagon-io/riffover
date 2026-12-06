using System.Net;
using System.Text;
using Riffover.Game;
using Riffover.Online;

namespace Riffover.Tests.Online;

/// <summary>Favorites and songlists: local edits, the file, and syncing two PCs through a server that keeps the later change.</summary>
public class SonglistsTests
{
    private DateTime _now = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);

    private Songlists Make() => new(() => _now);

    private static readonly SongRef A = new("band|alpha|200", "Alpha", "Band");
    private static readonly SongRef B = new("band|beta|180", "Beta", "Band");

    [Fact]
    public void Favorites_is_always_first_and_toggles()
    {
        var s = Make();
        Assert.Equal("FAVORITES", Assert.Single(s.Lists).Name);
        Assert.True(s.ToggleFavorite(A));
        Assert.True(s.IsFavorite(A.Key));
        Assert.Equal(1, s.Lists[0].Count);
        Assert.False(s.ToggleFavorite(A));
        Assert.False(s.IsFavorite(A.Key));
        Assert.Equal(0, s.Lists[0].Count);
    }

    [Fact]
    public void Lists_are_named_sorted_and_hold_songs_in_the_order_added()
    {
        var s = Make();
        var road = s.CreateList("  Road   trip ");
        var gym = s.CreateList("gym");
        Assert.Equal(new[] { "FAVORITES", "gym", "Road trip" }, s.Lists.Select(l => l.Name));
        s.Add(road, B);
        _now = _now.AddSeconds(1);
        s.Add(road, A);
        Assert.Equal(new[] { B.Key, A.Key }, s.Songs(road).Select(x => x.Key));
        Assert.Equal(new[] { "Road trip" }, s.ListsWith(A.Key).Select(l => l.Name));
        Assert.Empty(s.ListsWith("nope"));
        Assert.Equal(new[] { gym, road }, s.Lists.Skip(1).Select(l => l.Id));
    }

    [Fact]
    public void Blank_names_get_the_next_free_default_and_long_ones_are_cut()
    {
        var s = Make();
        Assert.Equal("MY LIST", s.Find(s.CreateList(""))!.Name);
        Assert.Equal("MY LIST 2", s.Find(s.CreateList("   "))!.Name);
        Assert.Equal(Songlists.MaxNameLength, s.Find(s.CreateList(new string('x', 90)))!.Name.Length);
    }

    [Fact]
    public void Favorites_cannot_be_renamed_or_deleted_and_a_deleted_list_hides_its_songs()
    {
        var s = Make();
        s.Rename(Songlists.FavoritesId, "Mine");
        s.DeleteList(Songlists.FavoritesId);
        Assert.Equal("FAVORITES", s.Lists[0].Name);

        var id = s.CreateList("x");
        s.Add(id, A);
        s.DeleteList(id);
        Assert.Null(s.Find(id));
        Assert.False(s.Contains(id, A.Key));
        Assert.Empty(s.Songs(id));
        s.Add(id, B); // a deleted list takes nothing
        Assert.Empty(s.Songs(id));
    }

    [Fact]
    public void The_file_round_trips_with_what_is_still_to_sync()
    {
        var s = Make();
        s.ToggleFavorite(A);
        var id = s.CreateList("Road trip");
        s.Add(id, B);
        s.Rev = 42;
        s.SyncedUser = "sample-player";

        var back = Songlists.FromJson(s.ToJson(), () => _now);
        Assert.True(back.IsFavorite(A.Key));
        Assert.Equal(new[] { B.Key }, back.Songs(id).Select(x => x.Key));
        Assert.Equal(42, back.Rev);
        Assert.Equal("sample-player", back.SyncedUser);
        Assert.True(back.HasChanges);
        Assert.Single(back.Pending().Lists);
        Assert.Equal(2, back.Pending().Items.Count);
    }

    [Fact]
    public void A_missing_or_broken_file_is_empty_lists()
    {
        var dir = Directory.CreateTempSubdirectory("riffover-lists-");
        try
        {
            Assert.Single(Songlists.Load(Path.Combine(dir.FullName, "none.json")).Lists);
            var bad = Path.Combine(dir.FullName, "bad.json");
            File.WriteAllText(bad, "{ not json");
            Assert.Single(Songlists.Load(bad).Lists);

            var good = Path.Combine(dir.FullName, "songlists.json");
            var s = Make();
            s.ToggleFavorite(A);
            s.Save(good);
            Assert.True(Songlists.Load(good).IsFavorite(A.Key));
            Assert.Empty(Directory.GetFiles(dir.FullName, "*.part"));
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Fact]
    public void Two_PCs_converge_and_the_later_change_wins()
    {
        var server = new FakeServer();
        var desk = Make();
        var laptop = Make();
        desk.BeginAccount("p");
        laptop.BeginAccount("p");

        desk.ToggleFavorite(A);
        var road = desk.CreateList("Road trip");
        desk.Add(road, B);
        server.Sync(desk);
        server.Sync(laptop);
        Assert.True(laptop.IsFavorite(A.Key));
        Assert.Equal(new[] { B.Key }, laptop.Songs(road).Select(x => x.Key));
        Assert.False(desk.HasChanges);
        Assert.False(laptop.HasChanges);

        // The laptop unfavorites A; later, the desk renames the list. Both land everywhere.
        _now = _now.AddMinutes(1);
        laptop.ToggleFavorite(A);
        _now = _now.AddMinutes(1);
        desk.Rename(road, "Long drive");
        server.Sync(laptop);
        server.Sync(desk);
        server.Sync(laptop);
        Assert.False(desk.IsFavorite(A.Key));
        Assert.Equal("Long drive", laptop.Find(road)!.Name);

        // An older change made offline loses to a newer one already on the server.
        var stale = _now.AddMinutes(1);
        _now = _now.AddMinutes(2);
        desk.ToggleFavorite(B); // newer
        server.Sync(desk);
        _now = stale;
        var offline = Songlists.FromJson(laptop.ToJson(), () => _now);
        offline.ToggleFavorite(B); // older (its clock is behind)
        offline.ToggleFavorite(B);
        server.Sync(offline);
        Assert.True(desk.IsFavorite(B.Key));
        Assert.True(offline.IsFavorite(B.Key)); // the desk's newer favorite beat the offline add-then-remove
    }

    [Fact]
    public void Signing_in_sends_what_was_made_signed_out_and_another_account_starts_over()
    {
        var s = Make();
        s.ToggleFavorite(A);
        var server = new FakeServer();
        s.BeginAccount("p");
        server.Sync(s);
        Assert.False(s.HasChanges);
        Assert.True(s.Rev > 0);

        s.BeginAccount("p"); // same account: nothing to redo
        Assert.False(s.HasChanges);

        s.BeginAccount("someone-else");
        Assert.Equal(0, s.Rev);
        Assert.True(s.HasChanges);
    }

    [Fact]
    public void A_change_made_while_a_sync_is_in_flight_stays_pending()
    {
        var s = Make();
        s.ToggleFavorite(A);
        var sent = s.Pending();
        _now = _now.AddSeconds(1);
        s.ToggleFavorite(A); // changed again before the answer came back
        s.Apply(sent, new SyncBatch(5, Array.Empty<ListChange>(), Array.Empty<ItemChange>()));
        Assert.True(s.HasChanges);
        Assert.Equal(5, s.Rev);
    }

    [Fact]
    public void A_big_first_sync_goes_in_rounds()
    {
        var s = Make();
        var id = s.CreateList("Big");
        for (var n = 0; n < 5; n++)
        {
            s.Add(id, new SongRef($"k{n}", "T", "A"));
        }

        var server = new FakeServer();
        var first = s.Pending(maxItems: 2);
        Assert.Equal(2, first.Items.Count);
        Assert.Single(first.Lists);
        s.Apply(first, new SyncBatch(1, Array.Empty<ListChange>(), Array.Empty<ItemChange>()));
        Assert.True(s.HasChanges);
        Assert.Equal(3, s.Pending().Items.Count);
        server.Sync(s);
        Assert.False(s.HasChanges);
    }

    [Fact]
    public void The_wire_round_trips()
    {
        var s = Make();
        s.ToggleFavorite(A);
        s.CreateList("Road trip");
        var batch = s.Pending();
        var json = SonglistSync.Encode(batch);
        Assert.Contains("\"since\":0", json);
        Assert.Contains("\"updated_at\":\"2026-12-05T12:00:00.000Z\"", json);
        var back = SonglistSync.Decode(json.Replace("\"since\"", "\"rev\""));
        Assert.Equal(batch.Lists, back.Lists);
        Assert.Equal(batch.Items, back.Items);
    }

    [Fact]
    public async Task Sending_posts_to_the_sync_endpoint_with_the_token()
    {
        var http = new FakeHttp(_ => FakeHttp.Json(HttpStatusCode.OK, """
            {"rev":7,"lists":[{"id":"abc","name":"Gym","updated_at":"2026-12-05T11:00:00.000Z","deleted":false}],
             "items":[{"list":"abc","key":"k","title":"T","artist":"A","added_at":"2026-12-05T11:00:00.000Z","updated_at":"2026-12-05T11:00:00.000Z","deleted":false}],"skipped":0}
            """));
        var store = new MemoryTokenStore();
        store.Save(new AccountTokens { AccessToken = "rva_1", RefreshToken = "rvr_1", AccessExpiresAt = _now.AddHours(1), Username = "p" });
        var account = new AccountClient(new HttpClient(http), "https://api.example.com", store, now: () => _now);

        var s = Make();
        var (outcome, answer) = await SonglistSync.SendAsync(account, s.Pending(), CancellationToken.None);
        Assert.Equal(SyncOutcome.Ok, outcome);
        Assert.Equal("/me/songlists/sync", http.Requests[0].Path);
        Assert.Equal("rva_1", http.Requests[0].Bearer);
        s.Apply(s.Pending(), answer!);
        Assert.Equal("Gym", s.Find("abc")!.Name);
        Assert.Equal(7, s.Rev);
    }

    [Fact]
    public async Task Server_errors_are_offline_and_bad_requests_are_refused()
    {
        var store = new MemoryTokenStore();
        store.Save(new AccountTokens { AccessToken = "rva_1", RefreshToken = "rvr_1", AccessExpiresAt = _now.AddHours(1), Username = "p" });
        foreach (var (code, want) in new[] { (HttpStatusCode.InternalServerError, SyncOutcome.Offline), (HttpStatusCode.UnprocessableEntity, SyncOutcome.Refused) })
        {
            var account = new AccountClient(new HttpClient(new FakeHttp(_ => FakeHttp.Error(code, "x"))), "https://api.example.com", store, now: () => _now);
            Assert.Equal(want, (await SonglistSync.SendAsync(account, Make().Pending(), CancellationToken.None)).Outcome);
        }
    }

    /// <summary>The server's rules in miniature: the later change wins, and every write gets the next rev.</summary>
    private sealed class FakeServer
    {
        private long _rev;
        private readonly Dictionary<string, (ListChange Row, long Rev)> _lists = new();
        private readonly Dictionary<(string, string), (ItemChange Row, long Rev)> _items = new();

        public void Sync(Songlists client)
        {
            var sent = client.Pending();
            var answer = Handle(SonglistSync.Decode(SonglistSync.Encode(sent).Replace("\"since\"", "\"rev\"")));
            client.Apply(sent, SonglistSync.Decode(answer));
        }

        private string Handle(SyncBatch b)
        {
            foreach (var l in b.Lists)
            {
                if (!_lists.TryGetValue(l.Id, out var have) || l.UpdatedAt > have.Row.UpdatedAt)
                {
                    _lists[l.Id] = (l, ++_rev);
                }
            }

            foreach (var i in b.Items)
            {
                if (!_items.TryGetValue((i.List, i.Key), out var have) || i.UpdatedAt > have.Row.UpdatedAt)
                {
                    _items[(i.List, i.Key)] = (i, ++_rev);
                }
            }

            var outBatch = new SyncBatch(
                _rev,
                _lists.Values.Where(x => x.Rev > b.Rev).Select(x => x.Row).ToList(),
                _items.Values.Where(x => x.Rev > b.Rev).Select(x => x.Row).ToList());
            var json = SonglistSync.Encode(outBatch);
            return json.Replace("\"since\"", "\"rev\"");
        }
    }
}
