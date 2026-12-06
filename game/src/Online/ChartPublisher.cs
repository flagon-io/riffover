using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Riffover.Charts;
using Riffover.Charts.Import;

namespace Riffover.Online;

/// <summary>One of the player's charts on Explore, as api.riffover.com/me/charts answers it (docs/api.md#publishing-charts).</summary>
public sealed record PublishedChart
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("track_key")] public string TrackKey { get; init; } = "";
    [JsonPropertyName("title")] public string Title { get; init; } = "";
    [JsonPropertyName("artist")] public string Artist { get; init; } = "";

    /// <summary>"pending" (waiting for review), "approved" (on Explore) or "rejected".</summary>
    [JsonPropertyName("status")] public string Status { get; init; } = "";
    [JsonPropertyName("reject_reason")] public string? RejectReason { get; init; }

    /// <summary>The publisher's own version number (STUDIO → VERSIONS) and that version's fingerprint (<see cref="ChartVersion.Sha256"/>).</summary>
    [JsonPropertyName("version")] public int Version { get; init; }
    [JsonPropertyName("version_sha256")] public string VersionSha256 { get; init; } = "";
    [JsonPropertyName("how")] public string How { get; init; } = "";
    [JsonPropertyName("revision")] public int Revision { get; init; }
    [JsonPropertyName("updated_at")] public DateTime UpdatedAt { get; init; }

    /// <summary>The listing's page on riffover.com.</summary>
    [JsonPropertyName("url")] public string Url { get; init; } = "";

    public bool Approved => Status == "approved";
    public bool Pending => Status == "pending";
    public bool Rejected => Status == "rejected";
}

/// <summary>What PUBLISH sends: one kept version of a song's chart, its files read from the version's folder.</summary>
public sealed record PublishRequest(string TrackKey, string Title, string Artist, double DurationSec, int Version, string VersionSha256, string How,
    string ChartFormat, byte[] Chart, byte[]? Ini)
{
    /// <summary>
    /// Whether a kind of version may be published: charts the player made in STUDIO, a recorded take or an edit. AUTO
    /// CHART versions stay private (Explore lists charts people made), and a "hand-made" version is a chart that came
    /// with a download, someone else's work. The server refuses both too (docs/api.md#publishing-charts).
    /// </summary>
    public static bool Publishable(string how) => how is VersionHow.Take or VersionHow.Edit;

    /// <summary>
    /// Whether this version may be published: a take or an edit, and not an edit of a chart someone else shared (its
    /// song.ini still names the catalog or Explore listing it came from). "" when it may, else why not.
    /// </summary>
    public static string WhyNot(ChartVersion version)
    {
        if (version.How == VersionHow.HandMade)
        {
            return "It came with a download: someone else made it, so it isn't yours to publish";
        }

        if (!Publishable(version.How))
        {
            return "AUTO CHART versions stay private";
        }

        lock (ListingCache)
        {
            if (!ListingCache.TryGetValue(version.Dir + "|" + version.Sha256, out var listed))
            {
                var ini = Path.Combine(version.Dir, ChartImporter.IniFile);
                listed = File.Exists(ini) && SongIni.Parse(File.ReadAllBytes(ini)).Text(RiffoverKeys.Listing).Length > 0;
                ListingCache[version.Dir + "|" + version.Sha256] = listed;
            }

            return listed ? "It's an edit of a chart someone else shared, so it isn't yours to publish" : "";
        }
    }

    private static readonly Dictionary<string, bool> ListingCache = new();

    /// <summary>The request for a kept version, or null (with why) when it can't be published.</summary>
    public static PublishRequest? From(ChartVersion version, string trackKey, string title, string artist, double durationSec, out string error)
    {
        if (WhyNot(version) is { Length: > 0 } why)
        {
            error = why;
            return null;
        }

        var mid = Path.Combine(version.Dir, ChartImporter.MidiFile);
        var chart = Path.Combine(version.Dir, ChartImporter.ChartFile);
        var (format, path) = File.Exists(mid) ? ("mid", mid) : File.Exists(chart) ? ("chart", chart) : ("", "");
        if (path.Length == 0)
        {
            error = $"Version {version.Number} has no chart file";
            return null;
        }

        var bytes = File.ReadAllBytes(path);
        if (bytes.Length > SourceLimits.MaxChartBytes)
        {
            error = "The chart is over the 2 MB limit";
            return null;
        }

        var iniPath = Path.Combine(version.Dir, ChartImporter.IniFile);
        var ini = File.Exists(iniPath) ? File.ReadAllBytes(iniPath) : null;
        error = "";
        return new PublishRequest(trackKey, title, artist, durationSec, version.Number, version.Sha256, version.How, format, bytes, ini);
    }

    public string ToJson() => JsonSerializer.Serialize(new Dictionary<string, object?>
    {
        ["track_key"] = TrackKey,
        ["title"] = Title,
        ["artist"] = Artist,
        ["duration_sec"] = Math.Round(DurationSec, 3),
        ["version"] = Version,
        ["version_sha256"] = VersionSha256,
        ["how"] = How,
        ["rights_confirmed"] = true,
        ["chart"] = new Dictionary<string, string> { ["format"] = ChartFormat, ["data"] = Convert.ToBase64String(Chart) },
        ["ini"] = Ini == null ? null : new Dictionary<string, string> { ["data"] = Convert.ToBase64String(Ini) },
    });
}

