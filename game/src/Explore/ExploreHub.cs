using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Explore;

public enum SourceHealth
{
    /// <summary>Not asked yet this session.</summary>
    Unknown,
    Ok,
    /// <summary>Didn't answer, or answered something the game can't use. Its last rows (if any) still show.</summary>
    Unreachable,
    /// <summary>Turned off in Settings.</summary>
    Off,
}

/// <summary>What the game knows about one source right now.</summary>
public sealed record SourceStatus(SourceConfig Config, SourceManifest? Manifest, SourceHealth Health, string Error, bool ShowingSaved, bool Offline = false, DateTime? LastSeen = null)
{
    public string Name => Manifest?.Name ?? (Config.Name.Length > 0 ? Config.Name : SourceList.HostOf(Config.Url));
}

/// <summary>A browse row merged across sources.</summary>
public sealed record BrowseRow(string Id, string Title, IReadOnlyList<ExploreItem> Items);

/// <summary>
/// Explore's sources, all at once: fetches each enabled source's manifest, browse rows, search results,
/// suggestions and matches in parallel, each source on its own, so one that's slow, broken or gone never
/// holds up or breaks the rest (docs/works-without-riffover.md). The last browse rows of every source are
/// saved to disk and shown, marked as saved, while it can't be reached. Engine-free: the game calls it from
/// the main thread and reads snapshots; the network runs on the thread pool.
/// </summary>
public sealed class ExploreHub : IDisposable
{
    private static readonly TimeSpan BrowseEvery = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ManifestEvery = TimeSpan.FromHours(24);
    private static readonly TimeSpan RetryUnreachable = TimeSpan.FromSeconds(30);

    private sealed class State
    {
        public SourceConfig Config = new();
        public SourceManifest? Manifest;
        public DateTime ManifestAt = DateTime.MinValue;
        public SourceHealth Health = SourceHealth.Unknown;
        public string Error = "";

        /// <summary>A share whose PC is away (Unreachable, but on purpose), and when it was last online.</summary>
        public bool Offline;
        public DateTime? LastSeen;
        public IReadOnlyList<SourceRow> Rows = Array.Empty<SourceRow>();
        public bool RowsSaved;
        public DateTime BrowsedAt = DateTime.MinValue;
        public Task? Browsing;
    }

    private readonly SourceClient _client;
    private readonly string _cacheDir;
    private readonly Action<string> _log;
    private readonly object _lock = new();
    private readonly CancellationTokenSource _stop = new();
    private List<State> _states = new();

    // Searches and suggestions, by text: per source, what came back (null while waiting).
    private readonly Dictionary<string, Dictionary<string, IReadOnlyList<Offer>?>> _searches = new();
    private readonly Dictionary<string, Dictionary<string, IReadOnlyList<string>?>> _suggestions = new();

    public ExploreHub(SourceClient client, string cacheDir, Action<string>? log = null)
    {
        _client = client;
        _cacheDir = cacheDir;
        _log = log ?? (_ => { });
        Directory.CreateDirectory(cacheDir);
    }

    /// <summary>The player's sources changed (or the game started): keep what's known about the ones still there.</summary>
    public void SetSources(IEnumerable<SourceConfig> sources)
    {
        lock (_lock)
        {
            var next = new List<State>();
            foreach (var c in sources)
            {
                var s = _states.FirstOrDefault(x => x.Config.Url == c.Url) ?? LoadSaved(c);
                s.Config = c;
                if (!c.Enabled)
                {
                    s.Health = SourceHealth.Off;
                }
                else if (s.Health == SourceHealth.Off)
                {
                    s.Health = SourceHealth.Unknown;
                    s.BrowsedAt = DateTime.MinValue;
                }

                next.Add(s);
            }

            _states = next;
            _searches.Clear();
            _suggestions.Clear();
        }
    }

    public IReadOnlyList<SourceStatus> Statuses
    {
        get
        {
            lock (_lock)
            {
                return _states.Select(s => new SourceStatus(s.Config, s.Manifest, s.Health, s.Error, s.RowsSaved, s.Offline, s.LastSeen)).ToList();
            }
        }
    }

    public SourceStatus? StatusOf(string url) => Statuses.FirstOrDefault(s => s.Config.Url == url);

