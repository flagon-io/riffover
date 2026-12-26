using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// MODIFIERS (<see cref="RunMods"/>): a dialog over part select, opened with F3, or Orange on a guitar. What's picked
/// stays on until it's taken off or the game closes, and shows on part select, on stage and in the results. Not in a
/// room (every PC there plays the same song at the same time), RECORD, the editor or LEARN TO PLAY.
/// </summary>
public partial class Main
{
    private RunMods _mods = RunMods.None;
    private bool _modsPanel;

    /// <summary>MODIFIERS is open over part select: menu input goes to its rows.</summary>
    private bool ModsOpen => _modsPanel && _phase == Phase.Part;

    private bool ModsAllowed => !InRoom && !_onTour && _rec == null && _edit == null && _tutorial == null;

    /// <summary>What the song on stage (or about to be) is played with: MODIFIERS, and this PC's HIT FEEL.</summary>
    private RunMods Mods => _stageMods is { } onStage && _phase is Phase.Intro or Phase.Playing or Phase.Paused or Phase.Results ? onStage : ChosenMods;

    /// <summary>The run on stage's, fixed as its notes load: the results score it as it was played, whatever has changed since (a gig decided, a room left).</summary>
    private RunMods? _stageMods;
    private List<Instrument> _stageSolos = new();

    private RunMods ChosenMods
    {
        get
        {
            if (Rewatching)
            {
                return RunMods.None; // only a run without any is kept to watch
            }

            if (_onTour)
            {
                return TourMods();
            }

            if (_roomTour is { } t)
            {
                return RunMods.None with { SurgeStart = t.SurgeStart, ExtraMs = t.ExtraMs };
            }

            if (!ModsAllowed)
            {
                return RunMods.None;
            }

            var mods = _mods with { Feel = _settings.HitFeel };
            // A music app plays at its own speed, and there's no part to take out of it.
            return (_phase == Phase.Part && _partSong is { } song ? SongHasOwnAudio(song) : PlayingLocal) ? mods : mods with { Speed = 100, FreeSolos = false };
        }
    }

    private void FixStageMods()
    {
        _stageMods = ChosenMods;
        _stageSolos = _stageMods.FreeSolos && _chart is { } chart ? Freestyle.PartsWithSolos(chart) : new();
    }

    /// <summary>What <see cref="Mods"/> come to on one part of the song: FREESTYLE SOLOS is nothing on a part without any.</summary>
    private RunMods ModsFor(Instrument instrument)
    {
        var mods = Mods.For(instrument);
        if (!mods.FreeSolos)
        {
            return mods;
        }

        var solos = _phase == Phase.Part ? _partSong?.Solos.Contains(instrument) == true : _stageSolos.Contains(instrument);
        return solos ? mods : mods with { FreeSolos = false };
    }

    private void OpenMods()
    {
        if (_phase != Phase.Part || !ModsAllowed || _partSong == null)
        {
            return;
        }

        _crowd.MenuConfirm();
        _modsPanel = true;
        _menuSel[Phase.Part] = SongHasOwnAudio(_partSong) ? "modspeed" : "modorder";
        _entries = BuildEntries(_bridge.Current); // now, not next frame: a second press in this one lands on the dialog
    }

    private void CloseMods()
    {
        _modsPanel = false;
        _menuSel.Remove(Phase.Part);
        _entries = BuildEntries(_bridge.Current);
    }

    private List<MenuEntry> ModsMenu()
    {
        var own = _partSong != null && SongHasOwnAudio(_partSong);
        var list = new List<MenuEntry>
        {
            own
                ? new("modspeed", new MenuItem("SONG SPEED", $"{_mods.Speed}%", "The whole song slower or faster, at the same pitch.", Adjustable: true),
                    () => _mods = _mods with { Speed = 100 }, d => _mods = _mods.StepSpeed(d))
                : new("modspeed", new MenuItem("SONG SPEED", "100%", "Only for songs with their own audio. Your music app plays this one at its own speed.", Enabled: false)),
            new("modorder", new MenuItem("FRETS", RunMods.OrderLabel(_mods.Order), _mods.Order switch
                {
                    NoteOrder.Mirror => "Every note on the opposite side: green plays as orange. The kick stays put.",
                    NoteOrder.Shuffle => "Notes move to other frets. A song always shuffles the same way.",
                    _ => "The notes as they were charted.",
                }, Adjustable: true),
                () => _mods = _mods.StepOrder(1), d => _mods = _mods.StepOrder(d)),
            new("modstrike", new MenuItem("STRUMMING", RunMods.StrikeLabel(_mods.Strike), _mods.Strike switch
                {
                    NoteStrike.Strums => "Every note has to be strummed.",
                    NoteStrike.Hopos => "After a hit, every note can be played by fretting alone.",
                    _ => "Strums and hammer-ons as they were charted.",
                }, Adjustable: true),
                () => _mods = _mods.StepStrike(1), d => _mods = _mods.StepStrike(d)),
            new("modvanish", new MenuItem("VANISHING NOTES", OnOff(_mods.Vanish), "Notes disappear before they reach the line. Play them from memory.", Adjustable: true),
                () => _mods = _mods with { Vanish = !_mods.Vanish }, _ => _mods = _mods with { Vanish = !_mods.Vanish }),
        };
        list.Add(FreestyleEntry(own));
        if (_mods.Any)
        {
            list.Add(new("modclear", new MenuItem("TAKE THEM ALL OFF"), () =>
            {
                _mods = RunMods.None;
                CloseMods();
            }));
        }

        list.AddRange(ReplayEntries()); // Main.Replays.cs
        list.Add(new("moddone", new MenuItem("DONE"), CloseMods));
        return list;
    }

    private void ApplyModsToHud(HudModel m)
    {
        m.ModsLabel = _phase is Phase.Part or Phase.Intro or Phase.Playing or Phase.Paused ? ModsFor(_phase == Phase.Part ? PartUnderCursor : AccountPlay.Part.Instrument).Label : "";
        ApplyReplayToHud(m);
        if (ModsOpen)
        {
            m.Dialog = new MenuDialog(_mods.Any ? "Kept apart from your other scores" : "Play it differently", "MODIFIERS", false, m.Menu, m.MenuIndex);
            m.Menu = Array.Empty<MenuItem>();
        }
    }
}
