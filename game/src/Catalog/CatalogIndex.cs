using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Riffover.Catalog;

/// <summary>A song's license: short id ("cc-by-sa-3.0"), display name and where to read it.</summary>
public sealed record CatalogLicense
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("url")] public string Url { get; init; } = "";

    /// <summary>
    /// Creative Commons, CC0 or public domain, judged from the license id alone ("cc-by-sa-3.0",
    /// "CC0-1.0", "cc-pdm-1.0", "public-domain"…): files under these are free to download and keep.
    /// </summary>
    [JsonIgnore] public bool FreeToKeep => IsFreeToKeep(Id);

    public static bool IsFreeToKeep(string? id)
    {
        var x = (id ?? "").Trim().ToLowerInvariant();
        return x.StartsWith("cc0", StringComparison.Ordinal) || x.StartsWith("cc-", StringComparison.Ordinal)
            || x is "pd" or "public-domain" or "publicdomain" or "pdm";
    }

    /// <summary>The badge for a free-to-keep license: "Creative Commons: free to download and keep" (or public domain).</summary>
    [JsonIgnore]
    public string KeepBadge => !FreeToKeep ? ""
        : Id.Trim().ToLowerInvariant() is "pd" or "public-domain" or "publicdomain" or "pdm" or "cc-pdm-1.0" ? "Public domain: free to download and keep"
        : "Creative Commons: free to download and keep";
}

/// <summary>One file of a catalog song: its path relative to the catalog's base, size and SHA-256.</summary>
public sealed record CatalogFile
{
    [JsonPropertyName("path")] public string Path { get; init; } = "";
    [JsonPropertyName("size")] public long Size { get; init; }
    [JsonPropertyName("sha256")] public string Sha256 { get; init; } = "";

    /// <summary>
    /// Where to download it from, when it isn't under the catalog's base: community songs opened from a
    /// riffover:// link list short-lived signed URLs here (see <see cref="SourceSong"/>). Never saved
    /// with an installed song.
    /// </summary>
    [JsonPropertyName("url")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Url { get; init; }
}

/// <summary>
/// Where a catalog song's chart came from: "authored" (hand-made, the default when absent) or
/// "generated" by Riffover's charter, with the charter's id and version.
/// Read leniently: a bare string is taken as the origin, and anything else unexpected as absent,
/// so a catalog from a newer publisher never fails to parse over it.
/// </summary>
[JsonConverter(typeof(CatalogChartInfoConverter))]
public sealed record CatalogChartInfo
{
    public const string Generated = "generated";

    [JsonPropertyName("origin")] public string Origin { get; init; } = "authored";
    [JsonPropertyName("generator")] public string Generator { get; init; } = "";
    [JsonPropertyName("version")] public string Version { get; init; } = "";
}

/// <summary>Reads <see cref="CatalogChartInfo"/> from an object or a string; other shapes read as null.</summary>
public sealed class CatalogChartInfoConverter : JsonConverter<CatalogChartInfo>
{
    public override CatalogChartInfo? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return new CatalogChartInfo { Origin = reader.GetString() ?? "authored" };
            case JsonTokenType.StartObject:
                using (var doc = JsonDocument.ParseValue(ref reader))
                {
                    string Text(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                    var origin = Text("origin");
                    return new CatalogChartInfo { Origin = origin.Length > 0 ? origin : "authored", Generator = Text("generator"), Version = Text("version") };
                }

            default:
                reader.Skip();
                return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, CatalogChartInfo value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("origin", value.Origin);
        if (value.Generator.Length > 0)
        {
            writer.WriteString("generator", value.Generator);
        }

        if (value.Version.Length > 0)
        {
            writer.WriteString("version", value.Version);
        }

        writer.WriteEndObject();
    }
}

/// <summary>
/// A freely licensed song in the catalog: what it is, its license and credit line, and its files
/// ("song" backing track, "guitar" stem, "chart" notes.mid, and license/readme/cover extras).
/// </summary>
public sealed record CatalogSong
{
    public const string SongFile = "song";
    public const string GuitarFile = "guitar";
    public const string ChartFile = "chart";

    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("title")] public string Title { get; init; } = "";
    [JsonPropertyName("artist")] public string Artist { get; init; } = "";
    [JsonPropertyName("durationSec")] public double DurationSec { get; init; }
    [JsonPropertyName("license")] public CatalogLicense License { get; init; } = new();
    [JsonPropertyName("credit")] public string Credit { get; init; } = "";
    [JsonPropertyName("source")] public string Source { get; init; } = "";
    [JsonPropertyName("files")] public Dictionary<string, CatalogFile> Files { get; init; } = new();

    /// <summary>Where the chart came from; absent in older catalogs, meaning hand-made.</summary>
    [JsonPropertyName("chart")] public CatalogChartInfo? Chart { get; init; }

    /// <summary>The chart was made by Riffover's charter, not by hand.</summary>
    [JsonIgnore] public bool ChartIsGenerated => string.Equals(Chart?.Origin, CatalogChartInfo.Generated, StringComparison.OrdinalIgnoreCase);

