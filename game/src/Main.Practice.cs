using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Practice (Riffover.Game.Practice): loop a section, slow it down, or start from any section. From the pause menu
/// (PRACTICE: the section you're in) or the results (PRACTICE the weakest section). Never saved or uploaded, and the
/// crowd never gives up. Slowing down needs the song's own audio (a music app plays at its own speed). One player only.
/// </summary>
public partial class Main
{
    /// <summary>The practice run on stage, if this is one.</summary>
    private Practice? _practice;

    /// <summary>From the results: practice from this song time when the song next starts (the chart isn't loaded yet).</summary>
    private double? _practiceAt;

    /// <summary>The speed the song plays at: practice's, or the modifiers', and only on the song's own audio.</summary>
    private double PlayRate => !PlayingLocal ? 1 : _practice != null ? _practice.Speed : Mods.Speed / 100.0;

    /// <summary>Whether this song can be practiced now: one player, not singing, on a player that can seek.</summary>
    private bool CanPractice => !Multi && _rec == null && _edit == null && !P1.Seat.OnVocals && _bridge.Current.CanSeek;

    /// <summary>Pause → PRACTICE: the section you're in, ready to change before RESUME starts it.</summary>
    private void PracticeHere()
    {
        if (_chart == null)
        {
            return;
        }

        LogJudge();
        FinishReplay("quit", SongTimeAt(Now)); // the run so far ends here, unsaved like any left run
        _replayRec = null;
        _practice = Practice.At(SectionBreakdown.SectionsOf(_chart), _chart.DurationSec, SongTimeAt(Now));
        _practice.Pending = true;
        _run.Practice();
        _menuSel[Phase.Paused] = "section";
        GD.Print($"[practice] {_songKey}: {_practice.Label}");
    }

    /// <summary>Results → PRACTICE: the song starts again at that section, looped.</summary>
    private void PracticeFromResults(double at)
    {
        _practiceAt = at;
        RestartSong();
    }

    /// <summary>When a song starts (StartIntro): practice if the results asked for it, otherwise an ordinary run.</summary>
    private void SetUpPractice(Riffover.Charts.Chart chart)
    {
        var at = _practiceAt;
        _practiceAt = null;
        EndPractice();
        if (at is { } t)
        {
            _practice = Practice.At(SectionBreakdown.SectionsOf(chart), chart.DurationSec, t);
            GD.Print($"[practice] {_songKey}: {_practice.Label}");
        }
    }

    /// <summary>Load the section's notes into the judge: the ones around it are left out (and not drawn).</summary>
    private void LoadPractice()
    {
        var pr = _practice!;
        LoadJudge(pr.Start - 0.05);
        foreach (var p in OnStage)
        {
            foreach (var n in p.Judge.Notes)
            {
                if (pr.Skips(n.T))
                {
                    n.Skipped = true;
                }
            }

            p.Health.Reset(p.Part.Difficulty);
        }

        _failPending = false;
        _replayRec = null;
        _run.Practice();
    }

    /// <summary>Start the section again: count in from the run-up before it.</summary>
    private void RestartPractice()
    {
        var pr = _practice!;
        pr.Pending = false;
        if (!PlayingLocal)
        {
            pr.FullSpeed();
        }

        LoadPractice();
        _clock.Set(pr.From, Now, running: false);
        BeginResume(); // pause, seek to the clock, count in, play
    }

    /// <summary>The section is over: score the lap and go round again.</summary>
    private void PracticeLap()
    {
        if (_tutorial != null)
        {
            LessonOver(); // Main.Tutorial.cs: a lesson is played once, then its page says how it went
            return;
        }

        var pr = _practice!;
        var pct = pr.Lap(P1.Judge.Notes);
        GD.Print($"[practice] lap {pr.Loops} of {pr.Label}: {pct?.ToString() ?? "-"}%");
        var line = pct is { } v ? $"{pr.Name} · {v}%" : pr.Name;
        Toast(line, pct >= 98 ? "Clean. Pause to speed it up or pick the next section." : $"Lap {pr.Loops}. Again from the top of the section.");
        RestartPractice();
    }

