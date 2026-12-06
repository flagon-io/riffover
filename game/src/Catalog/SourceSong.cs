using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Riffover.Platform;

namespace Riffover.Catalog;

/// <summary>A file of a <see cref="SourceSong"/>: role ("chart", "song", "guitar", "cover"…), format, signed URL, size and SHA-256.</summary>
public sealed record SourceFile
{
    [JsonPropertyName("role")] public string Role { get; init; } = "";
    [JsonPropertyName("format")] public string Format { get; init; } = "";
    [JsonPropertyName("url")] public string Url { get; init; } = "";
    [JsonPropertyName("size")] public long Size { get; init; }
    [JsonPropertyName("sha256")] public string Sha256 { get; init; } = "";
}

/// <summary>The license of what's delivered: an SPDX id, where to read it, and the credit line to keep with it.</summary>
public sealed record SourceLicense
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("name")] public string? Name { get; init; }
    [JsonPropertyName("url")] public string Url { get; init; } = "";
    [JsonPropertyName("credit")] public string Credit { get; init; } = "";
}

/// <summary>Players' votes on a listing (thumbs up and down), for sources that count them.</summary>
public sealed record SourceRating
{
    [JsonPropertyName("up")] public int Up { get; init; }
    [JsonPropertyName("down")] public int Down { get; init; }
}

/// <summary>
/// A song as a source describes it: the "Song" object of the source protocol (docs/search-protocol.md).
/// Riffover's own website is the first source: GET /explore/&lt;id&gt;/entry answers with an approved
/// community upload in this shape, its files carrying short-lived signed download URLs. This is the one
/// parser for it; <see cref="Parse"/> turns it into a <see cref="CatalogSong"/> the download code installs
/// like any catalog song, after checking everything as untrusted input.
/// </summary>
public sealed record SourceSong
{
    /// <summary>The website the game asks for community songs.</summary>
    public const string DefaultSite = "https://www.riffover.com";

