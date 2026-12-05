using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using HttpClient = System.Net.Http.HttpClient;

namespace Riffover.Catalog;

public enum CatalogStatus
{
    /// <summary>Nothing fetched or cached yet.</summary>
    Loading,
    /// <summary>Fetched from the server this session.</summary>
    Live,
    /// <summary>The server couldn't be reached; showing the last copy that was.</summary>
    Offline,
    /// <summary>Couldn't be reached and there's no saved copy.</summary>
    Failed,
}

/// <summary>A finished (or failed) download, reported to the main thread.</summary>
public sealed record DownloadDone(CatalogSong Song, bool Ok, string Message);

/// <summary>
/// The free song catalog: fetches catalog.json from content.riffover.com (keeping the last good
/// copy in user://catalog so the list still shows offline), and downloads songs into
/// user://songs/&lt;id&gt;/ one at a time. Each file goes to a .part file first, is checked against
/// the size and SHA-256 the catalog lists, then moved into place; installed.json is written last,
/// so a song only counts as installed when every file arrived intact. Nothing is ever uploaded.
///
/// Network work runs on the thread pool; the main thread reads the public state and drains
/// <see cref="TryTakeDone"/> each frame.
/// </summary>
public sealed class SongCatalog : IDisposable
{
    public const string CatalogUrl = "https://content.riffover.com/catalog/v1/catalog.json";
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http;
    private readonly CancellationTokenSource _stop = new();
    private readonly string _cachePath;
    private readonly object _lock = new();
    private readonly Queue<CatalogSong> _queue = new();
    private readonly ConcurrentQueue<DownloadDone> _done = new();
    private CancellationTokenSource? _current;
    private DateTime _lastFetch = DateTime.MinValue;
    private readonly Dictionary<string, (CatalogSong Song, DateTime FetchedAt)> _linked = new();
    private bool _fetching;

    public SongCatalog(string userAgent)
    {
        SongsDir = ProjectSettings.GlobalizePath("user://songs");
        var cacheDir = ProjectSettings.GlobalizePath("user://catalog");
        Directory.CreateDirectory(SongsDir);
        Directory.CreateDirectory(cacheDir);
        _cachePath = System.IO.Path.Combine(cacheDir, "catalog.json");
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        LoadCache();
        ScanInstalled();
    }

    public string SongsDir { get; }

    public volatile CatalogStatus Status = CatalogStatus.Loading;

    /// <summary>The catalog as last fetched (or cached); null until one has been read.</summary>
    public CatalogIndex? Index { get; private set; }

    public string LastError { get; private set; } = "";

    /// <summary>Installed songs by id, from their installed.json. Main thread only.</summary>
    public IReadOnlyDictionary<string, CatalogSong> Installed => _installed;

    private Dictionary<string, CatalogSong> _installed = new();

    /// <summary>The song downloading now, if any.</summary>
    public string? DownloadingId { get; private set; }

    /// <summary>0..1 for the song downloading now.</summary>
    public float Progress { get; private set; }

    public string DirOf(string id) => System.IO.Path.Combine(SongsDir, id);

    public string FileOf(CatalogSong song, string kind) =>
        song.Files.TryGetValue(kind, out var f) ? System.IO.Path.Combine(DirOf(song.Id), CatalogSong.LocalName(f)) : "";

    /// <summary>Waiting its turn behind the current download.</summary>
    public bool IsQueued(string id)
    {
        lock (_lock)
        {
            return _queue.Any(s => s.Id == id);
        }
    }

    /// <summary>
    /// Every song to list: the catalog's, plus installed songs it no longer lists (or all installed
    /// ones while offline with no copy), so a downloaded song never disappears.
    /// </summary>
    public List<CatalogSong> AllSongs()
    {
        var list = Index?.Songs.ToList() ?? new List<CatalogSong>();
        List<CatalogSong> linked;
        lock (_lock)
        {
            linked = _linked.Values.Select(l => l.Song).ToList();
        }

        foreach (var s in _installed.Values.Concat(linked))
        {
            if (list.All(x => x.Id != s.Id))
            {
                list.Add(s);
            }
        }

        return list;
    }

