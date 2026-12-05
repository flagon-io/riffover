using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Riffover.Charts.Import;

/// <summary>
/// The song.ini keys Riffover adds to the song folders it writes (learned and downloaded songs in
/// the library), for what a community song folder has no key for. Other games ignore keys they
/// don't know, so the folder still plays anywhere. See docs/chart-format.md.
///
/// - <c>riffover_track_key</c>: the song's identity for matching what your music app plays
///   (<see cref="TrackKeys"/>), so a later change to name normalization never loses a song.
/// - <c>riffover_origin</c>: <c>generated</c> (charted by Riffover from the recording) or <c>authored</c> (by a person).
/// - <c>riffover_charter</c>, <c>riffover_charter_version</c>, <c>riffover_game_version</c>: which
///   charter made a generated chart, so Riffover can offer a re-learn when its charter improves.
/// - <c>riffover_source_app</c>, <c>riffover_source_url</c>: where the recording played, and a link to it when known.
/// - <c>riffover_created</c>: when the chart was made (ISO 8601, UTC).
/// - <c>riffover_listing</c>: the Discover listing it came from, for downloaded songs.
/// - <c>riffover_chart_start</c>: milliseconds into the song where learning started; there are no
///   notes before it, and the intro rewinds to it.
///
/// Surge phrases need no key: they're the star power phrases in notes.mid.
/// </summary>
public static class RiffoverKeys
{
    public const string TrackKey = "riffover_track_key";
    public const string Origin = "riffover_origin";
    public const string Charter = "riffover_charter";
    public const string CharterVersion = "riffover_charter_version";
    public const string GameVersion = "riffover_game_version";
    public const string SourceApp = "riffover_source_app";
    public const string SourceUrl = "riffover_source_url";
    public const string Created = "riffover_created";
    public const string Listing = "riffover_listing";
    public const string ChartStart = "riffover_chart_start";

    /// <summary>Whether a key is one of Riffover's own.</summary>
    public static bool IsOurs(string key) => key.StartsWith("riffover_", StringComparison.OrdinalIgnoreCase);

    /// <summary>The keys for a chart Riffover saves in its library, in the order written.</summary>
    public static List<KeyValuePair<string, string>> For(Chart chart)
    {
        var keys = new List<KeyValuePair<string, string>>();
        void Add(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                keys.Add(new(key, value.Replace('\n', ' ').Replace('\r', ' ').Trim()));
            }
        }

        var p = chart.Provenance;
        Add(TrackKey, TrackKeys.Make(chart.Artist, chart.Title, chart.DurationSec));
        Add(Origin, p?.Origin == ChartOrigin.Authored ? "authored" : "generated");
        Add(Charter, p?.Generator?.Id);
        Add(CharterVersion, p?.Generator?.Version);
        Add(GameVersion, p?.Generator?.Game);
        Add(SourceApp, p?.Source.App);
        Add(SourceUrl, p?.Source.Url);
        if (p != null && p.CreatedAt != default)
        {
            Add(Created, p.CreatedAt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
        }

        Add(Listing, p?.ListingId);
        if (chart.ChartStartSec > 0)
        {
            Add(ChartStart, ((long)Math.Round(chart.ChartStartSec * 1000)).ToString(CultureInfo.InvariantCulture));
        }

        return keys;
    }

    /// <summary>
    /// Fill in what a song folder's Riffover keys say: provenance (origin, charter, source,
    /// listing) and where learning started. A folder without them is left as it was read.
    /// </summary>
    public static void Apply(Chart chart, SongIni ini)
    {
        if (ini.Raw(Origin).Trim() is not { Length: > 0 } origin)
        {
            return;
        }

        var p = chart.Provenance ??= new Provenance();
        p.Origin = origin.Equals("authored", StringComparison.OrdinalIgnoreCase) ? ChartOrigin.Authored : ChartOrigin.Generated;
        if (ini.Text(Charter) is { Length: > 0 } id)
        {
            p.Generator = new GeneratorInfo { Id = id, Version = ini.Text(CharterVersion), Game = ini.Text(GameVersion) };
        }

        p.Source.App = ini.Text(SourceApp);
        p.Source.Url = ini.Text(SourceUrl) is { Length: > 0 } url ? url : null;
        p.ListingId = ini.Text(Listing) is { Length: > 0 } listing ? listing : null;
        if (DateTime.TryParse(ini.Raw(Created).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var created))
        {
            p.CreatedAt = created;
        }

        // A generated chart is credited to Riffover in song.ini's charter; that's not a person.
        if (p.Origin == ChartOrigin.Generated && p.Author == "Riffover")
        {
            p.Author = null;
        }

        if (ini.Number(ChartStart) is > 0 and var ms)
        {
            chart.ChartStartSec = ms / 1000.0;
        }
    }

    /// <summary>The track key a song folder was saved under, if it says.</summary>
    public static string? TrackKeyOf(SongIni ini) => ini.Raw(TrackKey).Trim() is { Length: > 0 } key ? key : null;

    /// <summary>A chart's own song.ini values with Riffover's keys left out.</summary>
    public static IEnumerable<KeyValuePair<string, string>> WithoutOurs(IEnumerable<KeyValuePair<string, string>> values) =>
        values.Where(kv => !IsOurs(kv.Key));
}