    // Limits on what the game agrees to download (the website's upload limits: charts up to 2 MB, audio 40 MB).
    public const long MaxChartBytes = 2 * 1024 * 1024;
    public const long MaxAudioBytes = 50 * 1024 * 1024;
    public const long MaxImageBytes = 5 * 1024 * 1024;
    public const long MaxTextBytes = 256 * 1024;

    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("title")] public string Title { get; init; } = "";
    [JsonPropertyName("artist")] public string Artist { get; init; } = "";
    [JsonPropertyName("durationSec")] public double DurationSec { get; init; }
    [JsonPropertyName("recording")] public string? Recording { get; init; }
    [JsonPropertyName("charter")] public string? Charter { get; init; }
    [JsonPropertyName("chartOrigin")] public string? ChartOrigin { get; init; }
    [JsonPropertyName("license")] public SourceLicense License { get; init; } = new();
    [JsonPropertyName("files")] public List<SourceFile> Files { get; init; } = new();
    [JsonPropertyName("album")] public string? Album { get; init; }

    /// <summary>Charted parts → difficulties → note counts (0 when the source doesn't know the count).</summary>
    [JsonPropertyName("parts")] public Dictionary<string, Dictionary<string, int>>? Parts { get; init; }

    [JsonPropertyName("cover")] public string? Cover { get; init; }
    [JsonPropertyName("updatedAt")] public string? UpdatedAt { get; init; }

    /// <summary>Players' votes on this listing, when the source counts them (Riffover's own does).</summary>
    [JsonPropertyName("rating")] public SourceRating? Rating { get; init; }

    /// <summary>The chart's version, when the source numbers them (charts published from STUDIO do): it goes up with each update.</summary>
    [JsonPropertyName("version")] public int? Version { get; init; }

    private static readonly Regex SafeId = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.CultureInvariant);

    /// <summary>Where the entry for a community upload lives.</summary>
    public static string CommunityUrl(string site, string submissionId) => $"{site.TrimEnd('/')}/explore/{submissionId}/entry";

    /// <summary>The file name a role and format are stored under ("chart.mid", "song.ogg"), or null for one the game can't use.</summary>
    public static string? LocalName(string role, string format)
    {
        var ext = (role, format.ToLowerInvariant()) switch
        {
            ("chart", "mid") => "mid",
            ("song" or "guitar", "ogg") => "ogg",
            ("cover", "png") => "png",
            ("cover", "jpg" or "jpeg") => "jpg",
            ("license" or "readme", "txt") => "txt",
            _ => null,
        };
        return ext == null ? null : $"{role}.{ext}";
    }

    private static long LimitFor(string role) => role switch
    {
        "chart" => MaxChartBytes,
        "song" or "guitar" => MaxAudioBytes,
        "cover" => MaxImageBytes,
        _ => MaxTextBytes,
    };

    /// <summary>
    /// Parse a community song for the link and check it. Throws <see cref="InvalidDataException"/> when it
    /// isn't one the game can safely install: another id, a file of a kind or size the game won't take,
    /// missing hashes, no chart or no audio (chart-only songs need a music app and aren't opened from
    /// links yet), or a download URL that isn't https (plain http only to this PC, when
    /// <paramref name="allowLoopbackHttp"/>, for testing against a local copy of the website).
    /// </summary>
    public static CatalogSong Parse(string json, DeepLink link, bool allowLoopbackHttp = false)
    {
        if (link.Kind != DeepLinkKind.Community)
        {
            throw new InvalidDataException("not a community link");
        }

        SourceSong? s;
        try
        {
            s = JsonSerializer.Deserialize<SourceSong>(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"the song's details aren't valid JSON: {ex.Message}");
        }

        if (s == null || !SafeId.IsMatch(s.Id) || !s.Id.Equals(link.Id, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("the website sent details for a different song");
        }

        if (s.Title.Trim().Length == 0 || !(s.DurationSec > 0) || s.DurationSec > 60 * 60)
        {
            throw new InvalidDataException("the song's details are incomplete");
        }

        var files = new Dictionary<string, CatalogFile>();
        foreach (var f in s.Files)
        {
            var name = LocalName(f.Role, f.Format);
            if (name == null)
            {
                continue; // a kind of file this build doesn't use (another stem, a .chart): skipped, not downloaded
            }

            if (files.ContainsKey(f.Role))
            {
                throw new InvalidDataException($"the song lists two {f.Role} files");
            }

            if (f.Size <= 0 || f.Size > LimitFor(f.Role))
            {
                throw new InvalidDataException($"its {f.Role} file is too large");
            }

            if (!IsAllowedUrl(f.Url, allowLoopbackHttp))
            {
                throw new InvalidDataException("a file's download link isn't secure");
            }

            files[f.Role] = new CatalogFile { Path = $"community/{link.Id}/{name}", Size = f.Size, Sha256 = f.Sha256, Url = f.Url };
        }

        if (!files.ContainsKey(CatalogSong.ChartFile))
        {
            throw new InvalidDataException("it has no chart the game can read");
        }

        if (!files.ContainsKey(CatalogSong.SongFile))
        {
            throw new InvalidDataException("it's a chart without audio, which can't be opened from a link yet");
        }

        var song = new CatalogSong
        {
            Id = link.CatalogId,
            Title = s.Title.Trim(),
            Artist = s.Artist.Trim(),
            DurationSec = s.DurationSec,
            License = new CatalogLicense { Id = s.License.Id, Name = s.License.Name is { Length: > 0 } n ? n : s.License.Id, Url = s.License.Url },
            Credit = s.License.Credit,
            Source = s.Recording ?? "",
            ChartBy = s.Charter is { Length: > 0 } c ? c.Trim() : null,
            Files = files,
        };

        // The same checks as a catalog entry: safe id and names, sizes, 64-hex hashes.
        if (!CatalogIndex.IsValid(song))
        {
            throw new InvalidDataException("the song's files are incomplete");
        }

        return song;
    }

    public static bool IsAllowedUrl(string? url, bool allowLoopbackHttp)
    {
        if (url == null || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.UserInfo.Length > 0)
        {
            return false;
        }

        return u.Scheme == Uri.UriSchemeHttps || (allowLoopbackHttp && u.Scheme == Uri.UriSchemeHttp && u.IsLoopback);
    }

    /// <summary>True when two songs list the same files (a refreshed entry must match the one the player agreed to).</summary>
    public static bool SameFiles(CatalogSong a, CatalogSong b) =>
        a.Files.Count == b.Files.Count && a.Files.All(kv =>
            b.Files.TryGetValue(kv.Key, out var o) && o.Path == kv.Value.Path && o.Size == kv.Value.Size &&
            o.Sha256.Equals(kv.Value.Sha256, StringComparison.OrdinalIgnoreCase));
}
