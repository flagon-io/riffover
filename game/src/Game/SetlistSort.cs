using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Riffover.Game;

/// <summary>What the setlist can be sorted on, in the order SORT SONGS lists them.</summary>
public enum SongSort
{
    Artist,
    Title,
    Pack,
    Album,
    Difficulty,
    Best,
    Played,
    Added,
    Length,
    Year,
    Genre,
}

/// <summary>What sorting needs to know about a song. Unknown text is "", unknown numbers are 0.</summary>
/// <param name="NotesPerSec">On the player's instrument at its hardest standard difficulty; null without that part.</param>
/// <param name="Accuracy">Of the player's best on that instrument, or null when it hasn't been played.</param>
public readonly record struct SortSong(
    string Title,
    string Artist,
    string Album = "",
    string Pack = "",
    string Genre = "",
    int Year = 0,
    int Track = 0,
    double LengthSec = 0,
    double? NotesPerSec = null,
    int? Accuracy = null,
    bool FullCombo = false,
    DateTime Added = default,
    DateTime? Played = null);

/// <summary>
/// The setlist's order. Every sort puts its songs in named groups (a letter, a pack, "1970s"…), shown as headers and
/// jumped between, and every tie falls back to artist, then title, so the same library always lists the same way.
/// Names sort the way people look for them: without a leading The, A or An, without punctuation, accents or case, and
/// with numbers by value. Songs a sort knows nothing about (no year, never played) go last.
/// Engine-free; the setlist itself is in Main.Sort.cs.
/// </summary>
public static class SetlistSort
{
    public const string Symbols = "#";

    public static string Label(SongSort sort) => sort switch
    {
        SongSort.Title => "SONG TITLE",
        SongSort.Pack => "PACK",
        SongSort.Album => "ALBUM",
        SongSort.Difficulty => "DIFFICULTY",
        SongSort.Best => "YOUR BEST",
        SongSort.Played => "LAST PLAYED",
        SongSort.Added => "ADDED",
        SongSort.Length => "LENGTH",
        SongSort.Year => "YEAR",
        SongSort.Genre => "GENRE",
        _ => "ARTIST",
    };

    /// <summary>Which way round the sort runs, in words.</summary>
    public static string Direction(SongSort sort, bool reversed) => sort switch
    {
        SongSort.Difficulty => reversed ? "HARDEST FIRST" : "EASIEST FIRST",
        SongSort.Best => reversed ? "NEEDS WORK FIRST" : "BEST FIRST",
        SongSort.Played => reversed ? "LONGEST AGO FIRST" : "LATEST FIRST",
        SongSort.Added => reversed ? "OLDEST FIRST" : "NEWEST FIRST",
        SongSort.Length => reversed ? "LONGEST FIRST" : "SHORTEST FIRST",
        SongSort.Year => reversed ? "NEWEST FIRST" : "OLDEST FIRST",
        _ => reversed ? "Z TO A" : "A TO Z",
    };

    /// <summary>Where a song goes: its group's name, then text or a number to order by. Missing: the sort knows nothing about it.</summary>
    private readonly record struct Place(string Group, bool Missing, string Text, double Number);