    /// <summary>
    /// A community song opened from a riffover:// link (<see cref="SourceSong"/>): listed with the
    /// catalog's songs this session, and downloaded from the signed URLs its files carry.
    /// </summary>
    public void AddLinked(CatalogSong song)
    {
        lock (_lock)
        {
            _linked[song.Id] = (song, DateTime.UtcNow);
        }
    }

    /// <summary>
    /// Fetches a linked song's details again: its signed URLs only last a few minutes, so a download
    /// that starts later asks for fresh ones. Set by the game (Main.DeepLink.cs).
    /// </summary>
    public Func<CatalogSong, CancellationToken, Task<CatalogSong>>? RefetchLinked { get; set; }

    private static readonly TimeSpan LinkedUrlsFreshFor = TimeSpan.FromMinutes(3);

    private static bool HasOwnUrls(CatalogSong song) => song.Files.Values.All(f => f.Url is { Length: > 0 });

    /// <summary>Fetch the catalog if it hasn't been fetched lately (or <paramref name="force"/>).</summary>
    public void Refresh(bool force = false)
    {
        if (_fetching || (!force && DateTime.UtcNow - _lastFetch < RefreshEvery && Status == CatalogStatus.Live))
        {
            return;
        }

        _fetching = true;
        _lastFetch = DateTime.UtcNow;
        _ = Task.Run(FetchAsync);
    }

    private async Task FetchAsync()
    {
        try
        {
            var json = await _http.GetStringAsync(CatalogUrl, _stop.Token);
            var index = CatalogIndex.Parse(json);
            Index = index;
            Status = CatalogStatus.Live;
            LastError = "";
            var temp = _cachePath + ".tmp";
            await File.WriteAllTextAsync(temp, json, _stop.Token);
            File.Move(temp, _cachePath, overwrite: true);
            GD.Print($"[catalog] {index.Songs.Count} songs (updated {index.Updated})");
        }
        catch (Exception ex) when (!_stop.IsCancellationRequested)
        {
            LastError = ex.Message;
            Status = Index != null ? CatalogStatus.Offline : CatalogStatus.Failed;
            GD.Print($"[catalog] fetch failed: {ex.Message}");
        }
        finally
        {
            _fetching = false;
        }
    }

    private void LoadCache()
    {
        try
        {
            if (File.Exists(_cachePath))
            {
                Index = CatalogIndex.Parse(File.ReadAllText(_cachePath));
                Status = CatalogStatus.Offline; // until the live copy arrives
            }
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[catalog] ignoring unreadable cached catalog: {ex.Message}");
        }
    }

    /// <summary>Read every user://songs/&lt;id&gt;/installed.json. Main thread.</summary>
    public void ScanInstalled()
    {
        var found = new Dictionary<string, CatalogSong>();
        foreach (var dir in Directory.EnumerateDirectories(SongsDir))
        {
            if (SongInstall.ReadManifest(dir) is { } song && song.Id == System.IO.Path.GetFileName(dir))
            {
                found[song.Id] = song;
            }
        }

        _installed = found;
    }

    /// <summary>Queue a song for download. False if it's already installed, downloading or queued.</summary>
    public bool Download(CatalogSong song)
    {
        if ((Index == null && !HasOwnUrls(song)) || _installed.ContainsKey(song.Id))
        {
            return false;
        }

        lock (_lock)
        {
            if (DownloadingId == song.Id || _queue.Any(s => s.Id == song.Id))
            {
                return false;
            }

            _queue.Enqueue(song);
            if (DownloadingId == null)
            {
                StartNext();
            }
        }

        return true;
    }

    /// <summary>Stop a song's download (or take it out of the queue). Its partial files are deleted.</summary>
    public void Cancel(string id)
    {
        lock (_lock)
        {
            if (DownloadingId == id)
            {
                _current?.Cancel();
                return;
            }

            var rest = _queue.Where(s => s.Id != id).ToList();
            _queue.Clear();
            foreach (var s in rest)
            {
                _queue.Enqueue(s);
            }
        }
    }

    /// <summary>Delete an installed song's files. Main thread; the song mustn't be playing.</summary>
    public bool Uninstall(string id)
    {
        if (!_installed.ContainsKey(id))
        {
            return false;
        }

        try
        {
            var dir = DirOf(id);
            File.Delete(SongInstall.ManifestPath(dir)); // first, so a half-deleted folder never looks installed
            Directory.Delete(dir, recursive: true);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[catalog] couldn't delete {id}: {ex.Message}");
        }

        _installed.Remove(id);
        return true;
    }

