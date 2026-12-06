using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Riffover.Game;

/// <summary>A songlist as the setlist shows it: ♥ FAVORITES, or one the player made.</summary>
public sealed record SongList(string Id, string Name, int Count)
{
    public bool IsFavorites => Id == Songlists.FavoritesId;
}

/// <summary>
/// Favorites and the player's own songlists. Local first: kept in user://songlists.json, so they work signed out and
/// offline. Signed in, they sync with the account (Online/SonglistSync.cs): every list and every song in a list carries
/// the time it last changed, the later change wins, and removals are kept as tombstones so they sync too. A song is its
/// track key, with its title and artist kept for showing it when the song isn't on this PC. No Godot: unit tested.
/// </summary>
public sealed class Songlists
{
    public const string FavoritesId = "favorites";
    public const int MaxNameLength = 60;

    private readonly Func<DateTime> _now;
    private readonly Dictionary<string, ListRow> _lists = new(StringComparer.Ordinal);
    private readonly Dictionary<(string List, string Key), ItemRow> _items = new();
    private DateTime _last = DateTime.MinValue;

    public Songlists(Func<DateTime>? now = null)
    {
        _now = now ?? (() => DateTime.UtcNow);
    }

    /// <summary>The server's change counter this PC has seen (0: never synced).</summary>
    public long Rev { get; set; }

    /// <summary>The account these lists last synced with ("" before any). Another account signing in starts over.</summary>
    public string SyncedUser { get; set; } = "";

    /// <summary>Something changed here that the server hasn't taken yet.</summary>
    public bool HasChanges => _lists.Values.Any(l => l.Dirty) || _items.Values.Any(i => i.Dirty);

    /// <summary>Raised after any change made here (not after a sync brings changes in).</summary>
    public event Action? Changed;

    /// <summary>♥ FAVORITES first (always there), then the player's lists by name.</summary>
    public IReadOnlyList<SongList> Lists
    {
        get
        {
            var counts = _items.Values.Where(i => !i.Deleted).GroupBy(i => i.ListId).ToDictionary(g => g.Key, g => g.Count());
            var mine = _lists.Values.Where(l => !l.Deleted && l.Id != FavoritesId)
                .OrderBy(l => l.Name, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Id, StringComparer.Ordinal)
                .Select(l => new SongList(l.Id, l.Name, counts.GetValueOrDefault(l.Id)));
            return new[] { new SongList(FavoritesId, "FAVORITES", counts.GetValueOrDefault(FavoritesId)) }.Concat(mine).ToList();
        }
    }

    public SongList? Find(string listId) => Lists.FirstOrDefault(l => l.Id == listId);

    public bool IsFavorite(string key) => Contains(FavoritesId, key);

    public bool Contains(string listId, string key) =>
        ListLive(listId) && _items.TryGetValue((listId, key), out var i) && !i.Deleted;

    /// <summary>The songs in a list, the first added first.</summary>
    public IReadOnlyList<SongRef> Songs(string listId) => !ListLive(listId)
        ? Array.Empty<SongRef>()
        : _items.Values.Where(i => i.ListId == listId && !i.Deleted).OrderBy(i => i.AddedAt).ThenBy(i => i.Key, StringComparer.Ordinal)
            .Select(i => new SongRef(i.Key, i.Title, i.Artist)).ToList();

    /// <summary>The player's lists (not FAVORITES) that have this song.</summary>
    public IReadOnlyList<SongList> ListsWith(string key) => Lists.Where(l => !l.IsFavorites && Contains(l.Id, key)).ToList();

    /// <summary>Favorite it, or unfavorite it. True when it's a favorite now.</summary>
    public bool ToggleFavorite(SongRef song) => Toggle(FavoritesId, song);

    /// <summary>In the list now (true) or taken out (false).</summary>
    public bool Toggle(string listId, SongRef song)
    {
        if (Contains(listId, song.Key))
        {
            Remove(listId, song.Key);
            return false;
        }

        Add(listId, song);
        return Contains(listId, song.Key);
    }

    public void Add(string listId, SongRef song)
    {
        if (!ListLive(listId) || song.Key.Length == 0 || Contains(listId, song.Key))
        {
            return;
        }

        var t = Tick();
        _items[(listId, song.Key)] = new ItemRow
        {
            ListId = listId, Key = song.Key, Title = song.Title, Artist = song.Artist, AddedAt = t, UpdatedAt = t, Dirty = true,
        };
        Changed?.Invoke();
    }

