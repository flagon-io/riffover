using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Joining and leaving in the middle of a song, on this PC: the pause menu's PLAYERS. A new player presses Green on their
/// own controller, picks a part and a difficulty in the same dialog, and plays from that spot when the song resumes; a
/// guest can be taken off stage the same way. Nobody else's run changes. Someone who joined late has no best saved for
/// that song. Not in rooms, on tour or in practice, where the band is set before the song, and singers join before it too.
/// The dialog's a menu like the difficulty one (Main.Difficulty.cs), so every input that works a menu works it.
/// </summary>
public partial class Main
{
    private enum DropStep
    {
        Closed,

        /// <summary>Who's on stage, and ADD A PLAYER.</summary>
        List,

        /// <summary>Waiting for Green on a controller nobody plays with.</summary>
        Wait,

        Part,
        Difficulty,
    }

    private DropStep _dropStep;
    private int _dropDevice;
    private Instrument _dropPart;

    /// <summary>The device player 1 last played a note on: theirs, when someone joins them mid-song.</summary>
    private int? _playedDevice;

    private bool DroppingIn => _dropStep != DropStep.Closed && _phase == Phase.Paused && PlayersCanChange;

    private bool PlayersCanChange => _chart != null && _rec == null && _edit == null && _practice == null && !InRoom && !_onTour && !Rewatching;

    private int MyDevice => _playedDevice ?? _lobby.AccountDevice;

    private List<SeatPlay> Guests => LocalOnStage.Where(p => p.Index != _lobby.AccountSeat).ToList();

    private bool CanAddPlayer => _lobby.JoiningAllowed && _lobby.Count < Lobby.MaxSeats;

    /// <summary>The pause menu's row: hidden when nobody could join and nobody could leave.</summary>
    private MenuEntry? PlayersEntry() => !PlayersCanChange || (!CanAddPlayer && Guests.Count == 0) ? null
        : new MenuEntry("players", new MenuItem("PLAYERS", _lobby.Count == 1 ? "ADD ONE" : $"{_lobby.Count}",
            _lobby.Count == 1 ? "Someone wants in? They join from this spot, on their own controller." : "Add a player, or take one off stage. Everyone else plays on from here."),
            () => ShowPlayers(Guests.Count > 0 ? DropStep.List : DropStep.Wait));

    private void ShowPlayers(DropStep step, string? select = null)
    {
        _dropStep = step;
        _menuSel.Remove(Phase.Paused);
        if (select != null)
        {
            _menuSel[Phase.Paused] = select;
        }

        _entries = BuildEntries(_bridge.Current); // now: a second press in this frame lands on the dialog
    }

    private void ClosePlayers(string select = "players") => ShowPlayers(DropStep.Closed, select);

    /// <summary>Red or Esc in the dialog: a step back.</summary>
    private void PlayersBack()
    {
        switch (_dropStep)
        {
            case DropStep.Difficulty:
                ShowPlayers(DropStep.Part, $"joinpart-{_dropPart}");
                break;
            case DropStep.Part:
                ShowPlayers(DropStep.Wait);
                break;
            case DropStep.Wait when Guests.Count > 0:
                ShowPlayers(DropStep.List, "addplayer");
                break;
            default:
                ClosePlayers();
                break;
        }
    }

    /// <summary>Green, Start or Enter on a device nobody plays with, while the dialog waits for one. True when it was taken.</summary>
    private bool TakeNewPlayer(int device)
    {
        if (!DroppingIn || _dropStep != DropStep.Wait || !CanAddPlayer || (Multi ? _lobby.SeatOf(device) >= 0 : device == MyDevice))
        {
            return false;
        }

        _dropDevice = device;
        _crowd.MenuConfirm();
        var parts = DropParts();
        if (parts.Count == 0)
        {
            Toast("This song has nothing for that controller", "Drums need pads, and everything else needs frets.");
            return true;
        }

        // What nobody's playing yet, if there is one.
        var taken = LocalOnStage.Select(p => p.Part.Instrument).ToHashSet();
        ShowPlayers(DropStep.Part, $"joinpart-{parts.Where(i => !taken.Contains(i.Instrument)).Append(parts[0]).First().Instrument}");
        return true;
    }

    /// <summary>The song's parts the new player's controller can play.</summary>
    private List<InstrumentInfo> DropParts()
    {
        var drives = DeviceDrives(_dropDevice);
        return Instruments.OfferedFor(SongByKey(_songKey)).Where(i => i.Instrument != Instrument.Vocals && _chart!.Difficulties(i.Instrument).Count > 0
            && drives.HasFlag(i.Input == PartInput.Pads ? PartInputs.Pads : PartInputs.Frets)).ToList();
    }

