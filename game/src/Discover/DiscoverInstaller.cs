using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Riffover.Catalog;

namespace Riffover.Discover;

/// <summary>Something installed from a source other than the catalog path: a chart in the library, or a song folder for the importer.</summary>
public sealed class InstallRecord
{
    public string InstallId { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string SourceName { get; set; } = "";
    public string ResultId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public double DurationSec { get; set; }

    /// <summary>"chart": a Riffover chart file in the library (Path). "folder": a song folder under the packages folder (Path) that the importer reads.</summary>
    public string Kind { get; set; } = "";

    public string Path { get; set; } = "";
    public string LicenseId { get; set; } = "";
    public string LicenseName { get; set; } = "";
    public string Credit { get; set; } = "";
    public DateTime InstalledAt { get; set; }
}

/// <summary>user://discover/installed.json: what came from which source, so Discover shows it as installed and can delete it.</summary>
public sealed class DiscoverInstalls
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private readonly string _path;
    private Dictionary<string, InstallRecord> _records = new();

    public DiscoverInstalls(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<List<InstallRecord>>(File.ReadAllText(path)) is { } list)
            {
                _records = list.Where(r => r.InstallId.Length > 0).GroupBy(r => r.InstallId).ToDictionary(g => g.Key, g => g.Last());
            }
        }
        catch (Exception)
        {
            _records = new();
        }
    }

    public IReadOnlyCollection<InstallRecord> All => _records.Values;

    public InstallRecord? Get(string installId) => _records.GetValueOrDefault(installId);

    public void Add(InstallRecord r)
    {
        _records[r.InstallId] = r;
        Save();
    }

    public bool Remove(string installId)
    {
        var removed = _records.Remove(installId);
        if (removed)
        {
            Save();
        }

        return removed;
    }

    private void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_records.Values.OrderBy(r => r.InstalledAt).ToList(), Indented));
        File.Move(_path + ".tmp", _path, overwrite: true);
    }
}

/// <summary>
/// Installing results from sources (docs/search-protocol.md):
///  - full songs (a Riffover or MIDI chart and Ogg audio) become a <see cref="CatalogSong"/> and go through the
///    catalog's own download and install (size and sha256 of every file), see <see cref="ToCatalogSong"/>;
///  - chart-only results: a Riffover chart goes into the library; a notes.mid or notes.chart becomes a small
///    song folder (with a song.ini from the listing) that the community importer reads;
///  - packages (.sng or .zip) are checked and unpacked into their own folder for the importer.
/// Every download is limited to its declared size and checked against its sha256 before it's used.
/// </summary>
public static class DiscoverInstaller
{
    /// <summary>A folder- and catalog-safe id for a result: "s&lt;source key&gt;-&lt;12 hex of the id&gt;".</summary>
    public static string InstallIdOf(Offer o) =>
        $"s{o.SourceKey}-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(o.Result.Id)))[..12].ToLowerInvariant()}";

    /// <summary>
    /// A full song as a catalog song with its own download URLs, for the catalog's installer. Null when it can't go
    /// that way (no Ogg audio, or a notes.chart the catalog's chart reader doesn't take).
    /// </summary>
    public static CatalogSong? ToCatalogSong(Offer o, string catalogId)
    {
        var r = o.Result;
        if (r.Kind != ResultKind.FullSong || !(r.DurationSec > 0))
        {
            return null;
        }

        var files = new Dictionary<string, CatalogFile>();
        foreach (var f in r.Files)
        {
            var name = SourceSong.LocalName(f.Role, f.Format);
            if (name != null)
            {
                files[f.Role] = new CatalogFile { Path = $"discover/{catalogId}/{name}", Size = f.Size, Sha256 = f.Sha256, Url = f.Url };
            }
        }

        if (!files.ContainsKey(CatalogSong.ChartFile) || !files.ContainsKey(CatalogSong.SongFile))
        {
            return null;
        }

        var song = new CatalogSong
        {
            Id = catalogId,
            Title = r.Title,
            Artist = r.Artist,
            DurationSec = r.DurationSec,
            License = new CatalogLicense { Id = r.Song.License.Id, Name = r.Song.License.Name ?? r.Song.License.Id, Url = r.Song.License.Url },
            Credit = r.Song.License.Credit,
            Source = $"{o.SourceName}{(r.Song.Recording is { } rec ? $" · {rec}" : "")}",
            ChartBy = r.Song.Charter,
            Chart = r.Song.ChartOrigin == "generated" ? new CatalogChartInfo { Origin = CatalogChartInfo.Generated, Generator = "source" } : null,
            Files = files,
        };
        return CatalogIndex.IsValid(song) ? song : null;
    }

    /// <summary>Downloads a chart-only result's chart into <paramref name="dir"/> ("chart.json", "notes.mid" or "notes.chart"), checked.</summary>
    public static async Task<string> DownloadChartAsync(SourceClient client, Offer o, string dir, CancellationToken token)
    {
        var chart = o.Result.File("chart") ?? throw new InvalidDataException("it has no chart");
        var name = chart.Format switch
        {
            "riffover" => "chart.json",
            "mid" => "notes.mid",
            "chart" => "notes.chart",
            _ => throw new InvalidDataException($"its chart format ({chart.Format}) isn't one the game reads"),
        };
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, name);
        await client.DownloadAsync(LocalSource(o, client), chart.Url, chart.Size, chart.Sha256, dest, null, token);
        return dest;
    }

    /// <summary>
    /// Makes a song folder the community importer reads from a downloaded notes.mid or notes.chart: the chart plus
    /// a song.ini with the listing's title, artist, charter and length.
    /// </summary>
    public static void WriteSongIni(string dir, string title, string artist, string charter, double durationSec)
    {
        static string One(string s) => SourceProtocol.Clean(s).Replace("=", "-");
        var ini = new StringBuilder("[song]\n")
            .Append("name = ").Append(One(title)).Append('\n')
            .Append("artist = ").Append(One(artist)).Append('\n');
        if (charter.Length > 0)
        {
            ini.Append("charter = ").Append(One(charter)).Append('\n');
        }

        if (durationSec > 0)
        {
            ini.Append("song_length = ").Append((long)Math.Round(durationSec * 1000)).Append('\n');
        }

        File.WriteAllText(Path.Combine(dir, "song.ini"), ini.ToString());
    }

    /// <summary>Downloads a package, checks it and unpacks it (a .zip) or keeps it (a .sng) in <paramref name="destDir"/>.</summary>
    public static async Task InstallPackageAsync(SourceClient client, Offer o, string destDir, Action<long>? progress, CancellationToken token)
    {
        var pkg = o.Result.File("package") ?? throw new InvalidDataException("it has no package");
        var temp = destDir + ".download";
        var parent = Path.GetDirectoryName(destDir)!;
        Directory.CreateDirectory(parent);
        try
        {
            await client.DownloadAsync(LocalSource(o, client), pkg.Url, pkg.Size, pkg.Sha256, temp, progress, token);
            if (pkg.Format == "sng")
            {
                using (var s = File.OpenRead(temp))
                {
                    if (!PackageArchive.IsSng(s))
                    {
                        throw new InvalidDataException("it isn't a .sng package");
                    }
                }

                Directory.CreateDirectory(destDir);
                File.Move(temp, Path.Combine(destDir, "song.sng"), overwrite: true);
            }
            else
            {
                PackageArchive.ExtractZip(temp, destDir);
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>Files from a local source may be on the home network too; everyone else's must be public.</summary>
    private static bool LocalSource(Offer o, SourceClient _) => SourceUrl.IsLocalHost(new Uri(o.SourceUrl).Host);
}