    /// <summary>The songs in order, each with its group. <paramref name="now"/> is local time, for TODAY and THIS WEEK.</summary>
    /// <param name="partLess">The group for songs without the player's part: "NO DRUMS".</param>
    /// <param name="paceScale">What one note a second counts for on the player's instrument (a sung note is worth several).</param>
    public static List<(T Song, string Group)> Order<T>(IEnumerable<T> songs, Func<T, SortSong> facts, SongSort sort, bool reversed, DateTime now,
        string partLess = "PART NOT CHARTED", double paceScale = 1)
    {
        var rows = songs.Select(s =>
        {
            var f = facts(s);
            var (artist, title) = (Key(f.Artist), Key(f.Title));
            return (Song: s, At: PlaceOf(f, sort, artist, title, now, partLess, paceScale), Artist: artist, Title: title, f.Track);
        }).ToList();

        // Turned round, "longest ago" and "needs work" start with the songs never played; an unknown year still goes last.
        var missingFirst = reversed && (sort is SongSort.Played or SongSort.Best);
        var sign = reversed ? -1 : 1;
        rows.Sort((a, b) =>
        {
            var c = a.At.Missing.CompareTo(b.At.Missing) * (missingFirst ? -1 : 1);
            c = c != 0 ? c : a.At.Number.CompareTo(b.At.Number) * sign;
            c = c != 0 ? c : string.CompareOrdinal(a.At.Text, b.At.Text) * sign;
            c = c != 0 || sort != SongSort.Album ? c : string.CompareOrdinal(a.Artist, b.Artist);
            c = c != 0 || sort != SongSort.Album ? c : (a.Track <= 0 ? int.MaxValue : a.Track).CompareTo(b.Track <= 0 ? int.MaxValue : b.Track);
            c = c != 0 ? c : string.CompareOrdinal(a.Artist, b.Artist);
            return c != 0 ? c : string.CompareOrdinal(a.Title, b.Title);
        });

        // Two spellings of one group ("Nu Metal", "Nu-Metal") sort together, so they share the first one's header.
        var result = new List<(T, string)>(rows.Count);
        string group = "", key = "";
        for (var i = 0; i < rows.Count; i++)
        {
            var next = Key(rows[i].At.Group, article: false);
            if (i == 0 || next != key)
            {
                (group, key) = (rows[i].At.Group, next);
            }

            result.Add((rows[i].Song, group));
        }

        return result;
    }

    private static Place PlaceOf(SortSong f, SongSort sort, string artist, string title, DateTime now, string partLess, double paceScale)
    {
        Place Text(string key, string group, string none) => key.Length == 0 ? new(none, true, "", 0) : new(group, false, key, 0);
        switch (sort)
        {
            case SongSort.Title:
                return Text(title, Letter(title), Symbols);
            case SongSort.Pack:
                return Text(Key(f.Pack), f.Pack.ToUpperInvariant(), "NO PACK");
            case SongSort.Album:
                var album = Key(f.Album);
                return Text(album, Letter(album), "NO ALBUM");
            case SongSort.Genre:
                var genre = GenreName(f.Genre);
                return Text(Key(genre), genre.ToUpperInvariant(), "NO GENRE");
            case SongSort.Year:
                return f.Year <= 0 ? new("NO YEAR", true, "", 0) : new($"{f.Year / 10 * 10}s", false, "", f.Year);
            case SongSort.Length:
                var length = Math.Round(f.LengthSec); // grouped by what it's sorted by, or a group comes round twice
                return f.LengthSec <= 0 ? new("LENGTH UNKNOWN", true, "", 0) : new(LengthGroup(length), false, "", length);
            case SongSort.Difficulty:
                var scaled = Math.Round((f.NotesPerSec ?? 0) * paceScale, 1);
                return f.NotesPerSec is not { } pace ? new(partLess, true, "", 0)
                    : pace <= 0 ? new("LENGTH UNKNOWN", true, "", 0)
                    : new(PaceGroup(scaled), false, "", scaled);
            case SongSort.Best:
                return f.Accuracy is not { } pct ? new("NOT PLAYED YET", true, "", 0)
                    : new(BestGroup(pct, f.FullCombo), false, "", f.FullCombo ? -101 : -pct);
            case SongSort.Played:
                return f.Played is not { } played ? new("NOT PLAYED YET", true, "", 0) : new(When(played, now), false, "", -played.Ticks);
            case SongSort.Added:
                // By the day: a pack added in one go stays in artist order.
                return new(When(f.Added, now), false, "", -f.Added.Date.Ticks);
            default:
                return Text(artist, Letter(artist), Symbols);
        }
    }

    // --- Names -------------------------------------------------------------------

    private static readonly string[] Articles = { "THE ", "A ", "AN " };

