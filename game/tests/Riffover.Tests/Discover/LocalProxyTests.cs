using System.Net;
using Riffover.Discover;

namespace Riffover.Tests.Discover;

/// <summary>Settings → DISCOVER SOURCES → LOCAL PROXY lets only the system proxy itself be a local address.</summary>
public class LocalProxyTests
{
    private static readonly Uri Source = new("https://songs.example.com/api/discover");

    [Fact]
    public void The_proxy_the_request_goes_through_is_recognized()
    {
        var proxy = new WebProxy("http://127.0.0.1:8899");
        Assert.True(SourceClient.IsProxyFor(proxy, Source, "127.0.0.1", 8899));
    }

    [Fact]
    public void Any_other_local_address_is_not_the_proxy()
    {
        var proxy = new WebProxy("http://127.0.0.1:8899");
        Assert.False(SourceClient.IsProxyFor(proxy, Source, "127.0.0.1", 80));
        Assert.False(SourceClient.IsProxyFor(proxy, Source, "192.168.1.1", 8899));
    }

    [Fact]
    public void Without_a_proxy_nothing_is_the_proxy()
    {
        Assert.False(SourceClient.IsProxyFor(new WebProxy(), Source, "127.0.0.1", 8899));
        var bypassed = new WebProxy("http://10.0.0.2:3128", BypassOnLocal: false, BypassList: new[] { "songs.example.com" });
        Assert.False(SourceClient.IsProxyFor(bypassed, Source, "10.0.0.2", 3128));
    }

    [Fact]
    public void Off_unless_the_player_turns_it_on()
    {
        using var client = new SourceClient("t");
        Assert.False(client.AllowLocalProxy());
    }
}
