using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Riffover.Explore;

namespace Riffover.Platform;

/// <summary>What a riffover:// link points at.</summary>
public enum DeepLinkKind
{
    /// <summary>A song in the free song catalog: riffover://song/&lt;catalog id&gt;.</summary>
    Song,

    /// <summary>An approved community upload on Riffover Explore on the website: riffover://community/&lt;submission id&gt;.</summary>
    Community,

    /// <summary>
    /// Add a source to Explore: riffover://add-source?url=&lt;percent-encoded https base URL&gt;. <see cref="DeepLink.Id"/>
    /// holds the normalized URL. It only ever opens a confirm screen.
    /// </summary>
    AddSource,

    /// <summary>Join a friend's online room: riffover://room/K7Q-2MX (the dash is optional). <see cref="DeepLink.Id"/> holds the six characters.</summary>
    Room,
}

/// <summary>
/// A riffover:// link, as the website's "Open in Riffover" button makes them. Links arrive from the
/// browser on the command line (or from a second copy of the game, see <see cref="SingleInstance"/>),
/// so they're untrusted: <see cref="TryParse"/> accepts exactly the shapes below and nothing else.
///
///   riffover://song/muldjord-armygeddon
///   riffover://community/3f1c2a4e-9b8d-4c7e-a1f2-0d9e8c7b6a51
///   riffover://room/K7Q-2MX
///
/// A single trailing slash is tolerated (some browsers add one); a query, fragment, user info, port,
/// percent-escapes, whitespace inside or anything non-ASCII is not.
///
/// One more shape, for adding an Explore source: riffover://add-source?url=https%3A%2F%2Fcharts.example.com.
/// Its only query parameter is url, decoded once and checked like a typed source address, except that a link
/// can never add a local (private-address or plain http) source.
/// </summary>
public sealed record DeepLink(DeepLinkKind Kind, string Id)
{
    public const string Scheme = "riffover";

    /// <summary>Longest link accepted: room for an add-source link with a fully escaped 512-character address.</summary>
    public const int MaxLength = 1600;

    /// <summary>Longest song or community link (much shorter than add-source).</summary>
    private const int MaxSongLinkLength = 128;

    private const string AddSourcePrefix = Scheme + "://add-source?url=";

    /// <summary>Catalog ids, as catalog.json allows them (CatalogIndex's SafeId).</summary>
    private static readonly Regex SongId = new("^[a-z0-9][a-z0-9-]{0,63}$", RegexOptions.CultureInvariant);

    /// <summary>Room codes: six of the relay's characters (no 0, 1, I, L or O), with an optional dash after the third.</summary>
    private static readonly Regex RoomCode = new("^[2-9A-HJKMNP-Z]{3}-?[2-9A-HJKMNP-Z]{3}$", RegexOptions.CultureInvariant);

    /// <summary>Submission ids are UUIDs.</summary>
    private static readonly Regex Uuid = new("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", RegexOptions.CultureInvariant);

    /// <summary>Id of a community song once it's in the game's song list and on disk (user://songs/community-&lt;uuid&gt;).</summary>
    public string CatalogId => Kind == DeepLinkKind.Community ? CommunityPrefix + Id : Id;

    public const string CommunityPrefix = "community-";

    public override string ToString() => Kind switch
    {
        DeepLinkKind.AddSource => AddSourcePrefix + Uri.EscapeDataString(Id),
        DeepLinkKind.Room => $"{Scheme}://room/{Id}",
        DeepLinkKind.Song => $"{Scheme}://song/{Id}",
        _ => $"{Scheme}://community/{Id}",
    };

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

        if (s.StartsWith(AddSourcePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return TryParseAddSource(s[AddSourcePrefix.Length..], out link);
        }

        const string prefix = Scheme + "://";
        if (!s.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || s.Length > MaxSongLinkLength)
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
            case "room" when RoomCode.IsMatch(id.ToUpperInvariant()):
                link = new DeepLink(DeepLinkKind.Room, id.ToUpperInvariant().Replace("-", ""));
                return true;
            default:
                return false;
        }
    }

    private static bool TryParseAddSource(string encoded, out DeepLink link)
    {
        link = null!;
        if (encoded.EndsWith('/'))
        {
            encoded = encoded[..^1]; // a browser's trailing slash
        }

        // Exactly one parameter: no other "&name=" or fragment after it (an escaped "&" inside the URL is "%26").
        if (encoded.Length == 0 || encoded.Contains('&') || encoded.Contains('#') || encoded.Contains('?'))
        {
            return false;
        }

        string url;
        try
        {
            url = Uri.UnescapeDataString(encoded);
        }
        catch (UriFormatException)
        {
            return false;
        }

        if (!SourceUrl.TryNormalize(url, allowLocal: false, out var normalized, out _, out _))
        {
            return false;
        }

        link = new DeepLink(DeepLinkKind.AddSource, normalized);
        return true;
    }

    /// <summary>
    /// The first valid link among command-line arguments, if any. Windows and Linux pass it as its own argument; on macOS,
    /// Godot turns the open-URL Apple event into <c>--uri="riffover://…"</c> (quotes included), at launch and for the new
    /// copy it starts when the game is already running (which hands the link over, as on the others).
    /// </summary>
    public static DeepLink? FindIn(IEnumerable<string> args)
    {
        foreach (var arg in args)
        {
            var a = arg.StartsWith("--uri=", StringComparison.Ordinal) ? arg["--uri=".Length..].Trim().Trim('"') : arg;
            if (TryParse(a, out var link))
            {
                return link;
            }
        }

        return null;
    }
}