    /// <summary>
    /// A name as it sorts: "The Black Keys" → BLACK KEYS, "AC/DC" → ACDC, "Mötley Crüe" → MOTLEY CRUE. Numbers are padded
    /// so 3 Doors Down comes before 30 Seconds to Mars and 311, and anything not starting with a letter goes after Z.
    /// </summary>
    public static string Key(string name, bool article = true)
    {
        var plain = Plain(name);
        if (article && Articles.FirstOrDefault(x => plain.StartsWith(x, StringComparison.Ordinal)) is { } lead && plain.Length > lead.Length)
        {
            plain = plain[lead.Length..];
        }

        if (plain.Length == 0)
        {
            plain = name.Trim(); // all symbols, like the band !!!
            return plain.Length == 0 ? "" : "~~" + plain;
        }

        var sb = new StringBuilder(plain.Length + 8);
        if (plain[0] is < 'A' or > 'Z')
        {
            sb.Append('~'); // after Z
        }

        for (var i = 0; i < plain.Length;)
        {
            if (!char.IsAsciiDigit(plain[i]))
            {
                sb.Append(plain[i++]);
                continue;
            }

            var from = i;
            while (i < plain.Length && char.IsAsciiDigit(plain[i]))
            {
                i++;
            }

            sb.Append(plain[from..i].TrimStart('0').PadLeft(8, '0'));
        }

        return sb.ToString();
    }

    /// <summary>A name with only its letters, digits and single spaces, in capitals and without accents: also what a search compares.</summary>
    public static string Plain(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var c in name.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToUpperInvariant(c) switch
                {
                    'Ø' => "O", 'Æ' => "AE", 'Œ' => "OE", 'Ł' => "L", 'Đ' or 'Ð' => "D", 'ß' => "SS", 'Þ' => "TH", var u => u.ToString(),
                });
            }
            else if (c == '&')
            {
                sb.Append(" AND ");
            }
            else if (c == '$')
            {
                sb.Append('S');
            }
            else if (char.IsWhiteSpace(c) || c is '-' or '–' or '—' or '_')
            {
                sb.Append(' ');
            }
        }

        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static string Letter(string key) => key.Length > 0 && key[0] is >= 'A' and <= 'Z' ? key[..1] : Symbols;

    /// <summary>One name per genre where song files write it several ways.</summary>
    private static string GenreName(string genre) => Plain(genre) switch
    {
        "PROG" or "PROG ROCK" or "PROGRESSIVE" => "Progressive Rock",
        "ALT ROCK" or "ALTERNATIVE ROCK" or "ALTERNATIVE" => "Alternative",
        "GRUNGE ROCK" => "Grunge",
        "PUNK ROCK" => "Punk",
        "HEAVY METAL" => "Metal",
        "HIPHOP" => "Hip Hop",
        "OTHER" or "UNKNOWN" or "UNKNOWN GENRE" or "NONE" => "",
        _ => genre.Trim(),
    };

    // --- Numbers and dates -------------------------------------------------------

    private static string LengthGroup(double seconds) => seconds switch
    {
        < 120 => "UNDER 2 MINUTES",
        < 180 => "2 TO 3 MINUTES",
        < 240 => "3 TO 4 MINUTES",
        < 300 => "4 TO 5 MINUTES",
        < 420 => "5 TO 7 MINUTES",
        _ => "7 MINUTES AND UP",
    };

    /// <summary>By the pace of its notes, measured the same way for every song: charters' own ratings don't agree between packs.</summary>
    private static string PaceGroup(double notesPerSec) => Math.Round(notesPerSec, 1) switch
    {
        < 3 => "LAID BACK",
        < 4.5 => "STEADY",
        < 6 => "BUSY",
        < 7.5 => "FAST",
        _ => "RELENTLESS",
    };

    private static string BestGroup(int accuracy, bool fullCombo) => fullCombo ? "FULL COMBO" : accuracy switch
    {
        >= 95 => "95% AND UP",
        >= 90 => "90% AND UP",
        >= 80 => "80% AND UP",
        >= 60 => "60% AND UP",
        _ => "UNDER 60%",
    };

    private static string When(DateTime at, DateTime now)
    {
        var days = (now.Date - at.Date).TotalDays;
        return days <= 0 ? "TODAY"
            : days <= 1 ? "YESTERDAY"
            : days < 7 ? "THE LAST WEEK"
            : days < 31 ? "THE LAST MONTH"
            : at.ToString("MMMM yyyy", CultureInfo.InvariantCulture).ToUpperInvariant();
    }

    // --- Search --------------------------------------------------------------------

    /// <summary>
    /// The songs a search finds: every word in the title or artist, however it's written ("acdc", "motley crue"). When
    /// none has them all, the album, pack, genre and year count too.
    /// </summary>
    public static List<T> Search<T>(IReadOnlyList<T> songs, Func<T, SortSong> facts, string query)
    {
        var words = Plain(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return query.Trim().Length == 0 ? songs.ToList() : songs.Where(s => facts(s) is var f && (f.Title + " " + f.Artist).Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        }

        List<T> With(Func<SortSong, string> text) => songs.Where(s =>
        {
            var plain = Plain(text(facts(s)));
            var tight = plain.Replace(" ", "");
            return words.All(w => plain.Contains(w, StringComparison.Ordinal) || tight.Contains(w, StringComparison.Ordinal));
        }).ToList();

        var named = With(f => f.Title + " " + f.Artist);
        return named.Count > 0 ? named : With(f => $"{f.Title} {f.Artist} {f.Album} {f.Pack} {f.Genre} {(f.Year > 0 ? f.Year : "")}");
    }
}

