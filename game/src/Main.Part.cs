using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Game.Vocals;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Part select, between picking a song and playing it: each seat picks an instrument, then a
/// difficulty. Player 1 picks in the instrument columns (the other columns stay, dimmed); in a band
/// every guest picks in their own panel on their own device, and with three or four players everyone
/// does, player 1 included. A seat can only pick a part its device plays (<see cref="Lobby.CanPlay"/>).
/// Each song can be played on any part; player 1's last pick is offered first next time.
/// </summary>
public partial class Main
{
    private SongEntry? _partSong;
    private Phase _partReturn = Phase.Setlist;
    private List<InstrumentInfo> _partChoices = Instruments.OfferedFor(null);

    /// <summary>The difficulties a seat's focused instrument has in the song, easiest first (all four standard ones when it isn't known).</summary>
    private List<Difficulty> PartDifficulties(SeatPlay p)
    {
        var instrument = p.Remote ? p.Part.Instrument : _partChoices[Math.Clamp(p.Instrument, 0, _partChoices.Count - 1)].Instrument;
        var have = _partSong?.Difficulties(instrument) ?? new List<Difficulty>();
        return have.Count > 0 ? have : new List<Difficulty> { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert };
    }

    /// <summary>The row for a difficulty: itself when the part has it, else the nearest it has (Expert+ falls back to Expert).</summary>
    private int PartRowOf(SeatPlay p, Difficulty wanted)
    {
        var have = PartDifficulties(p);
        var best = 0;
        for (var i = 0; i < have.Count; i++)
        {
            if (Math.Abs((int)have[i] - (int)wanted) < Math.Abs((int)have[best] - (int)wanted))
            {
                best = i;
            }
        }

        return best;
    }

    /// <summary>Ask every seat for their part in a song, then start it. Player 1 backing out returns to <paramref name="from"/>.</summary>
    private void EnterPartSelect(SongEntry song, Phase from)
    {
        if (!CanPlayHere(song))
        {
            ToastNeedsMusicApp(song);
            return;
        }

        if (Spectating)
        {
            // A watching PC has no part to choose: a watching host's pick goes to the room, and START is on the room's page.
            RoomPickSong(song);
            _roomReadyKey = song.TrackKey;
            _partSong = null;
            EnterRoomScreen();
            if (_room is { IsHost: true })
            {
                Toast($"Picked “{Short(song.Title)}”", "START on the room's page once the players are ready.");
            }

            return;
        }

        _watchNext = null;
        SettleRoomTour(now: true);
        (_onTour, _tourOutcome) = (from == Phase.Tour, null);
        TakeRoomTour(song.TrackKey, starting: false); // Main.RoomTour.cs
        RoomTourPick(song);
        _partSong = song;
        _modsPanel = false;
        _partReturn = from;
        _partChoices = Instruments.OfferedFor(song);
        LoadPartLines(song); // Main.Vocals.cs: harmonies a singer can pick
        _phase = Phase.Part;
        RoomPickSong(song); // Main.Room.cs: the host's pick goes to the room
        foreach (var p in _plays.Where(p => p.Lobby.Owner.IsLocal))
        {
            EnterPartSelectFor(p);
        }

        KeepRoomListParts(song); // Main.RoomSetlist.cs: a songlist played as a room keeps everyone's part

        GD.Print($"[flow] part select for {song.TrackKey} (last {MyPart}{(_lobby.Multiplayer ? $", {_lobby.Count} players" : "")})");
    }

    /// <summary>A seat starts picking, from their last part (or the first instrument their device plays).</summary>
    private void EnterPartSelectFor(SeatPlay p)
    {
        p.Step = 0;
        p.Lobby.Ready = false;
        var last = _partChoices.FindIndex(i => i.Instrument == p.Part.Instrument);
        // Start where the seat left off; a guest who hasn't picked yet starts on what their device suits
        // (a drum kit on drums), and so does player 1 on a drum kit, whatever they played last. Never a
        // lock: every part stays open.
        Func<Instrument, bool> suits = p == P1
            ? i => !IsDrumDevice(_lobby.AccountDevice) || Instruments.Info(i).Input == PartInput.Pads
            : i => SeatSuits(p, i);
        var fresh = p != P1 || IsDrumDevice(_lobby.AccountDevice);
        if (last < 0 || (fresh && (p == P1 || !p.Picked) && !suits(p.Part.Instrument)))
        {
            var suited = _partChoices.FindIndex(i => suits(i.Instrument));
            last = suited >= 0 ? suited : last;
        }

        p.Instrument = Math.Max(0, last);
        p.Difficulty = PartRowOf(p, p.Part.Difficulty);
    }