    public void Remove(string listId, string key)
    {
        if (!_items.TryGetValue((listId, key), out var row) || row.Deleted)
        {
            return;
        }

        row.Deleted = true;
        row.UpdatedAt = Tick();
        row.Dirty = true;
        Changed?.Invoke();
    }

    /// <summary>A new list, named (trimmed, at most 60 characters; "MY LIST n" when blank). Its id.</summary>
    public string CreateList(string name)
    {
        var id = Guid.NewGuid().ToString("N");
        _lists[id] = new ListRow { Id = id, Name = CleanName(name, NextDefaultName()), UpdatedAt = Tick(), Dirty = true };
        Changed?.Invoke();
        return id;
    }

    /// <summary>"MY LIST 2" when MY LIST is taken, and so on.</summary>
    public string NextDefaultName()
    {
        var names = new HashSet<string>(Lists.Select(l => l.Name), StringComparer.OrdinalIgnoreCase);
        if (!names.Contains("MY LIST"))
        {
            return "MY LIST";
        }

        var n = 2;
        while (names.Contains($"MY LIST {n}"))
        {
            n++;
        }

        return $"MY LIST {n}";
    }

    public void Rename(string listId, string name)
    {
        if (listId == FavoritesId || !_lists.TryGetValue(listId, out var row) || row.Deleted)
        {
            return;
        }

        var clean = CleanName(name, row.Name);
        if (clean == row.Name)
        {
            return;
        }

        row.Name = clean;
        row.UpdatedAt = Tick();
        row.Dirty = true;
        Changed?.Invoke();
    }

    /// <summary>Deletes a list of the player's (FAVORITES stays). Its songs go with it.</summary>
    public void DeleteList(string listId)
    {
        if (listId == FavoritesId || !_lists.TryGetValue(listId, out var row) || row.Deleted)
        {
            return;
        }

        row.Deleted = true;
        row.UpdatedAt = Tick();
        row.Dirty = true;
        Changed?.Invoke();
    }

    private bool ListLive(string listId) => listId == FavoritesId || (_lists.TryGetValue(listId, out var l) && !l.Deleted);