    /// <summary>Riffover's own source is on and can't be reached right now.</summary>
    public bool OfficialUnreachable => Statuses.Any(s => s.Config.Official && s.Health == SourceHealth.Unreachable);

    /// <summary>Some enabled source hasn't answered its first browse yet.</summary>
    public bool Loading
    {
        get
        {
            lock (_lock)
            {
                return _states.Any(s => s.Config.Enabled && s.Health == SourceHealth.Unknown);
            }
        }
    }

    /// <summary>Fetch every enabled source's rows that are due (every 5 minutes, sooner after a failure, or now when <paramref name="force"/>).</summary>
    public void RefreshBrowse(bool force = false)
    {
        lock (_lock)
        {
            foreach (var s in _states)
            {
                if (!s.Config.Enabled || s.Browsing is { IsCompleted: false })
                {
                    continue;
                }

                var due = s.Health == SourceHealth.Unreachable ? RetryUnreachable : BrowseEvery;
                if (!force && DateTime.UtcNow - s.BrowsedAt < due)
                {
                    continue;
                }

                s.BrowsedAt = DateTime.UtcNow;
                var state = s;
                s.Browsing = Task.Run(() => BrowseOneAsync(state));
            }
        }
    }

    private async Task BrowseOneAsync(State s)
    {
        var config = s.Config;
        try
        {
            var manifest = await EnsureManifestAsync(s);
            string raw = "";
            IReadOnlyList<SourceRow> rows;
            string kind;
            if (manifest.Can("browse"))
            {
                rows = await _client.GetAsync(config, SourceUrl.Endpoint(config.Url, "browse"), SourceProtocol.MaxBrowseBytes,
                    json => { raw = json; return SourceProtocol.ParseBrowse(json, config.Local); }, _stop.Token);
                kind = "browse";
            }
            else
            {
                // No browse rows: its newest songs make one row.
                var page = await _client.GetAsync(config, SourceUrl.Endpoint(config.Url, "songs", ("sort", "new"), ("limit", SourceProtocol.MaxResults.ToString())),
                    SourceProtocol.MaxPageBytes, json => { raw = json; return SourceProtocol.ParsePage(json, config.Local); }, _stop.Token);
                rows = page.Items.Count > 0 ? new[] { new SourceRow("new", "New", page.Items) } : Array.Empty<SourceRow>();
                kind = "songs";
            }

            // Saved before it's published, so anything that sees the source answer (Loading turning false)
            // also finds the saved copy on disk.
            Save(config, "browse", JsonSerializer.Serialize(new SavedRows { Kind = kind, Json = raw }));
            lock (_lock)
            {
                s.Rows = rows;
                s.RowsSaved = false;
                s.Health = SourceHealth.Ok;
                s.Error = "";
                s.Offline = false;
            }

            _log($"[explore] {config.Url}: {rows.Count} rows");
        }
        catch (Exception ex) when (!_stop.IsCancellationRequested)
        {
            lock (_lock)
            {
                s.Health = SourceHealth.Unreachable;
                s.Error = ex.Message;
                s.Offline = (ex as SourceException ?? ex.InnerException as SourceException)?.Offline ?? false;
                s.LastSeen = (ex as SourceException ?? ex.InnerException as SourceException)?.LastSeen ?? s.LastSeen;
                s.RowsSaved = s.Rows.Count > 0;
            }

            _log($"[explore] {config.Url} unreachable: {ex.Message}");
        }
    }

    private async Task<SourceManifest> EnsureManifestAsync(State s)
    {
        if (s.Manifest != null && DateTime.UtcNow - s.ManifestAt < ManifestEvery && s.Health != SourceHealth.Unreachable)
        {
            return s.Manifest;
        }

        string raw = "";
        var manifest = await _client.GetAsync(s.Config, SourceUrl.Endpoint(s.Config.Url, ""), SourceProtocol.MaxManifestBytes,
            json => { raw = json; return SourceProtocol.ParseManifest(json); }, _stop.Token);
        lock (_lock)
        {
            s.Manifest = manifest;
            s.ManifestAt = DateTime.UtcNow;
        }

        Save(s.Config, "manifest", raw);
        return manifest;
    }