    /// <summary>Next finished download, for the main thread.</summary>
    public bool TryTakeDone(out DownloadDone done)
    {
        if (_done.TryDequeue(out var d))
        {
            done = d;
            return true;
        }

        done = null!;
        return false;
    }

    /// <summary>Main thread: record a finished install (after the caller has registered its chart).</summary>
    public void MarkInstalled(CatalogSong song) => _installed[song.Id] = song;

    // Called with _lock held.
    private void StartNext()
    {
        if (_queue.Count == 0)
        {
            DownloadingId = null;
            return;
        }

        var song = _queue.Dequeue();
        var index = Index;
        var linkedAt = _linked.TryGetValue(song.Id, out var l) ? l.FetchedAt : (DateTime?)null;
        DownloadingId = song.Id;
        Progress = 0;
        _current = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        var token = _current.Token;
        _ = Task.Run(async () =>
        {
            DownloadDone result;
            try
            {
                if (linkedAt is { } at && DateTime.UtcNow - at > LinkedUrlsFreshFor && RefetchLinked is { } refetch)
                {
                    var fresh = await refetch(song, token);
                    if (!SourceSong.SameFiles(song, fresh))
                    {
                        throw new InvalidDataException("The song changed on the website since you opened it. Open its link again.");
                    }

                    song = fresh;
                }

                if (index == null && !HasOwnUrls(song))
                {
                    throw new InvalidDataException("The song list isn't loaded yet.");
                }

                await InstallAsync(index, song, token);
                result = new DownloadDone(song, true, "");
                GD.Print($"[catalog] installed {song.Id}");
            }
            catch (OperationCanceledException)
            {
                result = new DownloadDone(song, false, "Download cancelled.");
            }
            catch (Exception ex)
            {
                GD.PrintErr($"[catalog] download of {song.Id} failed: {ex.Message}");
                result = new DownloadDone(song, false, ex is HttpRequestException ? $"Couldn't reach the server ({ex.Message})." : ex.Message);
            }

            if (!_stop.IsCancellationRequested)
            {
                _done.Enqueue(result);
            }

            lock (_lock)
            {
                _current?.Dispose();
                _current = null;
                StartNext();
            }
        });
    }

    private async Task InstallAsync(CatalogIndex? index, CatalogSong song, CancellationToken token)
    {
        var dir = DirOf(song.Id);
        Directory.CreateDirectory(dir);
        var total = Math.Max(1, song.TotalSize);
        long before = 0;
        foreach (var file in song.Files.Values.OrderByDescending(f => f.Size))
        {
            var dest = System.IO.Path.Combine(dir, CatalogSong.LocalName(file));
            if (!FileCheck.Matches(dest, file.Size, file.Sha256))
            {
                await DownloadFileAsync(file.Url is { Length: > 0 } own ? own : index!.UrlOf(file), file, dest, read => Progress = (float)((before + read) / (double)total), token);
            }

            before += file.Size;
            Progress = (float)(before / (double)total);
        }

        SongInstall.WriteManifest(dir, song);
    }

    private async Task DownloadFileAsync(string url, CatalogFile file, string dest, Action<long> progress, CancellationToken token)
    {
        var part = dest + ".part";
        try
        {
            using (var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token))
            {
                response.EnsureSuccessStatusCode();
                await using var src = await response.Content.ReadAsStreamAsync(token);
                await using var dst = File.Create(part);
                var buffer = new byte[1 << 16];
                long read = 0;
                int n;
                while ((n = await src.ReadAsync(buffer, token)) > 0)
                {
                    read += n;
                    if (read > file.Size)
                    {
                        throw new InvalidDataException($"{CatalogSong.LocalName(file)} is larger than the catalog says");
                    }

                    await dst.WriteAsync(buffer.AsMemory(0, n), token);
                    progress(read);
                }
            }

            if (!FileCheck.Matches(part, file.Size, file.Sha256))
            {
                throw new InvalidDataException($"{CatalogSong.LocalName(file)} didn't match its checksum");
            }

            File.Move(part, dest, overwrite: true);
        }
        finally
        {
            if (File.Exists(part))
            {
                File.Delete(part);
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _http.Dispose();
    }
}