    private List<MenuEntry> PlayersMenu()
    {
        switch (_dropStep)
        {
            case DropStep.Wait:
                return new List<MenuEntry>
                {
                    new("joinback", new MenuItem("BACK", Hint: _lobby.CanJoin(InputDevices.Keyboard) && MyDevice != InputDevices.Keyboard
                        ? "New player: press Green on your controller, or Enter on the keyboard." : "New player: press Green on your controller."), PlayersBack),
                };
            case DropStep.Part:
                return DropParts().Select(i => new MenuEntry($"joinpart-{i.Instrument}", new MenuItem(i.Name.ToUpperInvariant(),
                    Badge: LocalOnStage.Any(p => p.Part.Instrument == i.Instrument) ? "TAKEN TOO" : "", Hint: "Anything the song has that your controller can play. Two players can share a part."), () =>
                {
                    _dropPart = i.Instrument;
                    var have = _chart!.Difficulties(i.Instrument);
                    ShowPlayers(DropStep.Difficulty, $"joinat-{(have.Contains(Difficulty.Medium) ? Difficulty.Medium : have[0])}");
                })).ToList();
            case DropStep.Difficulty:
                return _chart!.Difficulties(_dropPart).Select(d => new MenuEntry($"joinat-{d}", new MenuItem(DifficultyLabel(d),
                    Hint: "They play from this spot when you resume."), () => AddPlayer(new Part(_dropPart, d)))).ToList();
            default:
                var list = Guests.Select(p => new MenuEntry($"drop{p.Index}", new MenuItem($"{p.Label}: {PartLabelOf(p)}", "TAKE OFF",
                    $"Takes player {p.Index + 1} off stage. The rest of you play on."), () => DropPlayer(p))).ToList();
                if (CanAddPlayer)
                {
                    list.Add(new MenuEntry("addplayer", new MenuItem("ADD A PLAYER", Hint: "They join from this spot, on their own controller."), () => ShowPlayers(DropStep.Wait)));
                }

                list.Add(new MenuEntry("joinback", new MenuItem("BACK"), PlayersBack));
                return list;
        }
    }

    private void AddPlayer(Part part)
    {
        if (!Multi)
        {
            _lobby.Used(MyDevice); // player 1 keeps the controller they've been playing on
        }

        var seat = _lobby.Join(_dropDevice);
        if (seat < 0)
        {
            ClosePlayers();
            return;
        }

        var p = _plays[seat];
        var at = SongTimeAt(Now);
        p.Part = part;
        p.Picked = true;
        p.Results = null;
        LoadSeat(p, _chart!, at);
        p.JoinedAt = at;
        _ghost = null; // racing your best is for one
        _crowd.Cheer(0.5f);
        GD.Print($"[players] player {seat + 1} dropped in on device {_dropDevice} at {at:0.0}s as {part}");
        Toast($"Player {seat + 1} is in", $"{Instruments.Info(part.Instrument).Name}, {Chart.DisplayName(part.Difficulty)}. RESUME counts everyone in.");
        ClosePlayers("resume");
    }

    private void DropPlayer(SeatPlay p)
    {
        if (_lobby.Leave(p.Lobby.Owner.Device) < 0)
        {
            return;
        }

        GD.Print($"[players] player {p.Index + 1} dropped out at {SongTimeAt(Now):0.0}s");
        p.Clear();
        p.Results = null;
        _playedDevice = null; // what player 1 played on before the band says nothing about now
        _failPending = OnStage.All(s => StateOf(s).Out); // the ones left had all failed: the song's over
        Toast($"Player {p.Index + 1} left the stage", _lobby.Multiplayer ? "" : "One player again: every controller plays as player 1.");
        ClosePlayers("resume");
    }

    /// <summary>The dialog in the HUD, with the pause menu still drawn behind it.</summary>
    private void ApplyPlayersToHud(HudModel m)
    {
        if (!DroppingIn)
        {
            return;
        }

        var next = _lobby.Seats.FirstOrDefault(s => s.Owner.IsOpen)?.Index + 1 ?? Lobby.MaxSeats;
        m.Dialog = _dropStep switch
        {
            DropStep.Wait => new MenuDialog($"PLAYER {next}", "PRESS GREEN TO JOIN", false, m.Menu, m.MenuIndex),
            DropStep.Part => new MenuDialog($"PLAYER {next}", "PICK A PART", false, m.Menu, m.MenuIndex),
            DropStep.Difficulty => new MenuDialog($"PLAYER {next}  ·  {Instruments.Info(_dropPart).Name}", "DIFFICULTY", false, m.Menu, m.MenuIndex),
            _ => new MenuDialog("ON STAGE", "PLAYERS", false, m.Menu, m.MenuIndex),
        };
        var under = PauseMenu();
        m.Menu = under.Select(e => e.Item).ToList();
        m.MenuIndex = under.FindIndex(e => e.Id == "players");
    }
}
