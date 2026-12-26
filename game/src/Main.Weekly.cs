using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Explore;
using Riffover.Game;
using Riffover.Online;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// THIS WEEK'S SONG on the PLAY page: the same free song for everyone, Monday to Monday (<see cref="WeeklySong"/>). It
/// downloads from its row if it isn't here yet, then plays like any other; signed in, runs land on the week's board on
/// riffover.com. Who leads is asked for once in a while, and the row works the same without it.
/// </summary>
public partial class Main
{
    private Task<(string Name, int Score, string Instrument, string Difficulty)?>? _weeklyFetch;
    private (string Ref, double At, (string Name, int Score, string Instrument, string Difficulty)? Leader) _weekly = ("", double.NegativeInfinity, null);

    /// <summary>The week's song: only ever one of Riffover's own catalog, as last read. Null before the first time it's been read.</summary>
    private CatalogSong? ThisWeeksSong
    {
        get
        {
            var songs = _catalog.Index?.Songs;
            return songs != null && WeeklySong.Pick(DateTime.UtcNow, songs.Select(s => s.Id)) is { } id ? songs.First(s => s.Id == id) : null;
        }
    }

    /// <summary>The row, or null when there's no song list to pick from.</summary>
    private MenuEntry? WeeklyEntry()
    {
        if (ThisWeeksSong is not { } song)
        {
            return null;
        }

        AskWhoLeads("official:" + song.Id);
        var here = _catalog.Installed.ContainsKey(song.Id);
        var value = _catalog.DownloadingId == song.Id ? $"DOWNLOADING {_catalog.Progress * 100:0}%" : _catalog.IsQueued(song.Id) ? "DOWNLOADING SOON" : Short(song.Title, 24).ToUpperInvariant();
        var leader = _weekly.Leader is { } l && Chart.TryParseDifficulty(l.Difficulty, out var d)
            ? $" {l.Name} leads with {l.Score:N0} on {Chart.DisplayName(d)} {l.Instrument}." : "";
        return new MenuEntry("weekly", new MenuItem("THIS WEEK'S SONG", value,
            $"“{song.Title}” by {song.Artist}: one free song, the same for everyone. {Sentence(WeeklySong.Left(DateTime.UtcNow))}.{leader}"
            + (here ? "" : $" Not here yet: selecting it downloads {SongInstall.FormatSize(song.TotalSize)}.")),
            () => PlayWeekly(song));

        static string Sentence(string caps) => caps[..1] + caps[1..].ToLowerInvariant();
    }

    private void PlayWeekly(CatalogSong song)
    {
        if (_catalog.DownloadingId == song.Id || _catalog.IsQueued(song.Id))
        {
            Toast($"Downloading “{Short(song.Title)}”", "You can play it from here when it's done.");
            return;
        }

        if (!_catalog.Installed.ContainsKey(song.Id))
        {
            if (_catalog.Download(song))
            {
                _crowd.MenuConfirm();
                Toast($"Downloading “{Short(song.Title)}”", "You can play it from here when it's done.");
            }
            else
            {
                _crowd.MenuBack();
                Toast("Can't download right now", "The song list couldn't be reached. Check your connection and try again.");
                _catalog.Refresh(force: true);
            }

            return;
        }

        if (LibraryEntryFor(song) == null)
        {
            RefreshLibrary();
        }

        if (LibraryEntryFor(song) is not { } entry)
        {
            _crowd.MenuBack();
            Toast($"Couldn't load “{Short(song.Title)}”", "Its chart is missing. Delete the song in EXPLORE and download it again.");
            return;
        }

        _crowd.MenuConfirm();
        EnterPartSelect(entry, Phase.Room);
    }

    /// <summary>Every five minutes while the row shows, and never for a shot or a test.</summary>
    private void AskWhoLeads(string songRef)
    {
        if (_weeklyFetch is { IsCompleted: true } done)
        {
            _weekly.Leader = done.Result;
            _weeklyFetch = null;
        }

        if (_weekly.Ref == songRef && Now - _weekly.At < 300 || _weeklyFetch != null || _shot != null)
        {
            return;
        }

        _weekly = (songRef, Now, null);
        _weeklyFetch = WeeklyLeader.GetAsync(_account.ApiBase, songRef, CancellationToken.None);
    }
}
