using Riffover.Discover;
using static Riffover.Tests.Discover.ProtocolFixtures;

namespace Riffover.Tests.Discover;

public class DiscoverMergeTests
{
    private static Offer O(string source, string id, string title, string artist, double sec, bool official = false) =>
        new($"https://{source}.example", source, official, SourceProtocol.ParsePage(Page(Song(id, title, artist, sec)), false).Items[0]);

    [Fact]
    public void The_same_song_from_several_sources_appears_once_with_a_choice()
    {
        var official = new[] { O("riffover", "1", "Come Together", "The Beatles", 259.9, official: true), O("riffover", "2", "Other", "Band", 100, true) };
        var other = new[] { O("other", "x", "Come Together (2009 Remaster)", "the beatles", 261.0), O("other", "y", "Third", "Band", 50) };
        var merged = DiscoverMerge.Merge(new[] { other, official });
        Assert.Equal(3, merged.Count);
        var together = merged.Single(m => m.Offers.Count == 2);
        Assert.True(together.First.Official); // Riffover's own offer first
        Assert.Equal(new[] { "riffover", "other" }, together.Offers.Select(o => o.SourceName));
    }

    [Fact]
    public void Different_recordings_stay_apart()
    {
        var merged = DiscoverMerge.Merge(new[]
        {
            new[] { O("a", "1", "Layla", "Derek", 420) },
            new[] { O("b", "2", "Layla", "Derek", 425), O("b", "3", "Layla - Live", "Derek", 420) },
        });
        Assert.Equal(3, merged.Count);
    }

    [Fact]
    public void Unknown_lengths_merge_with_known_ones()
    {
        var merged = DiscoverMerge.Merge(new[] { new[] { O("a", "1", "Song", "Band", 0) }, new[] { O("b", "2", "Song", "Band", 200) } });
        Assert.Single(merged);
    }

    [Fact]
    public void Results_interleave_by_rank_across_sources()
    {
        var merged = DiscoverMerge.Merge(new[]
        {
            new[] { O("a", "1", "A1", "x", 10), O("a", "2", "A2", "x", 10), O("a", "3", "A3", "x", 10) },
            new[] { O("b", "1", "B1", "x", 10) },
        });
        Assert.Equal(new[] { "A1", "B1", "A2", "A3" }, merged.Select(m => m.First.Result.Title));
    }
}
