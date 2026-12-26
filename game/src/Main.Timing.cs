using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// How you play, shown: SHOW MY INPUTS puts the frets you hold, your strums and your extra presses under your highway
/// (Hud.Inputs.cs), and the results' MY TIMING graphs how early and late the hits were (<see cref="TimingReport"/>).
/// </summary>
public partial class Main
{
    private readonly List<(int Seat, TimingReport Report)> _timings = new();

    /// <summary>Which of <see cref="_timings"/> is open over the results, or -1.</summary>
    private int _timingOpen = -1;

    private TimingReport? TimingShown => _phase == Phase.Results && _timingOpen >= 0 && _timingOpen < _timings.Count ? _timings[_timingOpen].Report : null;

    /// <summary>As the results open: the judges still hold the run.</summary>
    private void KeepTimings()
    {
        _timings.Clear();
        _timingOpen = -1;
        foreach (var p in _resultSeats.Where(p => !p.Remote && !p.Seat.OnVocals))
        {
            if (TimingReport.Of(p.Judge, _resultsMulti ? $"{p.Label}  ·  {PartLabelOf(p)}" : PartLabelOf(p), PlayRate) is { } r)
            {
                _timings.Add((p.Index, r));
            }
        }
    }

    private MenuEntry? TimingEntry() => _timings.Count == 0 ? null
        : new("timing", new MenuItem("MY TIMING", _timings.Count == 1 ? Offset(_timings[0].Report.CenterMs) : "", "How early and late your hits were, and your extra presses."), OpenTiming);

    private static string Offset(int ms) => Math.Abs(ms) < 8 ? "ON THE BEAT" : $"{Math.Abs(ms)} MS {(ms > 0 ? "LATE" : "EARLY")}";

    private void OpenTiming()
    {
        var seat = SeatOfDevice(_menuDevice);
        _timingOpen = Math.Max(0, _timings.FindIndex(t => t.Seat == seat));
        _menuSel[Phase.Results] = "timingdone";
        _entries = BuildEntries(_bridge.Current); // now, not next frame: a second press in this one lands on the dialog
    }

    private void CloseTiming()
    {
        _timingOpen = -1;
        _menuSel[Phase.Results] = "timing";
        _entries = BuildEntries(_bridge.Current);
    }

    private List<MenuEntry> TimingMenu() => new()
    {
        new("timingdone", new MenuItem("DONE", Hint: TimingShown!.Extra.Length > 0 ? TimingShown.Extra : "No extra presses."), CloseTiming,
            _timings.Count < 2 ? null : d => _timingOpen = (_timingOpen + Math.Sign(d) + _timings.Count) % _timings.Count),
    };

    private void ApplyTimingToHud(HudModel m)
    {
        if (TimingShown is not { } r)
        {
            return;
        }

        m.Dialog = new MenuDialog(r.Who, "MY TIMING", _timings.Count > 1, m.Menu, m.MenuIndex, Timing: r);
        var under = ResultsMenu();
        m.Menu = under.Select(e => e.Item).ToList();
        m.MenuIndex = under.FindIndex(e => e.Id == "timing");
    }

    // --- SHOW MY INPUTS ---------------------------------------------------------------------------------------------

    /// <summary>A press just played, for the input display: a fret or pad lights up even when it's let go at once.</summary>
    private void NoteInput(SeatPlay p, PlayInput input)
    {
        if (input.Kind == PlayInputKind.Strum)
        {
            (p.StrumAt, p.StrumDir) = (Now, input.Lane < 0 ? -1 : 1);
        }
        else if (input.Kind == PlayInputKind.FretDown && input.Lane is >= 0 and < Seat.LaneCount)
        {
            p.PressAt[input.Lane] = Now;
        }
    }

    private void BuildInputViews(HudModel m)
    {
        m.Inputs.Clear();
        if (_phase is not (Phase.Intro or Phase.Playing) || _rec != null || _edit != null)
        {
            return;
        }

        foreach (var p in LocalOnStage.Where(p => !Sings(p) && !p.Seat.Out && (LookOf(p).Inputs || Rewatching)))
        {
            if (!(Multi ? p.Highway : _stage).HighwayOnScreen(out var left, out var right, out _))
            {
                continue;
            }

            var held = HeldNow(p);
            var look = LookOf(p);
            var drums = p.Seat.OnDrums;
            m.Inputs.Add(new InputView
            {
                Left = left,
                Right = right,
                Lefty = look.Lefty,
                Drums = drums,
                Colors = Enumerable.Range(0, Seat.LaneCount).Select(l => new Godot.Color(look.Palette.Lanes[drums ? Stage.StageScene.DrumColor(l) : l])).ToArray(),
                Lit = Enumerable.Range(0, Seat.LaneCount).Select(l => held[l] ? 1f : (float)Math.Clamp(1 - (Now - p.PressAt[l]) / 0.18, 0, 1)).ToArray(),
                Strum = (float)Math.Clamp(1 - (Now - p.StrumAt) / 0.18, 0, 1) * p.StrumDir,
                Extra = p.Judge.Overstrums + p.Judge.GhostTaps,
            });
        }
    }
}