/// <summary>Limits shared with the website's uploads.</summary>
public static class SourceLimits
{
    public const long MaxChartBytes = 2 * 1024 * 1024;
}

public enum PublishOutcome
{
    /// <summary>Published or updated (or already there): <see cref="PublishResult.Chart"/> says what Explore has.</summary>
    Ok,
    SignedOut,

    /// <summary>Riffover couldn't be reached (or had a problem): nothing changed, try again later.</summary>
    Unreachable,

    /// <summary>Riffover said no, with a message to show (an AUTO CHART version, a chart it can't read, too many waiting for review).</summary>
    Refused,
}

public sealed record PublishResult(PublishOutcome Outcome, PublishedChart? Chart = null, bool Created = false, bool Changed = false, int? PreviousVersion = null, string Message = "");

/// <summary>
/// PUBLISH in STUDIO, signed in: sends one version of a chart to api.riffover.com/me/charts, lists what the player has
/// published, and takes one down. Chart only (notes and song.ini), never audio. Like everything online it can fail and
/// the game carries on: <see cref="PublishOutcome.Unreachable"/> means "Riffover unreachable", never an error to fix.
/// Engine-free; the account's HttpClient is the one used.
/// </summary>
public sealed class ChartPublisher
{
    private readonly AccountClient _account;

    public ChartPublisher(AccountClient account)
    {
        _account = account;
    }

    private string Url(string path) => _account.ApiBase + path;

    public async Task<PublishResult> PublishAsync(PublishRequest request, CancellationToken ct)
    {
        var body = request.ToJson();
        try
        {
            using var res = await SendWithScope(() => new HttpRequestMessage(HttpMethod.Post, Url("/me/charts")) { Content = new StringContent(body, Encoding.UTF8, "application/json") }, ct);
            if (res == null)
            {
                return new PublishResult(_account.SignedIn ? PublishOutcome.Unreachable : PublishOutcome.SignedOut);
            }

            var text = await res.Content.ReadAsStringAsync(ct);
            if (res.IsSuccessStatusCode)
            {
                var chart = JsonSerializer.Deserialize<PublishedChart>(text);
                using var doc = JsonDocument.Parse(text);
                var r = doc.RootElement;
                var changed = !r.TryGetProperty("changed", out var c) || c.ValueKind != JsonValueKind.False;
                int? previous = r.TryGetProperty("previous_version", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : null;
                return chart is { Id.Length: > 0 }
                    ? new PublishResult(PublishOutcome.Ok, chart, res.StatusCode == HttpStatusCode.Created, changed, previous)
                    : new PublishResult(PublishOutcome.Unreachable, Message: "Riffover's answer couldn't be read.");
            }

            if ((int)res.StatusCode >= 500)
            {
                return new PublishResult(PublishOutcome.Unreachable, Message: $"Riffover had a problem ({(int)res.StatusCode}).");
            }

            return new PublishResult(PublishOutcome.Refused, Message: MessageOf(text, $"Riffover said no ({(int)res.StatusCode})."));
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested) || e is JsonException)
        {
            return new PublishResult(PublishOutcome.Unreachable, Message: e is JsonException ? "Riffover's answer couldn't be read." : "");
        }
    }

    /// <summary>Everything the player published, or null when it couldn't be read (signed out, offline).</summary>
    public async Task<IReadOnlyList<PublishedChart>?> ListAsync(CancellationToken ct)
    {
        try
        {
            using var res = await SendWithScope(() => new HttpRequestMessage(HttpMethod.Get, Url("/me/charts")), ct);
            if (res == null || !res.IsSuccessStatusCode)
            {
                return null;
            }

            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            if (!doc.RootElement.TryGetProperty("charts", out var charts) || charts.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            return charts.EnumerateArray().Select(e => e.Deserialize<PublishedChart>()).Where(c => c is { Id.Length: > 0, TrackKey.Length: > 0 }).Select(c => c!).ToList();
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested) || e is JsonException)
        {
            return null;
        }
    }

