using System.Text.Json;
using Riffover.Charts;

namespace Riffover.Tests;

/// <summary>
/// tools/fixtures/track-keys.json is shared with the website's search API (web/lib/discover/track-keys.ts):
/// /match finds charts for what's playing by the same keys, so both sides must agree on every case.
/// </summary>
public class TrackKeysFixtureTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "track-keys.json")));
        foreach (var c in doc.RootElement.GetProperty("keys").EnumerateArray())
        {
            yield return new object[] { c.GetProperty("artist").GetString()!, c.GetProperty("title").GetString()!, c.GetProperty("durationSec").GetDouble(), c.GetProperty("key").GetString()! };
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Game_and_website_agree(string artist, string title, double durationSec, string key) =>
        Assert.Equal(key, TrackKeys.Make(artist, title, durationSec));
}
