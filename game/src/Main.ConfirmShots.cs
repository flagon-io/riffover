using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Riffover.Charts;

namespace Riffover;

/// <summary>
/// Screenshots of the confirmation dialog (Main.Shots.cs), over a made-up song so no real song is ever offered for
/// deleting and nothing is written: the song's folder is an empty one in the system temp folder, and its versions and
/// size are filled into the caches the screens read. The dialog is opened the way the player opens it; shots read no
/// input, so it's never answered.
///   confirm-delete-song (-action)  STUDIO → YOUR CHARTS → the song: DELETE SONG (-action: DELETE selected)
///   confirm-delete-version          the song's version 3: DELETE
///   confirm-forget                  the setlist, the song selected: Forget (Del / Select)
///   confirm-delete-list             the setlist's LISTS panel on a list: DELETE THIS LIST
///   confirm-onpc                    EXPLORE → ON THIS PC: DELETE
/// </summary>
public partial class Main
{
    private SongEntry? _shotFake;

    private bool ShotFake(SongEntry s) => _shotFake != null && s.Path == _shotFake.Path;

    private static readonly int[] ShotFakeVersions = { 4, 3, 2, 1 };

    private void ShotConfirm()
    {
        var dir = Path.Combine(Path.GetTempPath(), "riffover-shot-song");
        Directory.CreateDirectory(dir);
        var counts = new[] { 212, 388, 561, 734 };
        _shotFake = new SongEntry(TrackKeys.Make("The Sample Band", "Midnight Static", 214), "Midnight Static", "The Sample Band", 128, 214,
            counts, DateTime.UtcNow, dir, false, null, new Dictionary<Instrument, int[]> { [Instrument.Guitar] = counts });
        ShotConfirmKeep();
        var song = _shotFake;
        switch (_shot)
        {
            case "confirm-delete-song" or "confirm-delete-song-action":
                _phase = Phase.Studio;
                _chartsList = true;
                _versionsKey = song.TrackKey; // not OpenVersions: that keeps the current chart as a version (a write)
                _menuSel[Phase.Studio] = "deletesong";
                AskDeleteSong(song);
                if (_shot == "confirm-delete-song-action")
                {
                    _ask?.Question.Move(1);
                }

                break;
            case "confirm-delete-version":
                _phase = Phase.Studio;
                _chartsList = true;
                _versionsKey = song.TrackKey;
                _versionOpen = 3;
                _menuSel[Phase.Studio] = "delete";
                AskDeleteVersion(song, 3);
                break;
            case "confirm-forget":
                ShotSonglists();
                EnterSetlist();
                _setIndex = Math.Max(0, _filtered.FindIndex(s => s.TrackKey == song.TrackKey));
                KeepSelectionVisible();
                Forget();
                break;
            case "confirm-delete-list":
                ShotSonglists();
                EnterSetlist();
                SetSetlistTab(_songlists.Lists[1].Id);
                OpenListsPanel();
                _menuSel[Phase.Setlist] = "delete";
                ListsMenu().FirstOrDefault(e => e.Id == "delete")?.Activate?.Invoke();
                break;
            case "confirm-onpc":
                EnterExplore();
                ExploreSetTab(TabYours);
                _exploreIndex = Math.Max(0, OnThisPcSongs.FindIndex(s => s.TrackKey == song.TrackKey));
                OnThisPcAction(ExploreActionDelete);
                break;
        }
    }

    /// <summary>Per frame in those shots: the made-up song stays in the library and its caches, even across a library refresh.</summary>
    private void ShotConfirmKeep()
    {
        if (_shotFake is not { } song)
        {
            return;
        }

        if (!_library.Any(ShotFake))
        {
            _library = _library.Prepend(song).ToList();
            RefilterSetlist();
        }

        var made = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);
        var versions = ShotFakeVersions.Select(n => new ChartVersion(n, n switch { 4 => VersionHow.Edit, 3 => VersionHow.Take, _ => VersionHow.AutoChart },
            made.AddDays(n), n <= 2 ? "1.4.0" : "", "", 180_000 + n * 41_000L, Path.Combine(song.Path, ChartVersions.Folder, n.ToString()))).ToList();
        _versionInfo[song.Path] = (versions, 4);
        _diskSize[song.Path] = 2_480_000;
    }
}
