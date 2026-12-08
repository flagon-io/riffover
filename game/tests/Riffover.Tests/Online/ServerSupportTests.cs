using System;
using System.Net;
using System.Net.Http;
using Riffover.Online;
using Riffover.Update;

namespace Riffover.Tests.Online;

/// <summary>riffover.com telling an old build which build to get to (Deprecation, Sunset, Riffover-Minimum-Build, Link).</summary>
public class ServerSupportTests
{
    private static HttpResponseMessage Response(params (string Name, string Value)[] headers)
    {
        var res = new HttpResponseMessage(HttpStatusCode.OK);
        foreach (var (name, value) in headers)
        {
            res.Headers.TryAddWithoutValidation(name, value);
        }

        return res;
    }

    [Fact]
    public void ReadsAllFourHeaders()
    {
        var notice = ServerSupport.Read(Response(
            ("Deprecation", "@1767225600"),
            ("Sunset", "Sun, 01 Mar 2026 00:00:00 GMT"),
            ("Riffover-Minimum-Build", "14"),
            ("Link", "<https://www.riffover.com/download>; rel=\"successor-version\", <https://www.riffover.com/docs/api#old-game-builds>; rel=\"deprecation\"; type=\"text/html\"")));

        Assert.NotNull(notice);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1767225600), notice!.DeprecatedAt);
        Assert.Equal(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), notice.Sunset);
        Assert.Equal(14, notice.MinimumBuild);
        Assert.Equal("https://www.riffover.com/download", notice.Successor);
        Assert.False(notice.PastSunset(new DateTimeOffset(2026, 2, 28, 0, 0, 0, TimeSpan.Zero)));
        Assert.True(notice.PastSunset(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void NoHeadersNoNotice() => Assert.Null(ServerSupport.Read(Response(("Link", "<https://x>; rel=\"next\""))));

    [Fact]
    public void GarbageIsIgnored()
    {
        Assert.Null(ServerSupport.Read(Response(("Deprecation", "soon"), ("Sunset", "never"), ("Riffover-Minimum-Build", "-3"))));
    }

    [Theory]
    [InlineData("@0", 0L)]
    [InlineData(" @1767225600 ", 1767225600L)]
    [InlineData("Thu, 01 Jan 2026 00:00:00 GMT", 1767225600L)]
    public void ParsesDeprecation(string value, long secs) =>
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(secs), ServerSupport.ParseDeprecation(value));

    [Theory]
    [InlineData("<https://a/download>; rel=\"successor-version\"", "https://a/download")]
    [InlineData("<https://a/docs>; rel=\"deprecation\", <https://a/dl>; rel=successor-version", "https://a/dl")]
    [InlineData("<https://a/dl>; type=\"text/html\"; rel=\"latest-version successor-version\"", "https://a/dl")]
    [InlineData("<https://a/docs>; rel=\"deprecation\"", "")]
    [InlineData("", "")]
    public void FindsTheSuccessor(string link, string expected) => Assert.Equal(expected, ServerSupport.Successor(link));

    [Fact]
    public void ObserveKeepsTheLatestAndRaisesOnChange()
    {
        ServerSupport.Reset();
        var raised = 0;
        void OnChanged(SupportNotice _) => raised++;
        ServerSupport.Changed += OnChanged;
        try
        {
            ServerSupport.Observe(Response(("Riffover-Minimum-Build", "14")));
            ServerSupport.Observe(Response(("Riffover-Minimum-Build", "14")));
            ServerSupport.Observe(Response()); // a response without a notice doesn't clear one
            Assert.Equal(14, ServerSupport.Notice?.MinimumBuild);
            Assert.Equal(1, raised);

            ServerSupport.Observe(Response(("Riffover-Minimum-Build", "15")));
            Assert.Equal(15, ServerSupport.Notice?.MinimumBuild);
            Assert.Equal(2, raised);
        }
        finally
        {
            ServerSupport.Changed -= OnChanged;
            ServerSupport.Reset();
        }
    }

    [Theory]
    [InlineData("CN=\"Flagon, Inc.\", O=\"Flagon, Inc.\", L=Austin, S=Texas, C=US", true)]
    [InlineData("CN=Flagon, Inc., O=Flagon", false)]
    [InlineData("O=\"Flagon, Inc.\", C=US", true)]
    [InlineData("CN=\"Flagon, Inc. Evil\", O=Evil", false)]
    [InlineData("CN=\"flagon, inc.\"", false)]
    [InlineData("OU=\"Flagon, Inc.\", O=Other", false)]
    public void SignerMatchesExactly(string subject, bool expected) =>
        Assert.Equal(expected, InstallerSignature.SignedBy(subject, "Flagon, Inc."));

    [Fact]
    public void NoSignerNeverMatches() => Assert.False(InstallerSignature.SignedBy("CN=\"\"", ""));
}
