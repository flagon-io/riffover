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

namespace Riffover.Explore;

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

    /// <summary>The sha256 of the chart (or package) file installed, to tell when the source has a newer one. "" for installs from before it was kept.</summary>
    public string ChartSha256 { get; set; } = "";

    /// <summary>The chart's version as the source numbered it when installed, or null.</summary>
    public int? Version { get; set; }
}

/// <summary>user://explore/installed.json: what came from which source, so Explore shows it as installed and can delete it.</summary>
public sealed class ExploreInstalls
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };
    private readonly string _path;
    private Dictionary<string, InstallRecord> _records = new();

    public ExploreInstalls(string path)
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
///  - chart-only results, and full songs the catalog path can't take (a notes.chart, audio other than Ogg, or
///    a song.ini of their own): a song folder for the community importer, with the chart, the source's
///    song.ini (or one from the listing), the audio stems and the cover under their community names;
///  - packages (.sng or .zip) are checked and unpacked into their own folder for the importer.
/// Every download is limited to its declared size and checked against its sha256 before it's used.
/// </summary>
public static class ExploreInstaller
{
    /// <summary>The sha256 of what identifies a result's chart: its chart file, or its package. "" when it has neither.</summary>
    public static string ChartShaOf(SourceResult r) => r.File("chart")?.Sha256 ?? r.File("package")?.Sha256 ?? "";

    /// <summary>
    /// The source has a newer chart than the one installed: the same listing, a different chart file. Installs from before
    /// the chart's sha256 was kept can't tell, so they never say so.
    /// </summary>
    public static bool HasUpdate(InstallRecord rec, SourceResult latest) =>
        rec.ChartSha256.Length > 0 && latest.Id == rec.ResultId && ChartShaOf(latest) is { Length: > 0 } sha && sha != rec.ChartSha256;

    /// <summary>"V3 → V5" when the source numbers versions, else "".</summary>
    public static string VersionStep(InstallRecord rec, SourceResult latest) =>
        latest.Song.Version is { } to ? rec.Version is { } from && from != to ? $"V{from} → V{to}" : $"V{to}" : "";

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
        // A song.ini of its own (delay, preview, the charter's settings) only reaches the game as a song folder.
        if (r.Kind != ResultKind.FullSong || !(r.DurationSec > 0) || r.File("ini") != null)
        {
            return null;
        }

        var files = new Dictionary<string, CatalogFile>();
        foreach (var f in r.Files)
        {
            var name = SourceSong.LocalName(f.Role, f.Format);
            if (name != null)
            {
                files[f.Role] = new CatalogFile { Path = $"explore/{catalogId}/{name}", Size = f.Size, Sha256 = f.Sha256, Url = f.Url };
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

    /// <summary>Downloads a chart-only result's chart into <paramref name="dir"/> ("notes.mid" or "notes.chart"), checked.</summary>
    public static async Task<string> DownloadChartAsync(SourceClient client, Offer o, string dir, CancellationToken token)
    {
        var chart = o.Result.File("chart") ?? throw new InvalidDataException("it has no chart");
        var name = chart.Format switch
        {
            "mid" => "notes.mid",
            "chart" => "notes.chart",
            _ => throw new InvalidDataException($"its chart format ({chart.Format}) isn't one the game reads"),
        };
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, name);
        await client.DownloadAsync(LocalSource(o, client), chart.Url, chart.Size, chart.Sha256, dest, null, token);
        return dest;
    }

    /// <summary>The name a song-folder file is saved under: song.ini, song.ogg / guitar.opus…, album.png, license.txt; null for one the folder doesn't use.</summary>
    public static string? FolderName(string role, string format)
    {
        var f = format.ToLowerInvariant();
        return (role, f) switch
        {
            ("ini", "ini") => "song.ini",
            ("cover", "png") => "album.png",
            ("cover", "jpg" or "jpeg") => "album.jpg",
            ("license" or "readme", "txt") => $"{role}.txt",
            (_, "ogg" or "opus" or "mp3") when SourceProtocol.IsAudioRole(role) => $"{role}.{f}",
            _ => null,
        };
    }

    /// <summary>
    /// Downloads a song-folder result into <paramref name="dir"/>: the chart (notes.mid or notes.chart), then the
    /// song.ini, audio stems, cover and text files it has, each checked against its size and sha256. Returns the chart's path.
    /// </summary>
    public static async Task<string> DownloadFolderAsync(SourceClient client, Offer o, string dir, Action<long>? progress, CancellationToken token)
    {
        var chartPath = await DownloadChartAsync(client, o, dir, token);
        long done = o.Result.File("chart")!.Size;
        progress?.Invoke(done);
        foreach (var f in o.Result.Files)
        {
            if (f.Role == "chart" || FolderName(f.Role, f.Format) is not { } name)
            {
                continue;
            }

            var before = done;
            await client.DownloadAsync(LocalSource(o, client), f.Url, f.Size, f.Sha256, Path.Combine(dir, name), read => progress?.Invoke(before + read), token);
            done += f.Size;
        }

        return chartPath;
    }

    /// <summary>
    /// Makes a song folder the community importer reads: a song.ini with the listing's title, artist, charter and
    /// length. When the source sent its own song.ini, its other settings (delay, preview, difficulty ratings…) stay.
    /// </summary>
    public static void WriteSongIni(string dir, string title, string artist, string charter, double durationSec)
    {
        static string One(string s) => SourceProtocol.Clean(s).Replace("=", "-");
        var path = Path.Combine(dir, "song.ini");
        var replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "name", "artist" };
        var ini = new StringBuilder("[song]\n")
            .Append("name = ").Append(One(title)).Append('\n')
            .Append("artist = ").Append(One(artist)).Append('\n');
        if (charter.Length > 0)
        {
            replaced.Add("charter");
            ini.Append("charter = ").Append(One(charter)).Append('\n');
        }

        if (durationSec > 0)
        {
            replaced.Add("song_length");
            ini.Append("song_length = ").Append((long)Math.Round(durationSec * 1000)).Append('\n');
        }

        if (File.Exists(path))
        {
            // The source's own song.ini: keep the [song] keys the listing doesn't set (as SongIni reads them).
            var inSong = true;
            var sawHeader = false;
            foreach (var raw in Riffover.Charts.Import.SongIni.Decode(File.ReadAllBytes(path)).Split('\n'))
            {
                var line = raw.Trim().Trim('\uFEFF', '\0');
                if (line.Length == 0 || line[0] is ';' or '#')
                {
                    continue;
                }

                if (line[0] == '[')
                {
                    inSong = line.Trim('[', ']', ' ').Equals("song", StringComparison.OrdinalIgnoreCase);
                    sawHeader = true;
                    continue;
                }

                var eq = line.IndexOf('=');
                if (eq <= 0 || (sawHeader && !inSong) || replaced.Contains(line[..eq].Trim()))
                {
                    continue;
                }

                ini.Append(line).Append('\n');
            }
        }

        File.WriteAllText(path, ini.ToString());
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