    private void PartNav(SeatPlay p, int delta)
    {
        if (p.Step == 2)
        {
            return; // ready, waiting for the others
        }

        if (p.Step == 0)
        {
            var next = Math.Clamp(p.Instrument + Math.Sign(delta), 0, _partChoices.Count - 1);
            if (next != p.Instrument)
            {
                p.Instrument = next;
                _crowd.MenuMove();
            }
        }
        else
        {
            var next = Math.Clamp(p.Difficulty + Math.Sign(delta), 0, PartDifficulties(p).Count - 1);
            if (next != p.Difficulty)
            {
                p.Difficulty = next;
                _crowd.MenuMove();
            }
        }
    }

    private void PartConfirm(SeatPlay p)
    {
        if (_partSong == null)
        {
            return;
        }

        var info = _partChoices[Math.Clamp(p.Instrument, 0, _partChoices.Count - 1)];
        var who = _lobby.Multiplayer && _rec == null && _edit == null ? $"Player {p.Index + 1}: " : "";
        if (p.Step == 0)
        {
            var state = Instruments.StateOf(_partSong, info.Instrument);
            if (state != PartState.Ready)
            {
                _crowd.MenuBack();
                var (title, why) = Instruments.Explain(state, info);
                Toast(who.Length > 0 ? $"{who}{info.Name.ToLowerInvariant()} {title.ToLowerInvariant()}" : $"{info.Name}: {title.ToLowerInvariant()}", why);
                return;
            }

            if (!SeatCanPlay(p, info.Instrument))
            {
                _crowd.MenuBack();
                if (SingerPicked(p) is { } singer)
                {
                    Toast($"{who}{singer.Label.ToLowerInvariant()} is singing", "One voice on this PC: one singer a song. Pick another part.");
                }
                else
                {
                    Toast($"{who}{info.Name} needs a microphone", "Plug one in, or pick the virtual singer in Settings → CONTROLLERS → MICROPHONE.");
                }

                return;
            }

            _crowd.MenuConfirm();
            p.Step = 1;
            if (info.Instrument == Instrument.Vocals)
            {
                p.VocalLine = SingerLines.Free(_partLines, p.VocalLine, LinesTaken(p)); // a line nobody else in the band sings
            }

            var wanted = info.Instrument == p.Part.Instrument ? p.Part.Difficulty : p == P1 ? _settings.DifficultyOf(info.Instrument) : Difficulty.Medium;
            p.Difficulty = PartRowOf(p, wanted);
            return;
        }

        if (p.Step == 2)
        {
            if (p == P1 && RoomCanStart)
            {
                _crowd.MenuConfirm();
                StartRoomSong(); // the host starts the room's song once everyone's ready (Main.Room.cs)
            }

            return; // ready, waiting for the others
        }

        _crowd.MenuConfirm();
        var difficulties = PartDifficulties(p);
        var part = new Part(info.Instrument, difficulties[Math.Clamp(p.Difficulty, 0, difficulties.Count - 1)]);
        if (p == P1)
        {
            SetPart(part); // remembered for next time
        }
        else
        {
            p.Part = part;
            p.Picked = true;
        }

        if (_lobby.Multiplayer && _rec == null && _edit == null)
        {
            // A band: ready, and the song starts once everyone has picked.
            p.Step = 2;
            p.Lobby.Ready = true;
            TryStartAll();
            return;
        }

        var song = _partSong;
        _partSong = null;
        StartSong(song);
    }

    private void PartBack(SeatPlay p)
    {
        if (p.Step >= 1)
        {
            _crowd.MenuBack();
            p.Step--;
            p.Lobby.Ready = false;
            return;
        }

        if (p != P1)
        {
            LeaveSeat(p); // a guest backing out of instruments leaves
            return;
        }

        _crowd.MenuBack();
        _partSong = null;
        if (_onTour)
        {
            EnterTour();
            _tourGo = true;
            return;
        }

        _phase = InRoom ? Phase.Room : _partReturn; // in a room, back to its page: the song stays picked until the host picks another
        _roomAllReady = false;
    }