/// <summary>
/// Which songs are on screen when some have a group's header over them. The first row always shows its group, so you
/// always know where you are.
/// </summary>
public static class SetlistWindow
{
    public const float RowHeight = 62;
    public const float HeaderHeight = 34;
    public const float Height = 470;

    /// <summary>Whether the song at <paramref name="i"/> has a header over it, in a window that starts at <paramref name="top"/>.</summary>
    public static bool HasHeader(IReadOnlyList<string> groups, int top, int i) => i == top || groups[i] != groups[i - 1];

    /// <summary>How many whole songs fit from <paramref name="top"/>.</summary>
    public static int Fits(IReadOnlyList<string> groups, int top)
    {
        var y = 0f;
        var i = top;
        for (; i < groups.Count; i++)
        {
            y += RowHeight + (HasHeader(groups, top, i) ? HeaderHeight : 0);
            if (y > Height)
            {
                break;
            }
        }

        return i - top;
    }

    /// <summary>The last top that makes sense: the list ends at the bottom of the window.</summary>
    public static int LastTop(IReadOnlyList<string> groups)
    {
        var top = Math.Max(0, groups.Count - 1);
        while (top > 0 && top - 1 + Fits(groups, top - 1) >= groups.Count)
        {
            top--;
        }

        return top;
    }

    /// <summary>The window's top moved as little as it takes to show the whole selected song.</summary>
    public static int Keep(IReadOnlyList<string> groups, int top, int selected)
    {
        top = Math.Clamp(Math.Min(top, selected), 0, LastTop(groups));
        while (top < selected && selected >= top + Fits(groups, top))
        {
            top++;
        }

        return top;
    }

    /// <summary>
    /// The first song of the next group, or going up of this one, or of the one before when already at its start. In a
    /// list that's all one group, the last or first song.
    /// </summary>
    public static int Jump(IReadOnlyList<string> groups, int at, int dir)
    {
        if (groups.Count == 0)
        {
            return 0;
        }

        at = Math.Clamp(at, 0, groups.Count - 1);
        if (dir > 0)
        {
            var next = at;
            while (next < groups.Count && groups[next] == groups[at])
            {
                next++;
            }

            return Math.Min(next, groups.Count - 1);
        }

        var to = at > 0 && groups[at - 1] != groups[at] ? at - 1 : at;
        while (to > 0 && groups[to - 1] == groups[to])
        {
            to--;
        }

        return to;
    }
}
