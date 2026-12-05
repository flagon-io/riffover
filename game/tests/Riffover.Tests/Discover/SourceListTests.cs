using Riffover.Discover;

namespace Riffover.Tests.Discover;

public class SourceListTests
{
    [Fact]
    public void Riffover_is_preinstalled() => Assert.Collection(SourceList.Defaults(), s =>
    {
        Assert.Equal(SourceList.OfficialUrl, s.Url);
        Assert.True(s.Official && s.Enabled);
    });

    [Fact]
    public void Sanitize_restores_the_official_source_and_drops_bad_entries()
    {
        var saved = new List<SourceConfig>
        {
            new() { Url = "https://charts.example.com/api", Name = "Example" },
            new() { Url = "http://evil.example.com", Name = "Plain http" },
            new() { Url = "https://192.168.1.2", Name = "Sneaky local" },
            new() { Url = "http://localhost:3103/api/discover", Name = "Dev", Local = true },
            new() { Url = "https://charts.example.com/api/", Name = "Duplicate" },
            null!,
        };
        var list = SourceList.Sanitize(saved);
        Assert.Equal(new[] { SourceList.OfficialUrl, "https://charts.example.com/api", "http://localhost:3103/api/discover" }, list.Select(s => s.Url));
        Assert.True(list[2].Local);
    }

    [Fact]
    public void The_official_source_can_be_disabled_but_not_removed()
    {
        var list = SourceList.Sanitize(new[] { new SourceConfig { Url = SourceList.OfficialUrl, Enabled = false } });
        Assert.False(list[0].Enabled);
        Assert.False(SourceList.Remove(list, SourceList.OfficialUrl));
        Assert.Single(list);
    }

    [Fact]
    public void Adds_and_removes_others()
    {
        var list = SourceList.Defaults();
        Assert.True(SourceList.TryAdd(list, "https://a.example", "A", false, out _));
        Assert.False(SourceList.TryAdd(list, "https://a.example", "A again", false, out var error));
        Assert.Contains("already", error);
        Assert.True(SourceList.Remove(list, "https://a.example"));
        Assert.Single(list);
    }

    [Fact]
    public void Caps_the_number_of_sources()
    {
        var list = SourceList.Defaults();
        for (var i = 0; list.Count < SourceList.MaxSources; i++)
        {
            Assert.True(SourceList.TryAdd(list, $"https://s{i}.example", $"S{i}", false, out _));
        }

        Assert.False(SourceList.TryAdd(list, "https://one-more.example", "X", false, out _));
    }
}
