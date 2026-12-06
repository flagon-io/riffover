using System;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Part select, between picking a song and playing it: an instrument, then a difficulty inside
/// that instrument's column (the other columns stay, dimmed: they're other players' seats later). Each
/// song can be played on any part; the last pick is offered first next time. It's per player
/// (<see cref="PlayerSlot"/>), so more seats can each pick their own later.
/// </summary>
public partial class Main
{
    private SongEntry? _partSong;
    private Phase _partReturn = Phase.Setlist;
    private int _partStep; // 0 instrument, 1 difficulty
    private int _partInstrument; // index into _partChoices
    private System.Collections.Generic.List<InstrumentInfo> _partChoices = Instruments.OfferedFor(null);
    private int _partDifficulty; // index into PartDifficulties()

    /// <summary>The difficulties the focused instrument has in the song, easiest first (all four standard ones when it isn't known).</summary>
    private System.Collections.Generic.List<Difficulty> PartDifficulties()
    {
        var instrument = _partChoices[Math.Clamp(_partInstrument, 0, _partChoices.Count - 1)].Instrument;
        var have = _partSong?.Difficulties(instrument) ?? new System.Collections.Generic.List<Difficulty>();
        return have.Count > 0 ? have : new System.Collections.Generic.List<Difficulty> { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert };
    }

    /// <summary>The row for a difficulty: itself when the part has it, else the nearest it has (Expert+ falls back to Expert).</summary>
    private int PartRowOf(Difficulty wanted)
    {
        var have = PartDifficulties();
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

    /// <summary>Ask player 1 for their part in a song, then start it. Back returns to <paramref name="from"/>.</summary>
    private void EnterPartSelect(SongEntry song, Phase from)
    {
        _partSong = song;
        _partReturn = from;
        _partStep = 0;
        _partChoices = Instruments.OfferedFor(song);
        _partInstrument = Math.Max(0, _partChoices.FindIndex(i => i.Instrument == MyPart.Instrument));
        _partDifficulty = PartRowOf(MyPart.Difficulty);
        _phase = Phase.Part;
        EnterPartSelectTwo();
        GD.Print($"[flow] part select for {song.TrackKey} (last {MyPart})");
    }

    private void PartNav(int delta)
    {
        if (_partStep == 2)
        {
            return; // ready, waiting for player 2
        }

        if (_partStep == 0)
        {
            var next = Math.Clamp(_partInstrument + Math.Sign(delta), 0, _partChoices.Count - 1);
            if (next != _partInstrument)
            {
                _partInstrument = next;
                _crowd.MenuMove();
            }
        }
        else
        {
            var next = Math.Clamp(_partDifficulty + Math.Sign(delta), 0, PartDifficulties().Count - 1);
            if (next != _partDifficulty)
            {
                _partDifficulty = next;
                _crowd.MenuMove();
            }
        }
    }

    private void PartConfirm()
    {
        if (_partSong == null)
        {
            return;
        }

        var info = _partChoices[_partInstrument];
        if (_partStep == 0)
        {
            var state = Instruments.StateOf(_partSong, info.Instrument);
            if (state != PartState.Ready)
            {
                _crowd.MenuBack();
                var (title, why) = Instruments.Explain(state, info);
                Toast($"{info.Name}: {title.ToLowerInvariant()}", why);
                return;
            }

            _crowd.MenuConfirm();
            _partStep = 1;
            _partDifficulty = PartRowOf(info.Instrument == MyPart.Instrument ? MyPart.Difficulty : _settings.DifficultyOf(info.Instrument));
            return;
        }

        if (_partStep == 2)
        {
            return; // ready, waiting for player 2
        }

        _crowd.MenuConfirm();
        var difficulties = PartDifficulties();
        SetPart(new Part(info.Instrument, difficulties[Math.Clamp(_partDifficulty, 0, difficulties.Count - 1)]));
        if (_local.TwoPlayers && _rec == null && _edit == null)
        {
            // Two players: ready, and the song starts once player 2 has picked too.
            _partStep = 2;
            TryStartBoth();
            return;
        }

        var song = _partSong;
        _partSong = null;
        StartSong(song);
    }

    private void PartBack()
    {
        _crowd.MenuBack();
        if (_partStep >= 1)
        {
            _partStep--;
            return;
        }

        _partSong = null;
        _phase = _partReturn;
    }

    /// <summary>Mouse on part select: hovering a choice selects it, clicking picks it.</summary>
    private void PartPointer(UiEvent e)
    {
        if (_partStep == 2)
        {
            return; // ready, waiting for player 2
        }

        var row = e.Index >= 100;
        if (row != (_partStep == 1))
        {
            // Choosing a difficulty, clicking an instrument column switches to that instrument.
            if (e.Kind == UiKind.PartActivate && !row)
            {
                PartBack();
                _partInstrument = Math.Clamp(e.Index, 0, _partChoices.Count - 1);
            }

            return;
        }

        var i = row ? e.Index - 100 : e.Index;
        var current = row ? _partDifficulty : _partInstrument;
        if (i != current)
        {
            PartNav(i - current);
            if (row)
            {
                _partDifficulty = i;
            }
            else
            {
                _partInstrument = i;
            }
        }

        if (e.Kind == UiKind.PartActivate)
        {
            PartConfirm();
        }
    }

    /// <summary>
    /// A downloaded song plays in the game's own player, straight away. Anything else plays now if
    /// the music app is on it, else it's cued there first.
    /// </summary>
    private void StartSong(SongEntry song)
    {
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

    private void BuildPart(HudModel m)
    {
        var song = _partSong;
        m.PartPlayer = Player1.Label;
        m.PartStep = _partStep;
        m.PartIndex = _partInstrument;
        m.PartDifficulty = _partDifficulty;
        m.Title = song?.Title ?? "";
        m.Artist = song?.Artist ?? "";
        m.PartCards = _partChoices.Select(info =>
        {
            var state = song == null ? PartState.NotInChart : Instruments.StateOf(song, info.Instrument);
            var (ribbon, why) = Instruments.Explain(state, info);
            var best = state == PartState.Ready ? _scores.Top(song!.TrackKey, info.Instrument) : null;
            var line = state != PartState.Ready ? ""
                : best == null ? "NOT PLAYED YET"
                : $"BEST {best.Value.Best.Score:N0} · {best.Value.Best.AccuracyPct}% ON {Chart.DisplayName(best.Value.Difficulty).ToUpperInvariant()}";
            return new PartCard(info.Name, info.Blurb, state == PartState.Ready, why, line, ribbon, state == PartState.ComingSoon, Chart.Key(info.Instrument));
        }).ToList();

        var instrument = _partChoices[Math.Clamp(_partInstrument, 0, _partChoices.Count - 1)].Instrument;
        var counts = song?.NotesFor(instrument) ?? new int[Chart.DifficultyCount];
        m.PartRows = PartDifficulties().Select(d =>
        {
            var b = song == null ? null : _scores.Get(song.TrackKey, instrument, d);
            return new PartRow(Chart.DisplayName(d).ToUpperInvariant(), (int)d < counts.Length ? counts[(int)d] : 0, b == null ? "" : $"{b.Score:N0} · {b.AccuracyPct}%", (int)d); // no line at all until there's a best
        }).ToList();
    }
}