    /// <summary>Everyone has picked (remote seats say so through their feed): on with the song.</summary>
    private void TryStartAll()
    {
        if (_room != null)
        {
            // In a room the host starts the song (Green or Enter once everyone's ready), so players can change their
            // minds, and go back to the room, until then. Say so once each time everyone becomes ready.
            if (_room is { IsHost: false } guest && _partSong is { } late && late.TrackKey == _roomMissedKey
                && _lobby.Occupied.Where(s => !s.Owner.IsRemote).All(s => _plays[s.Index].Step == 2))
            {
                guest.RequestCatchUp(); // the room's song is under way: come in where it is (TickRoomCatchUp)
                Toast("Coming in…", "Asking the host where the song is.");
            }

            var ready = RoomCanStart;
            if (ready && !_roomAllReady)
            {
                Toast("Everyone's ready", _partSong is { } next && RoomListKeepsParts(next)
                    ? "The song starts in a moment (or press Green or Enter)." : "Press Green or Enter to start the song for the room.");
            }

            _roomAllReady = ready;
            return;
        }

        if (_partSong == null || !_lobby.Occupied.All(s => s.Owner.IsRemote ? RemoteReady(_plays[s.Index]) : _plays[s.Index].Step == 2))
        {
            return;
        }

        GD.Print($"[players] everyone ready: {string.Join(", ", _lobby.Occupied.Select(s => $"player {s.Index + 1} {s.Part}"))}");
        var song = _partSong;
        _partSong = null;
        StartSong(song);
    }

    /// <summary>A player on another PC is ready: their PC said so (a room's seat claims), or their snapshots do.</summary>
    private bool RemoteReady(SeatPlay p) => p.Lobby.Ready || StateOf(p).Ready;

    /// <summary>Mouse on part select: hovering a choice selects it, clicking picks it.</summary>
    private void PartPointer(UiEvent e)
    {
        if (P1.Step == 2 || _hudPartPanels)
        {
            return; // ready, waiting for the others (or everyone picks in panels: no columns to point at)
        }

        var row = e.Index >= 100;
        if (row != (P1.Step == 1))
        {
            // Choosing a difficulty, clicking an instrument column switches to that instrument.
            if (e.Kind == UiKind.PartActivate && !row)
            {
                PartBack(P1);
                P1.Instrument = Math.Clamp(e.Index, 0, _partChoices.Count - 1);
            }

            return;
        }

        var i = row ? e.Index - 100 : e.Index;
        var current = row ? P1.Difficulty : P1.Instrument;
        if (i != current)
        {
            PartNav(P1, i - current);
            if (row)
            {
                P1.Difficulty = i;
            }
            else
            {
                P1.Instrument = i;
            }
        }

        if (e.Kind == UiKind.PartActivate)
        {
            PartConfirm(P1);
        }
    }

    /// <summary>
    /// A downloaded song plays in the game's own player, straight away. Anything else plays now if
    /// the music app is on it, else it's cued there first.
    /// </summary>
    private void StartSong(SongEntry song)
    {
        TakeRoomTour(song.TrackKey, starting: true); // Main.RoomTour.cs
        if (CatalogSongFor(song.TrackKey) is { } downloaded)
        {
            if (ActivateLocal(downloaded))
            {
                BeginIntro(_bridge.Current);
            }

            return;
        }

        // An imported song that came with its own audio plays that (unless Settings says not to).
        if (StartImportedLocal(song))
        {
            return;
        }

        // Its folder is gone (moved, renamed, an unplugged drive): say so, rather than wait for the music app to play it.
        if (ImportedSourceMissing(song) is { } gone)
        {
            Toast("Couldn't find this song's folder", $"{Short(gone, 60)}. Moved it? Add the new folder in Settings, SONGS FOLDER.");
            return;
        }

        DeactivateLocal();
        var snap = _bridge.Current;
        if (snap.HasTrack && snap.TimelineOk && KeyOf(snap) == song.TrackKey && Settled)
        {
            BeginIntro(snap);
        }
        else
        {
            BeginCue(song);
        }
    }

    /// <summary>Three or four seats: everyone picks in a panel, player 1 included (the columns don't fit beside three panels).</summary>
    private bool _hudPartPanels => _lobby.Multiplayer && _rec == null && _edit == null && _lobby.Count >= 3;

    /// <summary>A part's line on its card: vocals say what they're sung with.</summary>
    private string BlurbOf(InstrumentInfo info) => info.Instrument != Instrument.Vocals ? info.Blurb
        : (_settings.VoiceInput == "virtual" ? "The virtual singer sings the lead line for you (Settings → CONTROLLERS → MICROPHONE)."
            : "Sing the lead line on your microphone, scored on pitch. Microphones are untested so far.")
          + (_partLines.Count > 1 ? $" Harmonies too: pick a line with ◀ ▶." : "");