    /// <summary>Back to ordinary play: full speed, nothing to loop.</summary>
    private void EndPractice()
    {
        _practice = null;
        _clock.Rate = 1;
        _switch.Local.Rate = 1;
    }

    /// <summary>Back to practicing: the section from its start when something about it changed, else on from here.</summary>
    private void ResumePractice()
    {
        if (_practice!.Pending)
        {
            RestartPractice();
        }
        else
        {
            BeginResume();
        }
    }

    /// <summary>Paused in practice: change the section, speed or loop, then RESUME starts the section.</summary>
    private List<MenuEntry> PracticePauseMenu()
    {
        var pr = _practice!;
        var lap = pr.LastPct is { } last ? $"LAP {pr.Loops} · {last}%" : "";
        var list = new List<MenuEntry>
        {
            new("resume", new MenuItem("RESUME", lap, pr.Pending ? "Start the section." : "Count back in from here."), ResumePractice),
            new("section", new MenuItem("SECTION", pr.Label, "The part of the song to practice. Press to start it.", Adjustable: true),
                RestartPractice, d => pr.Move(d)),
        };

        if (PlayingLocal)
        {
            list.Add(new("speed", new MenuItem("SPEED", pr.SpeedLabel, "Slow the song down, same pitch. Notes come slower and the timing window feels wider.", Adjustable: true),
                () =>
                {
                    // Pressing it steps down and round again: only RESUME goes back to the song.
                    if (!pr.ChangeSpeed(-1))
                    {
                        pr.FullSpeed();
                    }
                }, d => pr.ChangeSpeed(d)));
        }

        list.Add(new("loop", new MenuItem("LOOP", pr.Loop ? "ON" : "OFF", pr.Loop ? "Go round the section until you pause." : "Play on from the section to the end of the song.", Adjustable: true),
            () => { pr.Loop = !pr.Loop; pr.Pending = true; }, _ => { pr.Loop = !pr.Loop; pr.Pending = true; }));
        list.Add(new("restart", new MenuItem("RESTART SECTION", "", "From the run-up before the section."), RestartPractice));
        list.Add(new("full", new MenuItem("PLAY FULL SONG", "", "Stop practicing: the whole song from the top, at full speed, saved as usual."), () =>
        {
            EndPractice();
            RestartSong();
        }));
        list.Add(new("songs", new MenuItem("BACK TO SONGS", "", "Leave the stage. The setlist opens on this song."), () => LeaveStage(toPart: false)));
        list.Add(new("quit", new MenuItem("QUIT TO MENU", "", "Leave the stage."), () => { EndPractice(); EnterMenu("Left the stage", ""); }));
        return list;
    }

    /// <summary>The pause menu's way into practice, under RESUME.</summary>
    private MenuEntry? PracticeEntry()
    {
        if (!CanPractice || _chart == null)
        {
            return null;
        }

        var sections = SectionBreakdown.SectionsOf(_chart);
        if (sections.Count == 0)
        {
            return null;
        }

        var here = sections[SectionBreakdown.IndexAt(sections, SongTimeAt(Now))];
        var hint = PlayingLocal
            ? "Loop this section, slow it down, or start from another. Practice isn't saved."
            : "Loop this section or start from another. Practice isn't saved. Slowing down needs the song's own audio.";
        return new MenuEntry("practice", new MenuItem("PRACTICE", here.Name.ToUpperInvariant(), hint), PracticeHere);
    }

    /// <summary>The results' way into practice: the weakest section, when there is one.</summary>
    private MenuEntry? PracticeWeakestEntry()
    {
        if (!CanPractice || _results?.Sections is not { Count: > 1 } sections || SectionBreakdown.Weakest(sections) is not { } weakest)
        {
            return null;
        }

        return new MenuEntry("practice", new MenuItem("PRACTICE", weakest.Name.ToUpperInvariant(),
                $"Loop {weakest.Name} ({SectionBreakdown.Clock(weakest.Start)}–{SectionBreakdown.Clock(weakest.End)}) until it's clean. Practice isn't saved."),
            () => PracticeFromResults(weakest.Start));
    }
}
