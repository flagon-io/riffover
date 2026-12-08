using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Riffover.Explore;

/// <summary>One source the player has, as saved in settings.json ("sources").</summary>
public sealed class SourceConfig
{
    /// <summary>The base URL, normalized by <see cref="SourceUrl.TryNormalize"/>.</summary>
    public string Url { get; set; } = "";

    /// <summary>The name from its manifest when it was added (shown until a fresh manifest arrives).</summary>
    public string Name { get; set; } = "";

    public bool Enabled { get; set; } = true;

    /// <summary>Riffover's own source: preinstalled, can be turned off, never removed.</summary>
    public bool Official { get; set; }

    /// <summary>Added in Settings with a local address (this PC or the home network): allowed to use http and private addresses.</summary>
    public bool Local { get; set; }

    public DateTime AddedAt { get; set; }

    /// <summary>
    /// The username of someone the player follows whose share this is, shown in EXPLORE while their PC is on. Never
    /// saved: it comes from riffover.com each session (Main.Share.cs).
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string FollowedFrom { get; set; } = "";

    /// <summary>A short stable id for caches and install folders: the first 8 hex of the URL's SHA-1.</summary>
    public string Key => SourceList.KeyOf(Url);
}

/// <summary>The player's sources: Riffover's preinstalled, plus any they add (Settings → EXPLORE SOURCES or a riffover://add-source link).</summary>
public static class SourceList
{
    public const string OfficialUrl = "https://api.riffover.com/explore";
    public const string OfficialName = "Riffover";
    public const int MaxSources = 16;

    public static string KeyOf(string url) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url)))[..8].ToLowerInvariant();

    public static SourceConfig Official() => new() { Url = OfficialUrl, Name = OfficialName, Enabled = true, Official = true };

    public static List<SourceConfig> Defaults() => new() { Official() };

    /// <summary>
    /// Settings as read from disk, made sane: Riffover's source is always there (first, restorable), entries
    /// with addresses that no longer pass the checks are dropped, duplicates go, and the list is capped.
    /// </summary>
    public static List<SourceConfig> Sanitize(IEnumerable<SourceConfig>? saved)
    {
        var list = new List<SourceConfig>();
        var official = saved?.FirstOrDefault(s => s != null && (s.Official || s.Url == OfficialUrl));
        list.Add(new SourceConfig { Url = OfficialUrl, Name = OfficialName, Official = true, Enabled = official?.Enabled ?? true, AddedAt = official?.AddedAt ?? default });
        foreach (var s in saved ?? Enumerable.Empty<SourceConfig>())
        {
            if (s == null || s.Official || s.Url == OfficialUrl || list.Count >= MaxSources)
            {
                continue;
            }

            if (!SourceUrl.TryNormalize(s.Url, s.Local, out var url, out var local, out _) || list.Any(x => x.Url == url))
            {
                continue;
            }

            list.Add(new SourceConfig
            {
                Url = url,
                Name = SourceProtocol.Clip(SourceProtocol.Clean(s.Name), SourceProtocol.MaxNameLength) is { Length: > 0 } n ? n : HostOf(url),
                Enabled = s.Enabled,
                Local = local,
                AddedAt = s.AddedAt,
            });
        }

        return list;
    }

    /// <summary>Adds a source (already validated and its manifest read). False with a reason when it can't.</summary>
    public static bool TryAdd(List<SourceConfig> list, string url, string name, bool local, out string error)
    {
        error = "";
        if (list.Any(s => s.Url == url))
        {
            error = "You already have that source.";
            return false;
        }

        if (list.Count >= MaxSources)
        {
            error = $"You can have up to {MaxSources} sources. Remove one first.";
            return false;
        }

        list.Add(new SourceConfig { Url = url, Name = name, Enabled = true, Local = local, AddedAt = DateTime.UtcNow });
        return true;
    }

    /// <summary>Removes a source the player added. Riffover's own is only ever turned off.</summary>
    public static bool Remove(List<SourceConfig> list, string url) => list.RemoveAll(s => s.Url == url && !s.Official) > 0;

    public static string HostOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url;
}
