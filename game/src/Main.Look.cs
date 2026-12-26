using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Each player's own highway (<see cref="PlayerLook"/>): note speed, left-handed, colors and shapes. In Settings → NOTES &amp;
/// HIGHWAY, over the menu's demo highway, which shows every change; and on the pause menu's MY HIGHWAY, over the song itself,
/// where each player changes their own from their own controller. Kept per seat, so player 2 is set up next time too.
/// </summary>
public partial class Main
{
    private const string LookSection = "highway";

    /// <summary>Settings: whose highway is being set up.</summary>
    private int _lookPlayer;

    /// <summary>Pause menu: whose MY HIGHWAY is open, or -1.</summary>
    private int _lookSeat = -1;

    /// <summary>A seat's look here. Another PC's player has the standard speed and side, in the colors that read for whoever's watching.</summary>
    private PlayerLook LookOf(SeatPlay p)
    {
        if (!p.Remote)
        {
            return _settings.Looks[p.Index];
        }

        (_remoteLook.Colors, _remoteLook.Shapes) = (_settings.Looks[0].Colors, _settings.Looks[0].Shapes);
        return _remoteLook;
    }

    private readonly PlayerLook _remoteLook = new();

    /// <summary>The menus' demo highway: the look being set up, else player 1's colors at the normal speed.</summary>
    private void DriveDemoLook()
    {
        if (LookPreview)
        {
            _stage.SetLook(_settings.Looks[_lookPlayer]);
            return;
        }

        (_remoteLook.Colors, _remoteLook.Shapes) = (_settings.Looks[0].Colors, _settings.Looks[0].Shapes);
        _stage.SetLook(_remoteLook);
    }

    private bool LookPreview => _phase == Phase.Settings && _settingsPage == SettingsPage.Main && _settingsSection == LookSection;

    private void ApplyComfort()
    {
        Stage.StageScene.LessFlash = _settings.LessFlash;
        Stage.StageScene.LessMotion = _settings.LessMotion;
    }

    private IEnumerable<MenuEntry> LookSettings()
    {
        if (_settings.LocalPlayers)
        {
            yield return new("lookplayer", new MenuItem("PLAYER", $"PLAYER {_lookPlayer + 1}", "Everyone on this PC has their own highway. The one behind this menu shows it.", Adjustable: true),
                () => StepPlayer(1), StepPlayer);
        }
        else
        {
            _lookPlayer = 0;
        }

        foreach (var e in LookEntries(() => _settings.Looks[_lookPlayer]))
        {
            yield return e;
        }

        void StepPlayer(int d) => _lookPlayer = (_lookPlayer + Math.Sign(d) + Lobby.MaxSeats) % Lobby.MaxSeats;
    }

    private List<MenuEntry> ComfortEntries()
    {
        return new()
        {
            new("lessflash", new MenuItem("LESS FLASHING", OnOff(_settings.LessFlash), "Turns down bright, quick flashes: hits, the stage lights and Surge's lightning.", Adjustable: true),
                Flash, _ => Flash()),
            new("lessmotion", new MenuItem("LESS MOTION", OnOff(_settings.LessMotion), "Holds the camera still, and slows the lights that sweep the stage.", Adjustable: true),
                Motion, _ => Motion()),
        };

        void Flash()
        {
            _settings.LessFlash = !_settings.LessFlash;
            Keep();
        }

        void Motion()
        {
            _settings.LessMotion = !_settings.LessMotion;
            Keep();
        }

        void Keep()
        {
            ApplyComfort();
            _settings.Save();
        }
    }

