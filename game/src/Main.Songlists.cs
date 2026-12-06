using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Online;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Favorites and songlists on the setlist. Tabs along the top (ALL, FAVORITES, then the player's lists; ◀ ▶ or Yellow and
/// Blue) filter the list, and F3 (Orange on a guitar) opens the selected song's LISTS panel: favorite it, add it to or take
/// it out of a list, make a new list (type a name, or take MY LIST n), and rename or delete the list you're on. Kept in
/// user://songlists.json, so it all works signed out; signed in, it syncs with the account in the background
/// (<see cref="SonglistSync"/>): a couple of seconds after a change, and every few minutes for changes made elsewhere.
/// </summary>
public partial class Main
{
    private Songlists _songlists = new();

    /// <summary>The tab the setlist shows: "" for ALL, else a list id.</summary>
    private string _setTab = "";

    /// <summary>The LISTS panel is open over the setlist (for the selected song).</summary>
    private bool _listsOpen;

    /// <summary>A name typed in the LISTS panel, for NEW LIST or RENAME.</summary>
    private string _listName = "";


    /// <summary>The setlist shows at most this many tabs at once, from <see cref="_setTabFirst"/>.</summary>
    private const int MaxSetlistTabs = 6;

    private int _setTabFirst;

    private Task<(SyncOutcome Outcome, SyncBatch? Answer)>? _listSyncTask;
    private SyncBatch? _listSyncSent;
    private double _listSyncDue;
    private double _listSyncBackoff;
    private bool _listSyncSignedIn;

    private static string SonglistsPath => ProjectSettings.GlobalizePath("user://songlists.json");

    /// <summary>The song lists can hold: the setlist only has songs Riffover knows, so the key is the track key.</summary>
    private static SongRef RefOf(SongEntry s) => new(s.TrackKey, s.Title, s.Artist);

    /// <summary>The setlist's song list is what the page is showing (not the empty page's cards, not the LISTS panel).</summary>
    private bool SongsShown => _phase == Phase.Setlist && !SetlistEmpty && !_listsOpen;

    private void InitSonglists()
    {
        if (ShotRequested)
        {
            return; // shots never read or write the player's lists
        }

        _songlists = Songlists.Load(SonglistsPath);
        _songlists.Changed += () =>
        {
            SaveSonglists();
            _listSyncDue = Math.Min(_listSyncDue, Now + 2); // send it soon, after a burst of changes settles
        };
        _listSyncDue = Now + 3;
    }

    private void SaveSonglists()
    {
        if (ShotRequested)
        {
            return;
        }

        try
        {
            _songlists.Save(SonglistsPath);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"[lists] couldn't save: {e.Message}");
        }
    }

    /// <summary>Per frame: start a sync when one is due and signed in, and take the answer when it lands.</summary>
    private void TickSonglists()
    {
        if (_listSyncTask is { IsCompleted: true } task)
        {
            _listSyncTask = null;
            var (outcome, answer) = task.IsCompletedSuccessfully ? task.Result : (SyncOutcome.Offline, null);
            switch (outcome)
            {
                case SyncOutcome.Ok when answer != null:
                    if (_songlists.Apply(_listSyncSent!, answer) && _phase == Phase.Setlist)
                    {
                        RefilterSetlist();
                    }

                    SaveSonglists();
                    _listSyncBackoff = 0;
                    _listSyncDue = Now + (_songlists.HasChanges ? 1 : 300);
                    break;
                case SyncOutcome.Refused:
                    GD.PushWarning("[lists] Riffover refused the songlist sync; trying again later");
                    _listSyncDue = Now + 600;
                    break;
                case SyncOutcome.SignedOut:
                    _listSyncDue = Now + 300;
                    break;
                default:
                    // Unreachable, or it answered with an error: back off, from 15 s up to 10 min.
                    _listSyncBackoff = Math.Clamp(_listSyncBackoff * 2, 15, 600);
                    _listSyncDue = Now + _listSyncBackoff;
                    break;
            }

            _listSyncSent = null;
        }

        var signedIn = !ShotRequested && _account != null && _account.SignedIn;
        if (signedIn && !_listSyncSignedIn)
        {
            _listSyncDue = Now; // just signed in: what was made signed out joins the account now
        }

        _listSyncSignedIn = signedIn;
        if (!signedIn || _listSyncTask != null || Now < _listSyncDue)
        {
            return;
        }

        _songlists.BeginAccount(_account!.Username);
        var sent = _songlists.Pending();
        _listSyncSent = sent;
        var account = _account;
        var ct = _accountCts.Token;
        _listSyncTask = Task.Run(() => SonglistSync.SendAsync(account, sent, ct));
    }

    // --- Tabs ------------------------------------------------------------------

    /// <summary>The tabs: ALL, FAVORITES, then the player's lists by name.</summary>
    private List<(string Id, string Label)> SetlistTabs()
    {
        var tabs = new List<(string, string)> { ("", "ALL") };
        tabs.AddRange(_songlists.Lists.Select(l => (l.Id, l.Name.ToUpperInvariant())));
        return tabs;
    }

    private void StepSetlistTab(int dir)
    {
        var tabs = SetlistTabs();
        var i = Math.Max(0, tabs.FindIndex(t => t.Id == _setTab));
        SetSetlistTab(tabs[(i + Math.Sign(dir) + tabs.Count) % tabs.Count].Id);
    }

    private void SetSetlistTab(string id)
    {
        if (id == _setTab)
        {
            return;
        }

        _setTab = id;
        _setIndex = 0;
        _setTop = 0;
        RefilterSetlist();
        _setIndex = 0;
        KeepSelectionVisible();
        _crowd.MenuMove();
    }

    /// <summary>Songs on the tab's list that aren't on this PC (synced from another one, or deleted here).</summary>
    private int MissingFromTab()
    {
        if (_setTab.Length == 0)
        {
            return 0;
        }

        var here = new HashSet<string>(_library.Select(s => s.TrackKey), StringComparer.Ordinal);
        return _songlists.Songs(_setTab).Count(x => !here.Contains(x.Key));
    }

    // --- The LISTS panel ---------------------------------------------------------

    private void OpenListsPanel()
    {
        if (!SongsShown || _setIndex >= _filtered.Count)
        {
            return;
        }

        _listsOpen = true;
        _listName = "";
        _menuSel[Phase.Setlist] = Songlists.FavoritesId;
        _crowd.MenuConfirm();
    }

    private void CloseListsPanel()
    {
        _listsOpen = false;
        _listName = "";
        RefilterSetlist(); // the song may have left the list on screen
        _crowd.MenuBack();
    }

    /// <summary>A key typed while the panel is open: it names a new list (or the list being renamed).</summary>
    private void TypeListName(string c)
    {
        if (_listName.Length >= Songlists.MaxNameLength)
        {
            return;
        }

        _listName += c;
        if (_menuSel.GetValueOrDefault(Phase.Setlist) is not ("new" or "rename"))
        {
            _menuSel[Phase.Setlist] = "new";
        }
    }

    private List<MenuEntry> ListsMenu()
    {
        var list = new List<MenuEntry>();
        if (_setIndex >= _filtered.Count)
        {
            return list;
        }

        var song = RefOf(_filtered[_setIndex]);
        var typed = _listName.Length > 0;
        foreach (var l in _songlists.Lists)
        {
            var id = l.Id;
            var inIt = _songlists.Contains(id, song.Key);
            var count = $"{l.Count} song{(l.Count == 1 ? "" : "s")}";
            list.Add(new MenuEntry(id, new MenuItem(l.Name.ToUpperInvariant(), inIt ? "✓ ADDED" : "ADD",
                    l.IsFavorites
                        ? inIt ? $"A favorite. Enter takes it out of FAVORITES ({count})." : $"Enter makes it a favorite ({count})."
                        : inIt ? $"In this list ({count}). Enter takes it out." : $"{count}. Enter adds this song."),
                () => _songlists.Toggle(id, song)));
        }

        var name = typed ? _listName : _songlists.NextDefaultName();
        list.Add(new MenuEntry("new", new MenuItem("NEW LIST", (typed ? name + "_" : name).ToUpperInvariant(),
                typed ? "Enter makes the list, with this song in it. Backspace edits the name." : "Type a name, then Enter: a new list with this song in it. Or just Enter for this name."),
            () =>
            {
                var id = _songlists.CreateList(_listName);
                _songlists.Add(id, song);
                Toast($"Added to {Short(_songlists.Find(id)?.Name ?? "", 40)}", "A new list, on its own tab.");
                _listName = "";
                _menuSel[Phase.Setlist] = id;
            }));

        if (_setTab.Length > 0 && _setTab != Songlists.FavoritesId && _songlists.Find(_setTab) is { } current)
        {
            var renaming = typed && _menuSel.GetValueOrDefault(Phase.Setlist) == "rename";
            list.Add(new MenuEntry("rename", new MenuItem("RENAME THIS LIST", (renaming ? _listName + "_" : current.Name).ToUpperInvariant(),
                    renaming ? "Enter renames it. Backspace edits the name." : $"Type the new name for {Short(current.Name, 40)}, then Enter.",
                    Enabled: renaming || !typed),
                () =>
                {
                    if (_listName.Length > 0)
                    {
                        _songlists.Rename(current.Id, _listName);
                        _listName = "";
                    }
                }));
            list.Add(new MenuEntry("delete", new MenuItem("DELETE THIS LIST", "",
                    $"Deletes {Short(current.Name, 40)} everywhere you're signed in. The songs stay on your setlist. Riffover asks first."),
                () => AskFirst(new ConfirmQuestion($"DELETE THE LIST {ConfirmQuestion.Quote(current.Name)}?",
                        $"It goes everywhere you're signed in ({current.Count} song{(current.Count == 1 ? "" : "s")} on it). The songs stay on your setlist, with your scores.",
                        "DELETE", SongDelete.CantUndo, "Lists"),
                    () =>
                    {
                        _songlists.DeleteList(current.Id);
                        Toast($"Deleted {Short(current.Name, 40)}", "The songs stay on your setlist.");
                        _setTab = "";
                        CloseListsPanel();
                    })));
        }

        list.Add(new MenuEntry("sort", new MenuItem("SORT SONGS", SortLabel, "◀ ▶ to change how the setlist is sorted.", Adjustable: true),
            () => CycleSort(), d => CycleSort(d)));
        list.Add(new MenuEntry("done", new MenuItem("BACK"), CloseListsPanel));
        return list;
    }

    private string SortLabel => _sort switch
    {
        SortMode.Title => "A–Z",
        SortMode.Artist => "ARTIST",
        SortMode.Album => "ALBUM",
        SortMode.Pack => "PACK",
        _ => "RECENT",
    };
}
