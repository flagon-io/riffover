using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Changing difficulty mid-song. The pause menu's DIFFICULTY row steps it with ◀ ▶, and pressing the row opens a dialog
/// (Hud.Dialog.cs) with every difficulty the part has. Picking one goes back to the pause menu: only RESUME goes back to
/// the song, and the switch happens then. The dialog is a menu like any other (its rows are <see cref="_entries"/> while
/// it's open), so every input that works a menu works it. With several players it opens on whoever pressed, and ◀ ▶
/// goes to the next player.
/// </summary>
public partial class Main
{
    /// <summary>The seat whose difficulty the dialog is picking, or -1 while it's closed.</summary>
    private int _difficultySeat = -1;

    /// <summary>The players on this PC who can switch: on stage and still in.</summary>
    private List<SeatPlay> DifficultySeats => LocalOnStage.Where(p => !p.Seat.Out).ToList();

    /// <summary>Whose difficulty the open dialog is picking; null when it's closed, or its player or song is gone.</summary>
    private SeatPlay? PickingDifficulty =>
        _difficultySeat < 0 || _phase != Phase.Paused || _chart == null || _rec != null || _edit != null || _practice != null || InRoom
            ? null
            : DifficultySeats.Find(p => p.Index == _difficultySeat);

    /// <summary>The player a device changes: its own, or the first when it has no seat (the mouse, a spare controller).</summary>
    private SeatPlay? DifficultySeatOf(int device)
    {
        var seats = DifficultySeats;
        var seat = SeatOfDevice(device);
        return seats.Find(p => p.Index == seat) ?? seats.FirstOrDefault();
    }

    private static Difficulty PickedDifficulty(SeatPlay p) => p.PendingDifficulty ?? p.Part.Difficulty;

    private static string DifficultyLabel(Difficulty d) => Chart.DisplayName(d).ToUpperInvariant();

    /// <summary>The pause menu's DIFFICULTY row: each seat on this PC changes its own, by the device that pressed.</summary>
    private MenuEntry? DifficultyEntry()
    {
        if (_rec != null || _edit != null || _chart == null)
        {
            return null;
        }

        var seats = DifficultySeats;
        if (seats.Count == 0)
        {
            return null;
        }

        var value = seats.Count == 1 && !Multi
            ? DifficultyLabel(PickedDifficulty(seats[0]))
            : string.Join("   ", seats.Select(p => $"P{p.Index + 1} {DifficultyLabel(PickedDifficulty(p))}"));
        return new MenuEntry("difficulty", new MenuItem("DIFFICULTY", value, "Switch and keep playing from here.", Adjustable: true), OpenDifficulty, d =>
        {
            if (DifficultySeatOf(_menuDevice) is { } p)
            {
                StepDifficulty(p, d);
            }
        });
    }

    private void StepDifficulty(SeatPlay p, int dir)
    {
        var have = _chart!.Difficulties(p.Part.Instrument);
        if (have.Count > 0)
        {
            PickDifficulty(p, have[Math.Clamp(have.IndexOf(PickedDifficulty(p)) + Math.Sign(dir), 0, have.Count - 1)]);
        }
    }

    private static void PickDifficulty(SeatPlay p, Difficulty difficulty) =>
        p.PendingDifficulty = difficulty == p.Part.Difficulty ? null : difficulty;

    // --- The dialog --------------------------------------------------------------

    private void OpenDifficulty()
    {
        if (DifficultySeatOf(_menuDevice) is { } p)
        {
            ShowDifficultyOf(p);
        }
    }

    private void ShowDifficultyOf(SeatPlay p)
    {
        if (_chart!.Difficulties(p.Part.Instrument).Count == 0)
        {
            return; // nothing to pick from
        }

        _difficultySeat = p.Index;
        _menuSel[Phase.Paused] = DifficultyId(PickedDifficulty(p));
        _entries = BuildEntries(_bridge.Current); // now, not next frame: a second press in this one lands on the dialog
    }

    private void CloseDifficulty()
    {
        _difficultySeat = -1;
        _menuSel[Phase.Paused] = "difficulty";
        _entries = BuildEntries(_bridge.Current);
    }

    private static string DifficultyId(Difficulty d) => $"difficulty-{d}";

    private List<MenuEntry> DifficultyMenu()
    {
        var p = PickingDifficulty!;
        var several = DifficultySeats.Count > 1;
        return _chart!.Difficulties(p.Part.Instrument).Select(d => new MenuEntry(DifficultyId(d),
            new MenuItem(DifficultyLabel(d),
                Hint: d == p.Part.Difficulty
                    ? "What you're playing now."
                    : "Starts when you resume, from this spot, with your score, streak and Surge. This run won't be saved or uploaded.",
                Badge: d == p.Part.Difficulty ? "PLAYING" : d == p.PendingDifficulty ? "PICKED" : ""),
            () =>
            {
                PickDifficulty(p, d);
                CloseDifficulty();
            },
            dir =>
            {
                if (several)
                {
                    StepDifficultySeat(dir);
                }
                else
                {
                    Nav(dir); // one player: ◀ ▶ move through the list too
                }
            })).ToList();
    }

    private void StepDifficultySeat(int dir)
    {
        var seats = DifficultySeats;
        var i = seats.FindIndex(p => p.Index == _difficultySeat);
        ShowDifficultyOf(seats[(i + Math.Sign(dir) + seats.Count) % seats.Count]);
    }

    /// <summary>The dialog in the HUD, with the pause menu still drawn behind it.</summary>
    private void ApplyDifficultyToHud(HudModel m)
    {
        if (PickingDifficulty is not { } p)
        {
            return;
        }

        var several = DifficultySeats.Count > 1;
        m.Dialog = new MenuDialog((several ? $"{p.Label}  ·  " : "") + Instruments.Info(p.Part.Instrument).Name, "DIFFICULTY", several, m.Menu, m.MenuIndex);
        var under = PauseMenu();
        m.Menu = under.Select(e => e.Item).ToList();
        m.MenuIndex = under.FindIndex(e => e.Id == "difficulty");
    }

    // --- Switching -----------------------------------------------------------------

    /// <summary>
    /// On resume: every seat that picked a new difficulty switches to it at the paused position. Passed notes
    /// stay judged; score, streak, Surge and the crowd meter carry on. The run is unranked from here: the
    /// replay is dropped (nothing can upload it) and no best is saved.
    /// </summary>
    private void ApplyPendingDifficulties()
    {
        if (_chart == null || _rec != null || _edit != null)
        {
            return;
        }

        var at = SongTimeAt(Now);
        foreach (var p in LocalOnStage.Where(p => p.PendingDifficulty is { } d && d != p.Part.Difficulty))
        {
            var tally = p.Judge.Tally();
            p.Part = p.Part with { Difficulty = p.PendingDifficulty!.Value };
            LoadSeat(p, _chart, at, tally);
            _run.ChangeDifficulty();
            _ghost = null; // and the run it raced was at the old one
            _replayRec = null; // the server judges a replay at one difficulty: this run isn't one
            GD.Print($"[flow] player {p.Index + 1} switched to {p.Part} at {at:0.0}s; this run is unranked");
            Banner(p, $"{Chart.DisplayName(p.Part.Difficulty).ToUpperInvariant()}");
        }

        foreach (var p in _plays)
        {
            p.PendingDifficulty = null;
        }
    }
}