    /// <summary>The rows that change one player's highway, the same in Settings and in the pause menu.</summary>
    /// <param name="whose">Asked again on each press: in the pause menu it's the player whose controller pressed.</param>
    private List<MenuEntry> LookEntries(Func<PlayerLook> whose)
    {
        var look = whose();
        return new()
        {
            new("notespeed", new MenuItem("NOTE SPEED", $"{look.Speed}%", "Faster spreads notes out, so quick parts are easier to read. The music and the timing stay the same.", Adjustable: true),
                () => Change(l => l.Speed = l.Speed >= PlayerLook.MaxSpeed ? PlayerLook.MinSpeed : l.Speed + PlayerLook.SpeedStep), d => Change(l => l.StepSpeed(d))),
            new("lefty", new MenuItem("LEFT-HANDED", OnOff(look.Lefty), "Mirrors the highway: green on the right, for a guitar held the other way round.", Adjustable: true),
                () => Change(l => l.Lefty = !l.Lefty), _ => Change(l => l.Lefty = !l.Lefty)),
            new("board", new MenuItem("HIGHWAY DESIGN", BoardDesigns.Of(look.Board).Label, BoardHint(look), Adjustable: true),
                () => Change(l => StepBoard(l, 1)), d => Change(l => StepBoard(l, d))),
            new("notecolors", new MenuItem("NOTE COLORS", look.Palette.Label, look.Palette.Hint, Adjustable: true),
                () => Change(l => l.StepColors(1)), d => Change(l => l.StepColors(d))),
            new("noteshapes", new MenuItem("NOTE SHAPES", OnOff(look.Shapes), "Green circles, red squares, yellow triangles, blue diamonds, orange bars.", Adjustable: true),
                () => Change(l => l.Shapes = !l.Shapes), _ => Change(l => l.Shapes = !l.Shapes)),
            new("showinputs", new MenuItem("SHOW MY INPUTS", OnOff(look.Inputs), "The frets you hold, your strums and your extra presses, under your highway while you play.", Adjustable: true),
                () => Change(l => l.Inputs = !l.Inputs), _ => Change(l => l.Inputs = !l.Inputs)),
        };

        void Change(Action<PlayerLook> change)
        {
            change(whose());
            _settings.Save();
        }
    }

    private void StepBoard(PlayerLook look, int dir) => look.Board = BoardDesigns.Step(look.Board, dir, _tour.Rank);

    private string BoardHint(PlayerLook look)
    {
        var next = BoardDesigns.NextAfter(_tour.Rank);
        return BoardDesigns.Of(look.Board).Hint + (next is { } n ? $" Next to open on tour: {n.Label}, as {Tour.Ranks[n.Rank].Name}." : "");
    }

    // --- MY HIGHWAY on the pause menu ----------------------------------------------------------------------------

    private List<SeatPlay> LookSeats => LocalOnStage.Where(p => !Sings(p)).ToList();

    private SeatPlay? SettingLook => _lookSeat < 0 || _phase != Phase.Paused || _edit != null || _rec != null ? null : LookSeats.Find(p => p.Index == _lookSeat);

    /// <summary>MY HIGHWAY after RESUME and what changes the song, or nothing when nobody here has a highway.</summary>
    private List<MenuEntry> WithLook(List<MenuEntry> menu)
    {
        if (_edit == null && _rec == null && LookSeats.Count > 0)
        {
            var at = menu.FindLastIndex(e => e.Id is "resume" or "difficulty" or "section" or "speed" or "loop");
            menu.Insert(at + 1, new("myhighway", new MenuItem("MY HIGHWAY", "", "Note speed, left-handed, colors and shapes. Yours only, and kept for next time."), OpenLook));
        }

        return menu;
    }

    private void OpenLook()
    {
        var seat = SeatOfDevice(_menuDevice);
        var p = LookSeats.Find(s => s.Index == seat) ?? LookSeats[0];
        _lookSeat = p.Index;
        _menuSel[Phase.Paused] = "notespeed";
        _entries = BuildEntries(_bridge.Current); // now, not next frame: a second press in this one lands on the dialog
    }

    private void CloseLook()
    {
        _lookSeat = -1;
        _menuSel[Phase.Paused] = "myhighway";
        _entries = BuildEntries(_bridge.Current);
    }

    private List<MenuEntry> LookMenu()
    {
        var list = LookEntries(() =>
        {
            TickLookSeat();
            return _settings.Looks[_lookSeat];
        });
        list.Add(new("lookdone", new MenuItem("DONE"), CloseLook));
        return list;
    }

    /// <summary>With several players the dialog is whoever last touched a control's: each changes their own.</summary>
    private void TickLookSeat()
    {
        var seat = SeatOfDevice(_menuDevice);
        if (LookSeats.Exists(p => p.Index == seat))
        {
            _lookSeat = seat;
        }
    }

    private void ApplyLookToHud(HudModel m)
    {
        m.SettingsPreview = LookPreview;
        m.ShowPreview = ShowPreview;
        m.MenuMusic = _shot == "menu" ? "Metal Madness  ·  Sectoid" : MenuMusicLine;
        m.Dialog = null;
        if (SettingLook is not { } p)
        {
            return;
        }

        m.Dialog = new MenuDialog(LookSeats.Count > 1 ? p.Label : Instruments.Info(p.Part.Instrument).Name, "MY HIGHWAY", false, m.Menu, m.MenuIndex, Aside: true);
        var under = PauseMenu();
        m.Menu = under.Select(e => e.Item).ToList();
        m.MenuIndex = under.FindIndex(e => e.Id == "myhighway");
    }
}
