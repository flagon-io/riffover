using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Riffover.Catalog;

namespace Riffover.Explore;

/// <summary>What a result delivers (docs/search-protocol.md).</summary>
public enum ResultKind
{
    /// <summary>Notes only: plays along with the player's music app.</summary>
    ChartOnly,

    /// <summary>A chart and its audio as separate files: plays right in Riffover.</summary>
    FullSong,

    /// <summary>One .sng or .zip with a whole community song folder inside.</summary>
    Package,
}

/// <summary>A source's manifest (GET {base}/), checked.</summary>
public sealed record SourceManifest(string Name, string Description, string Homepage, string Terms, string ContentPolicy, IReadOnlyList<string> Capabilities, IReadOnlyList<string> Delivers)
{
    public bool Can(string capability) => Capabilities.Contains(capability, StringComparer.OrdinalIgnoreCase);
}

/// <summary>A Song from a source, checked: everything the game shows or downloads comes from here.</summary>
public sealed record SourceResult(SourceSong Song, ResultKind Kind, IReadOnlyList<SourceFile> Files)
{
    public string Id => Song.Id;
    public string Title => Song.Title;
    public string Artist => Song.Artist;
    public double DurationSec => Song.DurationSec;
    public long TotalSize => Files.Sum(f => f.Size);
    public bool FreeToKeep => CatalogLicense.IsFreeToKeep(Song.License.Id);
    public SourceFile? File(string role) => Files.FirstOrDefault(f => f.Role == role);

    /// <summary>"GUITAR", "DRUMS"… in the protocol's order.</summary>
    public IEnumerable<string> PartNames => (Song.Parts ?? new()).Keys.OrderBy(k => Array.IndexOf(SourceProtocol.Parts, k));
}

/// <summary>A browse row from one source.</summary>
public sealed record SourceRow(string Id, string Title, IReadOnlyList<SourceResult> Items);

/// <summary>A page of results from one source, and what it skipped as invalid.</summary>
public sealed record SourcePage(IReadOnlyList<SourceResult> Items, string? Next, int Skipped);

/// <summary>
/// Parsing a source's answers (docs/search-protocol.md). A source is untrusted input: every response is size-
/// limited before it's read (<see cref="SourceClient"/>), and here every Song is checked on its own; one
/// that breaks a rule is skipped, never the whole page. Rules:
///  - ids [A-Za-z0-9_-], at most 64; a title; a length from 0 (unknown) to an hour;
///  - files: known roles and formats only (others are ignored), https URLs (http only from a source the
///    player added as local), a size within the protocol's limit for the role, a 64-hex sha256, one file
///    per role, and a chart or a package;
///  - at most 25 results a page and 12 browse rows.
/// </summary>
public static class SourceProtocol
{
    public const string ProtocolPrefix = "riffover-source/1";
    public const int MaxNameLength = 40;
    public const int MaxResults = 25;
    public const int MaxRows = 12;
    public const int MaxSuggestions = 10;
    public const int MaxFiles = 16;

    // Size limits from the protocol's "What Riffover guarantees players".
    public const long MaxChartBytes = 2 * 1024 * 1024;
    public const long MaxAudioBytes = 50 * 1024 * 1024;
    public const long MaxImageBytes = 5 * 1024 * 1024;
    public const long MaxPackageBytes = 200 * 1024 * 1024;
    public const long MaxTextBytes = 256 * 1024;

    // Response size limits, enforced while reading (SourceClient).
    public const int MaxManifestBytes = 64 * 1024;
    public const int MaxSuggestBytes = 32 * 1024;
    public const int MaxPageBytes = 1024 * 1024;
    public const int MaxBrowseBytes = 2 * 1024 * 1024;

    public static readonly string[] Parts = { "guitar", "bass", "rhythm", "drums", "vocals", "keys" };

    /// <summary>The standard difficulty ids, in order. Results may carry others (expert_plus, or ids this build doesn't know): see <see cref="IsDifficultyId"/>.</summary>
    public static readonly string[] Difficulties = { "easy", "medium", "hard", "expert" };

    /// <summary>Difficulty ids are open-ended: any short snake_case id is kept, so expert_plus and ids a later protocol adds survive parsing.</summary>
    public static bool IsDifficultyId(string id) =>
        id.Length is > 0 and <= 32 && id.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_');