    private static string CleanName(string name, string fallback)
    {
        var s = string.Join(' ', (name ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (s.Length == 0)
        {
            return fallback;
        }

        return s.Length > MaxNameLength ? s[..MaxNameLength].TrimEnd() : s;
    }

    /// <summary>Now, but always after the last change made here, so two quick changes keep their order.</summary>
    private DateTime Tick()
    {
        var t = _now();
        t = new DateTime(t.Ticks - t.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
        if (t <= _last)
        {
            t = _last.AddMilliseconds(1);
        }

        _last = t;
        return t;
    }

    // --- Sync -----------------------------------------------------------------

    /// <summary>
    /// Another account signed in on this PC (or the first one): start from the server's beginning, and send everything
    /// here, so what was made signed out joins the account.
    /// </summary>
    public void BeginAccount(string username)
    {
        if (string.Equals(SyncedUser, username, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        SyncedUser = username;
        Rev = 0;
        foreach (var l in _lists.Values)
        {
            l.Dirty = true;
        }

        foreach (var i in _items.Values)
        {
            i.Dirty = true;
        }
    }

    /// <summary>Most songs sent in one sync: the server reads a few MB at most, so a big first sync goes in rounds.</summary>
    public const int MaxItemsPerSync = 1000;

    /// <summary>
    /// What to send: every list changed here since the server last took it, and up to <paramref name="maxItems"/> of the
    /// changed songs (oldest change first; the rest go next round, as <see cref="HasChanges"/> stays true).
    /// </summary>
    public SyncBatch Pending(int maxItems = MaxItemsPerSync) => new(
        Rev,
        _lists.Values.Where(l => l.Dirty).Select(l => new ListChange(l.Id, l.Name, l.UpdatedAt, l.Deleted)).ToList(),
        _items.Values.Where(i => i.Dirty).OrderBy(i => i.UpdatedAt).Take(maxItems)
            .Select(i => new ItemChange(i.ListId, i.Key, i.Title, i.Artist, i.AddedAt, i.UpdatedAt, i.Deleted)).ToList());

    /// <summary>
    /// The server's answer to <paramref name="sent"/>: rows sent and unchanged since are no longer pending, and the
    /// server's rows merge in, the later change winning. True when anything here changed.
    /// </summary>
    public bool Apply(SyncBatch sent, SyncBatch answer)
    {
        foreach (var l in sent.Lists)
        {
            if (_lists.TryGetValue(l.Id, out var row) && row.UpdatedAt == l.UpdatedAt)
            {
                row.Dirty = false;
            }
        }

        foreach (var i in sent.Items)
        {
            if (_items.TryGetValue((i.List, i.Key), out var row) && row.UpdatedAt == i.UpdatedAt)
            {
                row.Dirty = false;
            }
        }

        var changed = false;
        foreach (var l in answer.Lists)
        {
            if (l.Id == FavoritesId)
            {
                continue; // always there, named by the game
            }

            if (_lists.TryGetValue(l.Id, out var row) && row.UpdatedAt >= l.UpdatedAt)
            {
                continue;
            }

            _lists[l.Id] = new ListRow { Id = l.Id, Name = CleanName(l.Name, "MY LIST"), UpdatedAt = l.UpdatedAt, Deleted = l.Deleted };
            changed = true;
        }

        foreach (var i in answer.Items)
        {
            if (_items.TryGetValue((i.List, i.Key), out var row) && row.UpdatedAt >= i.UpdatedAt)
            {
                continue;
            }

            _items[(i.List, i.Key)] = new ItemRow
            {
                ListId = i.List, Key = i.Key, Title = i.Title, Artist = i.Artist, AddedAt = i.AddedAt, UpdatedAt = i.UpdatedAt, Deleted = i.Deleted,
            };
            changed = true;
        }

        Rev = Math.Max(Rev, answer.Rev);
        return changed;
    }

    // --- File -----------------------------------------------------------------

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public string ToJson() => JsonSerializer.Serialize(new FileShape
    {
        Version = 1,
        Rev = Rev,
        SyncedUser = SyncedUser,
        Lists = _lists.Values.OrderBy(l => l.Id, StringComparer.Ordinal).ToList(),
        Items = _items.Values.OrderBy(i => i.ListId, StringComparer.Ordinal).ThenBy(i => i.Key, StringComparer.Ordinal).ToList(),
    }, Json);

    public static Songlists FromJson(string json, Func<DateTime>? now = null)
    {
        var s = new Songlists(now);
        var f = JsonSerializer.Deserialize<FileShape>(json, Json);
        if (f == null)
        {
            return s;
        }

        s.Rev = f.Rev;
        s.SyncedUser = f.SyncedUser ?? "";
        foreach (var l in f.Lists ?? new())
        {
            if (l.Id.Length > 0 && l.Id != FavoritesId)
            {
                s._lists[l.Id] = l;
                s._last = l.UpdatedAt > s._last ? l.UpdatedAt : s._last;
            }
        }

        foreach (var i in f.Items ?? new())
        {
            if (i.Key.Length > 0 && i.ListId.Length > 0)
            {
                s._items[(i.ListId, i.Key)] = i;
                s._last = i.UpdatedAt > s._last ? i.UpdatedAt : s._last;
            }
        }

        return s;
    }

    /// <summary>The file, or empty lists when there's none (or it can't be read).</summary>
    public static Songlists Load(string path, Func<DateTime>? now = null)
    {
        try
        {
            return File.Exists(path) ? FromJson(File.ReadAllText(path), now) : new Songlists(now);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Songlists(now);
        }
    }

    /// <summary>Written to a .part file first, then moved, so a crash never leaves half a file.</summary>
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var part = path + ".part";
        File.WriteAllText(part, ToJson(), new UTF8Encoding(false));
        File.Move(part, path, overwrite: true);
    }

    private sealed class FileShape
    {
        public int Version { get; set; }
        public long Rev { get; set; }
        public string? SyncedUser { get; set; }
        public List<ListRow>? Lists { get; set; }
        public List<ItemRow>? Items { get; set; }
    }

    private sealed class ListRow
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public DateTime UpdatedAt { get; set; }
        public bool Deleted { get; set; }
        public bool Dirty { get; set; }
    }

    private sealed class ItemRow
    {
        public string ListId { get; set; } = "";
        public string Key { get; set; } = "";
        public string Title { get; set; } = "";
        public string Artist { get; set; } = "";
        public DateTime AddedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public bool Deleted { get; set; }
        public bool Dirty { get; set; }
    }
}

/// <summary>A song as a list keeps it: its track key, and the title and artist to show.</summary>
public sealed record SongRef(string Key, string Title, string Artist);

public sealed record ListChange(string Id, string Name, DateTime UpdatedAt, bool Deleted);

public sealed record ItemChange(string List, string Key, string Title, string Artist, DateTime AddedAt, DateTime UpdatedAt, bool Deleted);

/// <summary>One side of a sync: the changes, and the server change counter they go with.</summary>
public sealed record SyncBatch(long Rev, IReadOnlyList<ListChange> Lists, IReadOnlyList<ItemChange> Items);