    /// <summary>Takes a published chart off Explore. Unreachable when Riffover can't be reached; Refused when it isn't there.</summary>
    public async Task<PublishOutcome> UnpublishAsync(string id, CancellationToken ct)
    {
        try
        {
            using var res = await SendWithScope(() => new HttpRequestMessage(HttpMethod.Delete, Url($"/me/charts/{Uri.EscapeDataString(id)}")), ct);
            if (res == null)
            {
                return _account.SignedIn ? PublishOutcome.Unreachable : PublishOutcome.SignedOut;
            }

            return res.IsSuccessStatusCode || res.StatusCode == HttpStatusCode.NotFound ? PublishOutcome.Ok
                : (int)res.StatusCode >= 500 ? PublishOutcome.Unreachable : PublishOutcome.Refused;
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return PublishOutcome.Unreachable;
        }
    }

    /// <summary>
    /// A token from before charts:write existed gets a 403: a refresh brings the session's scope up to date
    /// (docs/api.md), so refresh once and try again.
    /// </summary>
    private async Task<HttpResponseMessage?> SendWithScope(Func<HttpRequestMessage> make, CancellationToken ct)
    {
        var res = await _account.SendAuthorized(make, ct);
        if (res is not { StatusCode: HttpStatusCode.Forbidden })
        {
            return res;
        }

        res.Dispose();
        return await _account.RefreshAsync(ct) == RefreshOutcome.Ok ? await _account.SendAuthorized(make, ct) : null;
    }

    private static string MessageOf(string json, string fallback)
    {
        try
        {
            using var doc = JsonDocument.Parse(json.Length > 0 ? json : "{}");
            return AccountClient.Message(doc, fallback);
        }
        catch (JsonException)
        {
            return fallback;
        }
    }
}

/// <summary>
/// What the player has published, kept on this PC (user://published.json) so STUDIO can mark the PUBLISHED version and
/// say when a newer one is waiting even offline. Refreshed from api.riffover.com/me/charts when signed in; it belongs
/// to the account that published, so another account's list is never shown.
/// </summary>
public sealed class PublishedStore
{
    private sealed class FileShape
    {
        public string Username { get; set; } = "";
        public List<PublishedChart> Charts { get; set; } = new();
    }

    private readonly string _path;
    private FileShape _data = new();

    public PublishedStore(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path))
            {
                _data = JsonSerializer.Deserialize<FileShape>(File.ReadAllText(path)) ?? new();
            }
        }
        catch (Exception)
        {
            _data = new();
        }
    }

    /// <summary>The player's published chart for a song, or null. Only for the account it was published from.</summary>
    public PublishedChart? For(string username, string trackKey) =>
        username.Length > 0 && string.Equals(_data.Username, username, StringComparison.OrdinalIgnoreCase)
            ? _data.Charts.FirstOrDefault(c => c.TrackKey == trackKey)
            : null;

    public void Replace(string username, IEnumerable<PublishedChart> charts)
    {
        _data = new FileShape { Username = username, Charts = charts.ToList() };
        Save();
    }

    public void Put(string username, PublishedChart chart)
    {
        if (!string.Equals(_data.Username, username, StringComparison.OrdinalIgnoreCase))
        {
            _data = new FileShape { Username = username };
        }

        _data.Charts.RemoveAll(c => c.TrackKey == chart.TrackKey || c.Id == chart.Id);
        _data.Charts.Add(chart);
        Save();
    }

    public void Remove(string id)
    {
        if (_data.Charts.RemoveAll(c => c.Id == id) > 0)
        {
            Save();
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_data, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(_path + ".tmp", _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Only a cache: the server's list is read again next time.
        }
    }
}

/// <summary>Where a song's published chart stands against its kept versions: which version it is, and the newest one that could replace it.</summary>
public static class PublishState
{
    /// <summary>The local version number the published chart is (matched by fingerprint, else by number), or null when unknown.</summary>
    public static int? PublishedNumber(PublishedChart? published, IReadOnlyList<ChartVersion> versions)
    {
        if (published == null)
        {
            return null;
        }

        return versions.FirstOrDefault(v => v.Sha256 == published.VersionSha256)?.Number ?? (published.Version > 0 ? published.Version : null);
    }

    /// <summary>
    /// The newest version that could be published over what's on Explore: publishable (not AUTO CHART), newer than the
    /// published one, and not the same chart. Null when what's published is the newest, or nothing is published.
    /// </summary>
    public static ChartVersion? NewerThanPublished(PublishedChart? published, IReadOnlyList<ChartVersion> versions)
    {
        if (published == null)
        {
            return null;
        }

        var at = PublishedNumber(published, versions) ?? 0;
        return versions.Where(v => v.Number > at && v.Sha256 != published.VersionSha256 && PublishRequest.WhyNot(v).Length == 0).MaxBy(v => v.Number);
    }
}
