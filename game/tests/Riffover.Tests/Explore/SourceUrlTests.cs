using System.Net;
using Riffover.Explore;

namespace Riffover.Tests.Explore;

public class SourceUrlTests
{
    [Theory]
    [InlineData("https://charts.example.com/api/", "https://charts.example.com/api")]
    [InlineData("  https://Charts.Example.com  ", "https://charts.example.com")]
    [InlineData("charts.example.com/source", "https://charts.example.com/source")]
    [InlineData("https://charts.example.com:8443/x", "https://charts.example.com:8443/x")]
    public void Accepts_and_normalizes_public_https(string text, string expected)
    {
        Assert.True(SourceUrl.TryNormalize(text, allowLocal: false, out var url, out var local, out var error), error);
        Assert.Equal(expected, url);
        Assert.False(local);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://charts.example.com")]
    [InlineData("ftp://charts.example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows")]
    [InlineData("https://user:pass@charts.example.com")]
    [InlineData("https://charts.example.com/?q=1")]
    [InlineData("https://charts.example.com/#x")]
    [InlineData("https://charts example.com")]
    [InlineData("https://chärts.example.com")]
    [InlineData("https://localhost/source")]
    [InlineData("https://127.0.0.1")]
    [InlineData("https://10.0.0.5")]
    [InlineData("https://192.168.1.20")]
    [InlineData("https://172.16.0.1")]
    [InlineData("https://169.254.169.254/latest")]
    [InlineData("https://[::1]/")]
    [InlineData("https://[fd00::1]/")]
    [InlineData("https://nas.local/")]
    [InlineData("https://router.home.arpa/")]
    [InlineData("https://sams-pc.tail1234.ts.net")]
    public void Rejects_unsafe_or_private_addresses_unless_local(string text) =>
        Assert.False(SourceUrl.TryNormalize(text, allowLocal: false, out _, out _, out _));

    [Fact]
    public void Too_long_is_rejected() =>
        Assert.False(SourceUrl.TryNormalize("https://example.com/" + new string('a', 600), false, out _, out _, out _));

    [Theory]
    [InlineData("http://localhost:3103/api/explore")]
    [InlineData("http://192.168.1.20:8080")]
    [InlineData("https://nas.local/charts")]
    [InlineData("https://sams-pc.tail1234.ts.net")] // a friend's song server over Tailscale (docs/song-server.md)
    public void Local_sources_are_allowed_when_added_in_settings(string text)
    {
        Assert.True(SourceUrl.TryNormalize(text, allowLocal: true, out _, out var local, out var error), error);
        Assert.True(local);
    }

    [Fact]
    public void Http_to_a_public_host_is_never_allowed() =>
        Assert.False(SourceUrl.TryNormalize("http://charts.example.com", allowLocal: true, out _, out _, out _));

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("1.1.1.1", true)]
    [InlineData("2606:4700::1111", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("100.64.1.1", false)]
    [InlineData("::ffff:192.168.0.1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("224.0.0.1", false)]
    public void Knows_public_addresses(string ip, bool expected) =>
        Assert.Equal(expected, SourceUrl.IsPublicAddress(IPAddress.Parse(ip)));

    [Fact]
    public void Builds_endpoints_with_escaped_queries() =>
        Assert.Equal("https://x.example/api/songs?q=AC%2FDC%20%26%20more&limit=25",
            SourceUrl.Endpoint("https://x.example/api", "songs", ("q", "AC/DC & more"), ("delivers", null), ("limit", "25")));

    [Theory]
    [InlineData("https://cdn.example.com/file", false, true)]
    [InlineData("http://cdn.example.com/file", false, false)]
    [InlineData("https://localhost/file", false, false)]
    [InlineData("http://localhost:3103/file", true, true)]
    public void Request_targets(string url, bool local, bool ok) => Assert.Equal(ok, SourceUrl.TryNormalizeTarget(url, local));
}