    private static readonly string[] AudioRoles = { "song", "guitar", "bass", "drums", "vocals", "keys", "rhythm" };
    private static readonly Regex SafeId = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.CultureInvariant);
    private static readonly Regex Hex64 = new("^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);

    public static bool IsAudioRole(string role) => AudioRoles.Contains(role);

    /// <summary>The size limit for a file role, or 0 for a role the game doesn't know (ignored).</summary>
    public static long LimitFor(string role) => role switch
    {
        "chart" => MaxChartBytes,
        "package" => MaxPackageBytes,
        "cover" => MaxImageBytes,
        "license" or "readme" or "ini" => MaxTextBytes,
        _ when IsAudioRole(role) => MaxAudioBytes,
        _ => 0,
    };

    /// <summary>Formats the game takes for a role.</summary>
    public static bool KnownFormat(string role, string format) => (role, format.ToLowerInvariant()) switch
    {
        ("chart", "mid" or "chart") => true,
        ("package", "sng" or "zip") => true,
        ("cover", "png" or "jpg" or "jpeg") => true,
        ("license" or "readme", "txt") => true,
        ("ini", "ini") => true,
        (_, "ogg" or "opus" or "mp3") when IsAudioRole(role) => true,
        _ => false,
    };

    public static SourceManifest ParseManifest(string json)
    {
        using var doc = Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("the manifest isn't a JSON object");
        }

        var protocol = Text(r, "protocol");
        if (!protocol.StartsWith(ProtocolPrefix, StringComparison.Ordinal))
        {
            throw new InvalidDataException(protocol.Length == 0 ? "it isn't a Riffover source (no protocol in its manifest)" : $"it speaks {Clip(protocol, 30)}, not {ProtocolPrefix}");
        }

        var name = Clean(Text(r, "name"));
        if (name.Length == 0)
        {
            throw new InvalidDataException("its manifest has no name");
        }

        var caps = Strings(r, "capabilities", 16);
        if (!caps.Contains("search", StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("it doesn't support search");
        }

        var policies = r.TryGetProperty("policies", out var p) && p.ValueKind == JsonValueKind.Object ? p : default;
        return new SourceManifest(
            Clip(name, MaxNameLength),
            Clip(Clean(Text(r, "description")), 200),
            HttpsOrEmpty(Text(r, "homepage")),
            policies.ValueKind == JsonValueKind.Object ? HttpsOrEmpty(Text(policies, "terms")) : "",
            policies.ValueKind == JsonValueKind.Object ? HttpsOrEmpty(Text(policies, "content")) : "",
            caps,
            Strings(r, "delivers", 4));
    }

    /// <summary>A /songs or /match page.</summary>
    public static SourcePage ParsePage(string json, bool allowLocalHttp)
    {
        using var doc = Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("the answer has no items list");
        }

        var (list, skipped) = Results(items, allowLocalHttp);
        var next = r.TryGetProperty("next", out var n) && n.ValueKind == JsonValueKind.String ? Clip(n.GetString() ?? "", 512) : null;
        return new SourcePage(list, string.IsNullOrEmpty(next) ? null : next, skipped);
    }

    public static IReadOnlyList<SourceRow> ParseBrowse(string json, bool allowLocalHttp)
    {
        using var doc = Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException("the answer has no rows");
        }

        var list = new List<SourceRow>();
        foreach (var row in rows.EnumerateArray())
        {
            if (list.Count >= MaxRows)
            {
                break;
            }

            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var id = Text(row, "id");
            var title = Clip(Clean(Text(row, "title")), 40);
            if (!SafeId.IsMatch(id) || title.Length == 0 || list.Any(x => x.Id == id))
            {
                continue;
            }

            var (results, _) = Results(items, allowLocalHttp);
            if (results.Count > 0)
            {
                list.Add(new SourceRow(id, title, results));
            }
        }

        return list;
    }

    public static IReadOnlyList<string> ParseSuggestions(string json)
    {
        using var doc = Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("the answer isn't a JSON object");
        }

        return Strings(r, "suggestions", MaxSuggestions).Select(s => Clip(Clean(s), 80)).Where(s => s.Length > 0).Distinct().ToList();
    }

    private static (List<SourceResult>, int) Results(JsonElement items, bool allowLocalHttp)
    {
        var list = new List<SourceResult>();
        var skipped = 0;
        foreach (var item in items.EnumerateArray())
        {
            if (list.Count >= MaxResults)
            {
                break;
            }

            if (TryResult(item, allowLocalHttp, out var result, out _) && list.All(x => x.Id != result.Id))
            {
                list.Add(result);
            }
            else
            {
                skipped++;
            }
        }

        return (list, skipped);
    }

    /// <summary>One Song, checked. False (with why) when it breaks a rule.</summary>
    public static bool TryResult(JsonElement item, bool allowLocalHttp, out SourceResult result, out string error)
    {
        result = null!;
        SourceSong? s;
        try
        {
            s = item.Deserialize<SourceSong>();
        }
        catch (JsonException)
        {
            error = "not a Song";
            return false;
        }

        if (s == null || !SafeId.IsMatch(s.Id))
        {
            error = "bad id";
            return false;
        }

        var title = Clip(Clean(s.Title), 200);
        if (title.Length == 0 || !(s.DurationSec >= 0) || s.DurationSec > 60 * 60)
        {
            error = "no title, or a length that can't be";
            return false;
        }

        var files = new List<SourceFile>();
        foreach (var f in s.Files.Take(MaxFiles * 2))
        {
            var limit = LimitFor(f.Role);
            if (limit == 0 || !KnownFormat(f.Role, f.Format))
            {
                continue; // a kind of file this build doesn't use: never downloaded
            }

            if (files.Any(x => x.Role == f.Role))
            {
                error = $"two {f.Role} files";
                return false;
            }

            if (f.Size <= 0 || f.Size > limit)
            {
                error = $"its {f.Role} file is too large";
                return false;
            }

            if (!Hex64.IsMatch(f.Sha256 ?? ""))
            {
                error = $"its {f.Role} file has no sha256";
                return false;
            }

            if (!SourceSong.IsAllowedUrl(f.Url, false) && !(allowLocalHttp && IsLocalHttp(f.Url)))
            {
                error = $"its {f.Role} file's link isn't https";
                return false;
            }

            files.Add(f with { Format = f.Format.ToLowerInvariant(), Sha256 = f.Sha256!.ToLowerInvariant() });
        }

        if (files.Count > MaxFiles)
        {
            error = "too many files";
            return false;
        }

        var hasChart = files.Any(f => f.Role == "chart");
        var hasPackage = files.Any(f => f.Role == "package");
        if (!hasChart && !hasPackage)
        {
            error = "no chart the game can read";
            return false;
        }

        var kind = hasPackage && !hasChart ? ResultKind.Package
            : files.Any(f => IsAudioRole(f.Role)) ? ResultKind.FullSong
            : ResultKind.ChartOnly;
        if (hasPackage && hasChart)
        {
            // Both: the package wins (it carries the chart too); the separate chart is dropped.
            files.RemoveAll(f => f.Role == "chart");
            kind = ResultKind.Package;
        }

        var parts = new Dictionary<string, Dictionary<string, int>>();
        foreach (var (part, diffs) in s.Parts ?? new())
        {
            if (!Parts.Contains(part) || diffs == null)
            {
                continue;
            }

            var d = diffs.Where(kv => IsDifficultyId(kv.Key) && kv.Value >= 0).ToDictionary(kv => kv.Key, kv => Math.Min(kv.Value, 100_000));
            if (d.Count > 0)
            {
                parts[part] = d;
            }
        }

        var origin = s.ChartOrigin?.ToLowerInvariant() is "authored" or "generated" ? s.ChartOrigin.ToLowerInvariant() : null;
        var song = s with
        {
            Title = title,
            Artist = Clip(Clean(s.Artist), 200),
            Album = s.Album is { } a ? Clip(Clean(a), 200) : null,
            Charter = s.Charter is { } c && Clean(c).Length > 0 ? Clip(Clean(c), 120) : null,
            ChartOrigin = origin,
            Recording = HttpsOrEmpty(s.Recording) is { Length: > 0 } rec ? rec : null,
            Cover = HttpsOrEmpty(s.Cover) is { Length: > 0 } cov ? cov : null,
            Parts = parts,
            Version = s.Version is > 0 and < 1_000_000_000 ? s.Version : null,
            Rating = s.Rating is { Up: >= 0, Down: >= 0 } r && r.Up + (long)r.Down > 0
                ? new SourceRating { Up = Math.Min(r.Up, 10_000_000), Down = Math.Min(r.Down, 10_000_000) }
                : null,
            License = new SourceLicense
            {
                Id = Clip(Clean(s.License?.Id ?? ""), 64) is { Length: > 0 } id ? id : "unknown",
                Name = s.License?.Name is { } n && Clean(n).Length > 0 ? Clip(Clean(n), 80) : null,
                Url = HttpsOrEmpty(s.License?.Url),
                Credit = Clip(Clean(s.License?.Credit ?? ""), 400),
            },
            Files = files,
        };
        result = new SourceResult(song, kind, files);
        error = "";
        return true;
    }

    private static bool IsLocalHttp(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttp && u.UserInfo.Length == 0 && SourceUrl.IsLocalHost(u.Host);

    private static JsonDocument Parse(string json)
    {
        try
        {
            return JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"the answer isn't valid JSON ({ex.Message})");
        }
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static List<string> Strings(JsonElement e, string name, int max) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").Where(x => x.Length is > 0 and <= 200).Take(max).ToList()
            : new List<string>();

    /// <summary>Control characters and runs of whitespace out, trimmed.</summary>
    public static string Clean(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return "";
        }

        var chars = s.Select(c => char.IsControl(c) ? ' ' : c).ToArray();
        return Regex.Replace(new string(chars), @"\s+", " ").Trim();
    }

    public static string Clip(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";

    private static string HttpsOrEmpty(string? url) => SourceSong.IsAllowedUrl(url, false) ? url! : "";
}
