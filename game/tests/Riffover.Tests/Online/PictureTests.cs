using Riffover.Online;
using Riffover.Online.Rooms;

namespace Riffover.Tests.Online;

/// <summary>Players' riffover.com pictures in rooms: only an id travels, and the game builds the address itself.</summary>
public class PictureTests
{
    private const string Id = "0123456789abcdef0123456789abcdef";

    [Theory]
    [InlineData("https://www.riffover.com/avatars/" + Id + "/512", Id)]
    [InlineData("http://localhost:3100/avatars/" + Id + "/512", Id)]
    [InlineData("https://www.riffover.com/avatars/" + Id, Id)]
    [InlineData("https://gravatar.com/avatar/abc", "")]
    [InlineData("https://www.riffover.com/avatars/0123456789ABCDEF0123456789ABCDEF/512", "")]
    [InlineData(null, "")]
    public void The_id_comes_from_the_api_address(string? url, string id) => Assert.Equal(id, AccountClient.PictureIdOf(url));

    [Theory]
    [InlineData("https://api.riffover.com", "https://www.riffover.com")]
    [InlineData("http://localhost:3100/api", "http://localhost:3100")]
    [InlineData("https://riffover.com/api/", "https://riffover.com")]
    public void Pictures_come_from_the_website_beside_the_api(string api, string site)
    {
        var account = new AccountClient(new System.Net.Http.HttpClient(), api, new MemoryTokenStore());
        Assert.Equal(site, account.SiteBase);
        Assert.Equal($"{site}/avatars/{Id}/128", account.PictureUrl(Id, 128));
    }

    [Theory]
    [InlineData(Id, Id)]
    [InlineData("https://evil.example/x.png", "")]
    [InlineData("../../etc/passwd", "")]
    [InlineData("", "")]
    public void A_room_only_takes_an_id(string sent, string kept) => Assert.Equal(kept, RoomDoing.PictureId(sent));
}