    /// <summary>Who made the chart, when the listing says (community uploads do).</summary>
    [JsonPropertyName("chartAuthor")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ChartBy { get; init; }

    /// <summary>Total download size of every file.</summary>
    [JsonIgnore] public long TotalSize => Files.Values.Sum(f => f.Size);

    /// <summary>Name of a file on disk once installed: the last part of its path ("song.ogg").</summary>
    public static string LocalName(CatalogFile file) => file.Path[(file.Path.LastIndexOf('/') + 1)..];

    /// <summary>Who made the chart, for its provenance: Riffover's charter, or the pack it came from.</summary>
    [JsonIgnore]
    public string ChartAuthor => ChartIsGenerated ? "Riffover charter"
        : ChartBy is { Length: > 0 } by ? by
        : Source.Contains("Frets on Fire", StringComparison.OrdinalIgnoreCase) ? "Frets on Fire pack" : Artist;
}

/// <summary>
/// catalog.json: the listing of freely licensed songs the game can download (see
/// tools/catalog/README.md). Parsing checks every entry, so a song with an unsafe id or path, or
/// without the files a song needs, is dropped instead of being offered.
/// </summary>
public sealed record CatalogIndex
{
    public const int SupportedVersion = 1;

    [JsonPropertyName("version")] public int Version { get; init; }
    [JsonPropertyName("updated")] public string Updated { get; init; } = "";
    [JsonPropertyName("base")] public string Base { get; init; } = "";
    [JsonPropertyName("songs")] public List<CatalogSong> Songs { get; init; } = new();

    private static readonly Regex SafeId = new("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant);
    private static readonly Regex SafeName = new("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant);
    private static readonly Regex Hex64 = new("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);

    /// <summary>The URL a file downloads from: the catalog's base plus the file's path.</summary>
    public string UrlOf(CatalogFile file) => file.Url is { Length: > 0 } url ? url : Base.TrimEnd('/') + "/" + file.Path.TrimStart('/');

    /// <summary>Parse catalog.json. Throws <see cref="InvalidDataException"/> when it isn't a catalog this build can read.</summary>
    public static CatalogIndex Parse(string json)
    {
        CatalogIndex? index;
        try
        {
            index = JsonSerializer.Deserialize<CatalogIndex>(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"catalog isn't valid JSON: {ex.Message}");
        }

        if (index == null)
        {
            throw new InvalidDataException("catalog is empty");
        }

        if (index.Version != SupportedVersion)
        {
            throw new InvalidDataException($"catalog version {index.Version} isn't supported (this build reads {SupportedVersion})");
        }

        if (!Uri.TryCreate(index.Base, UriKind.Absolute, out var b) || b.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidDataException("catalog base must be an https URL");
        }

        var seen = new HashSet<string>();
        // Catalog files always come from the catalog's own base, never from a URL of their own.
        var songs = index.Songs.Where(s => IsValid(s) && seen.Add(s.Id)).Select(WithoutUrls).ToList();
        return index with { Songs = songs };
    }

    /// <summary>The song with every file's download URL dropped: what an installed song keeps.</summary>
    public static CatalogSong WithoutUrls(CatalogSong s) =>
        s.Files.Values.Any(f => f.Url != null) ? s with { Files = s.Files.ToDictionary(kv => kv.Key, kv => kv.Value with { Url = null }) } : s;

    /// <summary>A song the game can safely install: safe id and file names, the three files it needs, sizes and hashes present.</summary>
    public static bool IsValid(CatalogSong s)
    {
        if (!SafeId.IsMatch(s.Id) || s.Title.Trim().Length == 0 || s.Files.Count == 0)
        {
            return false;
        }

        if (!s.Files.ContainsKey(CatalogSong.SongFile) || !s.Files.ContainsKey(CatalogSong.ChartFile))
        {
            return false;
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in s.Files.Values)
        {
            if (f.Path.Contains("..", StringComparison.Ordinal) || f.Path.Contains('\\') || f.Size <= 0 || !Hex64.IsMatch(f.Sha256))
            {
                return false;
            }

            var name = CatalogSong.LocalName(f);
            if (!SafeName.IsMatch(name) || name.Equals(SongInstall.ManifestName, StringComparison.OrdinalIgnoreCase) || !names.Add(name))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>Checks downloaded files against the size and SHA-256 the catalog lists.</summary>
public static class FileCheck
{
    public static string Sha256Hex(Stream stream) => Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();

    /// <summary>True when the file exists with exactly the expected size and hash (hash compared case-insensitively).</summary>
    public static bool Matches(string path, long size, string sha256)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length != size)
        {
            return false;
        }

        using var s = File.OpenRead(path);
        return Sha256Hex(s).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// An installed song's folder (user://songs/&lt;id&gt;/): its files plus installed.json, the catalog
/// entry written last, so a folder without it is a download that didn't finish.
/// </summary>
public static class SongInstall
{
    public const string ManifestName = "installed.json";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static string ManifestPath(string dir) => Path.Combine(dir, ManifestName);

    public static void WriteManifest(string dir, CatalogSong song) =>
        File.WriteAllText(ManifestPath(dir), JsonSerializer.Serialize(CatalogIndex.WithoutUrls(song), Indented));

    /// <summary>The installed song in a folder, or null when it isn't a complete install.</summary>
    public static CatalogSong? ReadManifest(string dir)
    {
        try
        {
            var path = ManifestPath(dir);
            if (!File.Exists(path))
            {
                return null;
            }

            var song = JsonSerializer.Deserialize<CatalogSong>(File.ReadAllText(path));
            if (song == null || !CatalogIndex.IsValid(song))
            {
                return null;
            }

            return song.Files.Values.All(f => File.Exists(Path.Combine(dir, CatalogSong.LocalName(f)))) ? song : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>"11.6 MB", "820 KB".</summary>
    public static string FormatSize(long bytes) => bytes >= 1_000_000 ? $"{bytes / 1_000_000.0:0.0} MB" : $"{Math.Max(1, bytes / 1000)} KB";
}
