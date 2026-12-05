using Riffover.Platform;

namespace Riffover.Tests.Platform;

public class AddSourceLinkTests
{
    [Theory]
    [InlineData("riffover://add-source?url=https%3A%2F%2Fcharts.example.com%2Fapi", "https://charts.example.com/api")]
    [InlineData("riffover://add-source?url=https%3A%2F%2Fcharts.example.com%2Fapi%2F/", "https://charts.example.com/api")]
    [InlineData("RIFFOVER://add-source?url=charts.example.com", "https://charts.example.com")]
    public void Parses_and_normalizes(string text, string url)
    {
        Assert.True(DeepLink.TryParse(text, out var link));
        Assert.Equal(DeepLinkKind.AddSource, link.Kind);
        Assert.Equal(url, link.Id);
    }

    [Theory]
    [InlineData("riffover://add-source?url=http%3A%2F%2Fcharts.example.com")]
    [InlineData("riffover://add-source?url=https%3A%2F%2Flocalhost%3A3103")]
    [InlineData("riffover://add-source?url=http%3A%2F%2F127.0.0.1")]
    [InlineData("riffover://add-source?url=https%3A%2F%2F192.168.1.5")]
    [InlineData("riffover://add-source?url=https%3A%2F%2Fa.example&other=1")]
    [InlineData("riffover://add-source?url=https%3A%2F%2Fa.example%3Fq%3D1")]
    [InlineData("riffover://add-source?url=https%3A%2F%2Fuser%3Apw%40a.example")]
    [InlineData("riffover://add-source?url=javascript%3Aalert(1)")]
    [InlineData("riffover://add-source?url=")]
    [InlineData("riffover://add-source?src=https%3A%2F%2Fa.example")]
    [InlineData("riffover://add-source/https%3A%2F%2Fa.example")]
    [InlineData("riffover://add-source?url=https%3A%2F%2Fa.example#frag")]
    [InlineData("riffover://add-source?url=https%3A%2F%2Fch%C3%A4rts.example")]
    public void Rejects_anything_else(string text) => Assert.False(DeepLink.TryParse(text, out _));

    [Fact]
    public void Round_trips_through_the_single_instance_pipe()
    {
        Assert.True(DeepLink.TryParse("riffover://add-source?url=https%3A%2F%2Fcharts.example.com%2Fsrc", out var link));
        Assert.True(DeepLink.TryParse(link.ToString(), out var again));
        Assert.Equal(link, again);
    }

    [Fact]
    public void Song_links_stay_short() =>
        Assert.False(DeepLink.TryParse("riffover://song/" + new string('a', 200), out _));
}