    /// <summary>Checks a source before it's added: its manifest, read fresh. Throws <see cref="SourceException"/> or <see cref="InvalidDataException"/>.</summary>
    public Task<SourceManifest> ProbeAsync(SourceConfig candidate, CancellationToken token) => _client.ManifestAsync(candidate, token);

    /// <summary>Every source's rows merged by row id, in the order the sources (and their rows) come.</summary>
    public IReadOnlyList<BrowseRow> Rows()
    {
        List<(SourceConfig Config, string Name, IReadOnlyList<SourceRow> Rows)> sources;
        lock (_lock)
        {
            sources = _states.Where(s => s.Config.Enabled && s.Rows.Count > 0)
                .Select(s => (s.Config, s.Manifest?.Name ?? s.Config.Name, s.Rows)).ToList();
        }

        var order = new List<(string Id, string Title)>();
        foreach (var (_, _, rows) in sources)
        {
            foreach (var r in rows)
            {
                if (order.All(o => o.Id != r.Id))
                {
                    order.Add((r.Id, r.Title));
                }
            }
        }

        return order.Select(o => new BrowseRow(o.Id, o.Title, ExploreMerge.Merge(sources
                .Select(s => (IReadOnlyList<Offer>)(s.Rows.FirstOrDefault(r => r.Id == o.Id)?.Items ?? Array.Empty<SourceResult>())
                    .Select(i => new Offer(s.Config.Url, s.Name, s.Config.Official, i)).ToList())
                .ToList())))
            .Where(r => r.Items.Count > 0).ToList();
    }

    /// <summary>Starts a search on every enabled source (results arrive in <see cref="SearchResults"/>); repeats are free.</summary>
    public void Search(string query, string? delivers = null)
    {
        var key = $"{delivers}|{query}";
        List<State> states;
        lock (_lock)
        {
            if (_searches.ContainsKey(key))
            {
                return;
            }

            states = _states.Where(s => s.Config.Enabled).ToList();
            _searches[key] = states.ToDictionary(s => s.Config.Url, _ => (IReadOnlyList<Offer>?)null);
            if (_searches.Count > 50)
            {
                _searches.Remove(_searches.Keys.First(k => k != key));
            }
        }

        foreach (var s in states)
        {
            var state = s;
            _ = Task.Run(async () =>
            {
                IReadOnlyList<Offer> offers;
                try
                {
                    var page = await _client.SearchAsync(state.Config, query, delivers, _stop.Token);
                    var name = state.Manifest?.Name ?? state.Config.Name;
                    offers = page.Items.Select(i => new Offer(state.Config.Url, name, state.Config.Official, i)).ToList();
                }
                catch (Exception ex) when (!_stop.IsCancellationRequested)
                {
                    _log($"[explore] search on {state.Config.Url} failed: {ex.Message}");
                    offers = Array.Empty<Offer>();
                }

                lock (_lock)
                {
                    if (_searches.TryGetValue(key, out var per))
                    {
                        per[state.Config.Url] = offers;
                    }
                }
            });
        }
    }

    /// <summary>A search's merged results so far, and whether any source is still answering. Null when it was never started.</summary>
    public (IReadOnlyList<ExploreItem> Items, bool Pending)? SearchResults(string query, string? delivers = null)
    {
        lock (_lock)
        {
            if (!_searches.TryGetValue($"{delivers}|{query}", out var per))
            {
                return null;
            }

            var lists = _states.Where(s => per.ContainsKey(s.Config.Url)).Select(s => per[s.Config.Url] ?? Array.Empty<Offer>()).ToList();
            return (ExploreMerge.Merge(lists), per.Values.Any(v => v == null));
        }
    }