    /// <summary>A part's goals with the ones met so far; <paramref name="before"/> marks the ones met since.</summary>
    private List<GoalHud> GoalsHud(string scoreKey, Part part, int notes, GoalSet? before = null)
    {
        var met = _scores.Get(scoreKey, part.Instrument, part.Difficulty)?.Goals ?? GoalSet.None;
        return SongGoals.All.Select(g => new GoalHud(SongGoals.Text(g, notes), met.HasFlag(g), before is { } b && met.HasFlag(g) && !b.HasFlag(g))).ToList();
    }

    private void BuildPart(HudModel m)
    {
        var song = _partSong;
        m.PartPlayer = P1.Lobby.Label;
        m.PartStep = P1.Step;
        m.PartIndex = P1.Instrument;
        m.PartDifficulty = P1.Difficulty;
        m.Title = song?.Title ?? "";
        m.Artist = song?.Artist ?? "";
        m.PartCards = _partChoices.Select(info =>
        {
            var state = song == null ? PartState.NotInChart : Instruments.StateOf(song, info.Instrument);
            var (ribbon, why) = Instruments.Explain(state, info);
            var best = state == PartState.Ready ? _scores.Top(song!.TrackKey + ModsFor(info.Instrument).Key, info.Instrument) : null;
            var line = state != PartState.Ready ? ""
                : best == null ? "NOT PLAYED YET"
                : $"BEST {best.Value.Best.Line} ON {Chart.DisplayName(best.Value.Difficulty).ToUpperInvariant()}";
            return new PartCard(info.Name, BlurbOf(info), state == PartState.Ready, why, line, ribbon, state == PartState.ComingSoon, Chart.Key(info.Instrument));
        }).ToList();

        var instrument = _partChoices[Math.Clamp(P1.Instrument, 0, _partChoices.Count - 1)].Instrument;
        var counts = LineNoteCounts(P1) ?? song?.NotesFor(instrument) ?? new int[Chart.DifficultyCount];
        m.PartLine = PicksLine(P1) ? PartLineOf(P1) : "";
        m.PartRows = PartDifficulties(P1).Select(d =>
        {
            var b = song == null ? null : _scores.Get(ScoreKeyFor(P1, song.TrackKey, instrument), instrument, d);
            return new PartRow(Chart.DisplayName(d).ToUpperInvariant(), (int)d < counts.Length ? counts[(int)d] : 0, b == null ? "" : b.Line, (int)d); // no line at all until there's a best
        }).ToList();

        var row = Math.Clamp(P1.Difficulty, 0, Math.Max(0, m.PartRows.Count - 1));
        m.PartGoals = song == null || m.PartRows.Count == 0 ? Array.Empty<GoalHud>()
            : GoalsHud(ScoreKeyFor(P1, song.TrackKey, instrument), new Part(instrument, PartDifficulties(P1)[row]), instrument == Instrument.Vocals ? 0 : m.PartRows[row].Notes);

        // A band: a panel per seat (player 1's only shows with three or four), and the join hint.
        m.JoinHint = JoinHint();
        m.PartSeats.Clear();
        m.PartCanStart = RoomCanStart;
        if (!_lobby.Multiplayer || _rec != null || _edit != null)
        {
            return;
        }

        foreach (var p in _lobby.Occupied.Select(s => _plays[s.Index]))
        {
            var focused = p.Remote ? p.Part.Instrument : _partChoices[Math.Clamp(p.Instrument, 0, _partChoices.Count - 1)].Instrument;
            var notes = LineNoteCounts(p) ?? song?.NotesFor(focused) ?? new int[Chart.DifficultyCount];
            m.PartSeats.Add(new PartSeatHud
            {
                Seat = p.Index,
                Device = p.Remote ? p.Lobby.Owner.Name.ToUpperInvariant() : p.Lobby.Owner.Device == InputDevices.Keyboard ? "KEYBOARD" : "GUITAR",
                Remote = p.Remote,
                RemoteNote = p.Remote ? RoomNoteFor(p.Lobby.Owner.PeerId) : "",
                Step = p.Remote ? (RemoteReady(p) ? 2 : 0) : p.Step,
                Index = p.Remote ? Math.Max(0, _partChoices.FindIndex(i => i.Instrument == p.Part.Instrument)) : p.Instrument,
                Difficulty = p.Remote ? Math.Max(0, PartDifficulties(p).IndexOf(p.Part.Difficulty)) : p.Difficulty,
                Line = PartLineOf(p),
                Rows = PartDifficulties(p).Select(d => new PartRow(Chart.DisplayName(d).ToUpperInvariant(), (int)d < notes.Length ? notes[(int)d] : 0, "", (int)d)).ToList(),
                CanPlay = _partChoices.Select(i => SeatCanPlay(p, i.Instrument)).ToList(),
            });
        }
    }
}
