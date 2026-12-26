using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// The setlist's order (the rules are in <see cref="SetlistSort"/>). SORT SONGS is a dialog over the setlist (Tab, Start
/// on a guitar, the SORT button, or the LISTS panel): picking a row sorts by it, ◀ ▶ turns it round, and the choice is
/// kept. Songs come in groups with a header each, and holding the strum bar (or Ctrl with ↑ ↓) jumps between them.
/// </summary>
public partial class Main
{
    private bool _sortOpen;

    /// <summary>Each song's group in <see cref="_filtered"/>, in the same order.</summary>
    private List<string> _setGroups = new();

    private Dictionary<string, int> _groupCounts = new();

    private void SortSetlist(IEnumerable<SongEntry> songs)
    {
        var facts = new Dictionary<SongEntry, SortSong>(ReferenceEqualityComparer.Instance);
        SortSong Facts(SongEntry s) => facts.TryGetValue(s, out var f) ? f : facts[s] = SortFacts(s);
        var found = SetlistSort.Search(songs.ToList(), Facts, _query);
        var part = Instruments.Info(MyPart.Instrument).Name.ToUpperInvariant();
        var sorted = SetlistSort.Order(found, Facts, _settings.SongSort, _settings.SongSortReversed, DateTime.Now,
            $"NO {part}", MyPart.Instrument == Instrument.Vocals ? 2.5 : 1);
        _filtered = sorted.Select(x => x.Song).ToList();
        _setGroups = sorted.Select(x => x.Group).ToList();
        _groupCounts = _setGroups.GroupBy(g => g).ToDictionary(g => g.Key, g => g.Count());
    }

    private SortSong SortFacts(SongEntry s)
    {
        var best = _scores.Top(s.TrackKey, MyPart.Instrument)?.Best;
        return new SortSong(s.Title, s.Artist, s.Provenance?.Source.Album ?? "", PackOf(s), s.Genre, s.Year, s.Track, s.LengthSec,
            Pace(s, MyPart.Instrument), best?.AccuracyPct, best?.FullCombo ?? false, s.LearnedAt.ToLocalTime(), _scores.LastPlayed(s.TrackKey)?.ToLocalTime());
    }

    /// <summary>Notes a second at the hardest standard difficulty the part has (0 when the length isn't known); null without the part, or with one that's only there for show (a note or two).</summary>
    private static double? Pace(SongEntry s, Instrument instrument)
    {
        var notes = s.NotesFor(instrument).Take((int)Difficulty.Expert + 1).LastOrDefault(n => n > 0);
        return notes < 10 ? null : s.LengthSec > 0 ? notes / s.LengthSec : 0;
    }

    /// <summary>
    /// The pack a song came in: the folders between the player's songs folder and the song ("Guitar Hero · Bonus"), or the
    /// songs folder itself when the song sits right in it. Songs that didn't come in a pack go by where they're from.
    /// </summary>
    private string PackOf(SongEntry s)
    {
        if (s.Provenance?.ImportedFrom is not { } from || IsUnder(from, ExploreDir) || ChartLibrary.IsOwn(from))
        {
            return CatalogSongFor(s.TrackKey) != null ? "Free songs" : s.Imported ? "From Explore" : "Charted here";
        }

        var dir = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(from)) ?? "";
        var root = _settings.SongFolders.Where(r => IsUnder(from, r)).OrderByDescending(r => r.Length).FirstOrDefault();
        return SongPack.Name(root ?? dir, dir);
    }

    private void SetSort(SongSort sort, bool reversed)
    {
        (_settings.SongSort, _settings.SongSortReversed) = (sort, reversed);
        _settings.Save();
        RefilterSetlist();
        _setTop = 0;
        KeepSelectionVisible();
    }

    private void OpenSort()
    {
        if (!SongsShown)
        {
            return;
        }

        _crowd.MenuConfirm();
        _sortOpen = true;
        _menuSel[Phase.Setlist] = SortId(_settings.SongSort);
        _entries = BuildEntries(_bridge.Current); // now, not next frame: a second press in this one lands on the dialog
    }

    private void CloseSort()
    {
        _sortOpen = false;
        _menuSel.Remove(Phase.Setlist);
        _entries = BuildEntries(_bridge.Current);
    }

    private static string SortId(SongSort sort) => $"sort-{sort}";

    private List<MenuEntry> SortMenu() => Enum.GetValues<SongSort>().Select(sort =>
    {
        var on = sort == _settings.SongSort;
        var reversed = on && _settings.SongSortReversed;
        return new MenuEntry(SortId(sort),
            new MenuItem(SetlistSort.Label(sort), SetlistSort.Direction(sort, reversed), SortHint(sort), Adjustable: true, Badge: on ? "NOW" : ""),
            () =>
            {
                SetSort(sort, reversed);
                _crowd.MenuConfirm();
                CloseSort();
            },
            _ => SetSort(sort, on && !reversed));
    }).ToList();

    private string SortHint(SongSort sort) => sort switch
    {
        SongSort.Title => "By name. The, A and An at the front don't count.",
        SongSort.Pack => "Each game or folder together, by artist inside it.",
        SongSort.Album => "By album name, each in its own track order.",
        SongSort.Difficulty => $"By how fast the notes come on {Instruments.Info(MyPart.Instrument).Name.ToLowerInvariant()} at the top difficulty.",
        SongSort.Best => $"By your best accuracy on {Instruments.Info(MyPart.Instrument).Name.ToLowerInvariant()}.",
        SongSort.Played => "What you finished lately, or haven't in ages.",
        SongSort.Added => "The day each song reached this PC.",
        SongSort.Length => "Something quick, or the long one.",
        SongSort.Year => "By decade, for songs that say when they came out.",
        SongSort.Genre => "For songs that say what they are.",
        _ => "By band. The, A and An at the front don't count.",
    };

    private string SortLabel => SetlistSort.Label(_settings.SongSort);

    /// <summary>The line under a song's title: its artist, and what the setlist is sorted on when the title doesn't say.</summary>
    private string SortedDetail(SongEntry s)
    {
        var length = s.LengthSec > 0 ? FormatTime(s.LengthSec) : "";
        var bpm = $"{s.Bpm:0} BPM";
        string[] parts = _settings.SongSort switch
        {
            SongSort.Album => new[] { s.Provenance?.Source.Album ?? "", length },
            SongSort.Year => new[] { s.Year > 0 ? $"{s.Year}" : "", length },
            SongSort.Difficulty => new[] { Pace(s, MyPart.Instrument) is > 0 and var pace ? $"{pace:0.0} notes a second" : "" },
            _ => new[] { bpm, length },
        };
        return string.Join(" · ", parts.Where(p => p.Length > 0));
    }

    private void ApplySortToHud(HudModel m)
    {
        if (!_sortOpen || _phase != Phase.Setlist)
        {
            return;
        }

        m.Dialog = new MenuDialog("Setlist", "SORT SONGS", false, m.Menu, m.MenuIndex);
        m.Menu = Array.Empty<MenuItem>();
    }
}