    /// <summary>Starts asking every enabled source that suggests (two letters or more).</summary>
    public void Suggest(string query)
    {
        if (query.Trim().Length < 2)
        {
            return;
        }

        List<State> states;
        lock (_lock)
        {
            if (_suggestions.ContainsKey(query))
            {
                return;
            }

            states = _states.Where(s => s.Config.Enabled && s.Manifest?.Can("suggest") == true).ToList();
            _suggestions[query] = states.ToDictionary(s => s.Config.Url, _ => (IReadOnlyList<string>?)null);
            if (_suggestions.Count > 100)
            {
                _suggestions.Remove(_suggestions.Keys.First(k => k != query));
            }
        }

        foreach (var s in states)
        {
            var state = s;
            _ = Task.Run(async () =>
            {
                IReadOnlyList<string> list;
                try
                {
                    list = await _client.SuggestAsync(state.Config, query, _stop.Token);
                }
                catch (Exception) when (!_stop.IsCancellationRequested)
                {
                    list = Array.Empty<string>();
                }

                lock (_lock)
                {
                    if (_suggestions.TryGetValue(query, out var per))
                    {
                        per[state.Config.Url] = list;
                    }
                }
            });
        }
    }

    /// <summary>Suggestions for a query from every source, first source first, at most 10.</summary>
    public IReadOnlyList<string> Suggestions(string query)
    {
        lock (_lock)
        {
            if (!_suggestions.TryGetValue(query, out var per))
            {
                return Array.Empty<string>();
            }

            return _states.Where(s => per.ContainsKey(s.Config.Url)).SelectMany(s => per[s.Config.Url] ?? Array.Empty<string>())
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(SourceProtocol.MaxSuggestions).ToList();
        }
    }

    /// <summary>
    /// Charts for the recording that's playing, from every enabled source that matches. Results whose length is
    /// known and more than 2 s off are dropped here too, whatever the source said. Never throws.
    /// </summary>
    public async Task<IReadOnlyList<Offer>> MatchAsync(string artist, string title, double durationSec, string album, CancellationToken token)
    {
        List<State> states;
        lock (_lock)
        {
            states = _states.Where(s => s.Config.Enabled && s.Health != SourceHealth.Unreachable && s.Manifest?.Can("match") == true).ToList();
        }

        var tasks = states.Select(async s =>
        {
            try
            {
                var page = await _client.MatchAsync(s.Config, artist, title, durationSec, album, token);
                var name = s.Manifest?.Name ?? s.Config.Name;
                return page.Items.Where(i => ExploreMerge.SameRecording(i.DurationSec, durationSec))
                    .Select(i => new Offer(s.Config.Url, name, s.Config.Official, i)).ToList();
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                _log($"[explore] match on {s.Config.Url} failed: {ex.Message}");
                return new List<Offer>();
            }
        }).ToList();
        var lists = await Task.WhenAll(tasks);
        return lists.SelectMany(l => l).ToList();
    }

    // --- Saved copies ----------------------------------------------------------

    private sealed class SavedRows
    {
        public string Kind { get; set; } = "";
        public string Json { get; set; } = "";
    }

    private string CachePath(SourceConfig c, string what) => Path.Combine(_cacheDir, $"{c.Key}-{what}.json");

    private void Save(SourceConfig c, string what, string content)
    {
        try
        {
            var path = CachePath(c, what);
            File.WriteAllText(path + ".tmp", content);
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (Exception ex)
        {
            _log($"[explore] couldn't save {what} for {c.Url}: {ex.Message}");
        }
    }

    /// <summary>A source's state from its saved manifest and rows, so Explore shows something before (or without) the network.</summary>
    private State LoadSaved(SourceConfig c)
    {
        var s = new State { Config = c };
        try
        {
            var manifest = CachePath(c, "manifest");
            if (File.Exists(manifest))
            {
                s.Manifest = SourceProtocol.ParseManifest(File.ReadAllText(manifest));
            }

            var rows = CachePath(c, "browse");
            if (File.Exists(rows) && JsonSerializer.Deserialize<SavedRows>(File.ReadAllText(rows)) is { } saved)
            {
                s.Rows = saved.Kind == "browse"
                    ? SourceProtocol.ParseBrowse(saved.Json, c.Local)
                    : SourceProtocol.ParsePage(saved.Json, c.Local) is { Items.Count: > 0 } page ? new[] { new SourceRow("new", "New", page.Items) } : Array.Empty<SourceRow>();
                s.RowsSaved = s.Rows.Count > 0;
            }
        }
        catch (Exception ex)
        {
            _log($"[explore] ignoring saved copy for {c.Url}: {ex.Message}");
        }

        return s;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _client.Dispose();
    }
}
