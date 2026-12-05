using System.Text.Json;

namespace Riffover.Tests.Discover;

/// <summary>Source protocol JSON for tests.</summary>
internal static class ProtocolFixtures
{
    public const string Sha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    public static object File(string role, string format, long size = 1000, string? url = null, string sha = Sha) =>
        new { role, format, url = url ?? $"https://cdn.example.com/{role}.{format}", size, sha256 = sha };

    public static object Song(string id, string title = "Song", string artist = "Band", double durationSec = 200, object[]? files = null, string license = "CC-BY-4.0", object? parts = null) => new
    {
        id,
        title,
        artist,
        durationSec,
        charter = "Charter",
        chartOrigin = "authored",
        parts = parts ?? new { guitar = new { easy = 10, expert = 40 } },
        license = new { id = license, name = "CC BY 4.0", url = "https://creativecommons.org/licenses/by/4.0/", credit = $"\"{title}\" by {artist}." },
        files = files ?? new[] { File("chart", "riffover"), File("song", "ogg", 3_000_000) },
    };

    public static string Page(params object[] items) => JsonSerializer.Serialize(new { items, next = (string?)null });

    public static string Manifest(string name = "Example Charts", params string[] caps) => JsonSerializer.Serialize(new
    {
        protocol = "riffover-source/1",
        name,
        description = "Charts",
        homepage = "https://charts.example.com",
        policies = new { terms = "https://charts.example.com/terms", content = "https://charts.example.com/takedown" },
        capabilities = caps.Length > 0 ? caps : new[] { "search", "match", "suggest", "browse" },
        delivers = new[] { "chart", "package" },
    });
}
