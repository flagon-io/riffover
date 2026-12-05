using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Riffover.Platform;

/// <summary>What a riffover:// link points at.</summary>
public enum DeepLinkKind
{
    /// <summary>A song in the free song catalog: riffover://song/&lt;catalog id&gt;.</summary>
    Song,

    /// <summary>An approved community upload on Riffover Discover on the website: riffover://community/&lt;submission id&gt;.</summary>
    Community,
}

/// <summary>
/// A riffover:// link, as the website's "Open in Riffover" button makes them. Links arrive from the
/// browser on the command line (or from a second copy of the game, see <see cref="SingleInstance"/>),
/// so they're untrusted: <see cref="TryParse"/> accepts exactly the two shapes below and nothing else.
///
///   riffover://song/muldjord-armygeddon
///   riffover://community/3f1c2a4e-9b8d-4c7e-a1f2-0d9e8c7b6a51
///
/// A single trailing slash is tolerated (some browsers add one); a query, fragment, user info, port,
/// percent-escapes, whitespace inside or anything non-ASCII is not.
/// </summary>
public sealed record DeepLink(DeepLinkKind Kind, string Id)
{
    public const string Scheme = "riffover";

    /// <summary>Longest link accepted, well over the longest valid one.</summary>
    public const int MaxLength = 128;

    /// <summary>Catalog ids, as catalog.json allows them (CatalogIndex's SafeId).</summary>
    private static readonly Regex SongId = new("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant);

    /// <summary>Submission ids are UUIDs.</summary>
    private static readonly Regex Uuid = new("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", RegexOptions.CultureInvariant);

    /// <summary>Id of a community song once it's in the game's song list and on disk (user://songs/community-&lt;uuid&gt;).</summary>
    public string CatalogId => Kind == DeepLinkKind.Community ? CommunityPrefix + Id : Id;

    public const string CommunityPrefix = "community-";

    public override string ToString() => $"{Scheme}://{(Kind == DeepLinkKind.Song ? "song" : "community")}/{Id}";

    public static bool TryParse(string? text, out DeepLink link)
    {
        link = null!;
        if (text == null)
        {
            return false;
        }

        // Windows may hand the argument over with surrounding whitespace; nothing else is trimmed.
        var s = text.Trim();
        if (s.Length == 0 || s.Length > MaxLength)
        {
            return false;
        }

        foreach (var c in s)
        {
            if (c <= ' ' || c > '~')
            {
                return false;
            }
        }

        const string prefix = Scheme + "://";
        if (!s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = s[prefix.Length..];
        if (rest.EndsWith('/'))
        {
            rest = rest[..^1];
        }

        var parts = rest.Split('/');
        if (parts.Length != 2)
        {
            return false;
        }

        var kind = parts[0].ToLowerInvariant();
        var id = parts[1];
        switch (kind)
        {
            case "song" when SongId.IsMatch(id) && !id.StartsWith(CommunityPrefix, StringComparison.Ordinal):
                link = new DeepLink(DeepLinkKind.Song, id);
                return true;
            case "community" when Uuid.IsMatch(id.ToLowerInvariant()):
                link = new DeepLink(DeepLinkKind.Community, id.ToLowerInvariant());
                return true;
            default:
                return false;
        }
    }

    /// <summary>The first valid link among command-line arguments, if any (the OS passes it as its own argument).</summary>
    public static DeepLink? FindIn(IEnumerable<string> args)
    {
        foreach (var a in args)
        {
            if (TryParse(a, out var link))
            {
                return link;
            }
        }

        return null;
    }
}
