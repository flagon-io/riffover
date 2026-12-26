using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// LEARN TO PLAY: a few short lessons on the real stage, one thing at a time (frets and strumming, long notes, chords,
/// hammer-ons, Surge), then a short song that can't be failed, then on to free songs. On drums it teaches the pads and the
/// kick instead. Each lesson has a page to read first, and nothing starts until START. A lesson is a practice run
/// (Main.Practice.cs) on the tutorial's own song (<see cref="TutorialSong"/>, made in code), so nothing is saved or
/// uploaded. While it plays, a line of coaching follows what the player is doing wrong. Offered at the end of the
/// first-time setup, on the main menu until something's been played, and always in Settings → HELP. One player.
/// </summary>
public partial class Main
{
    private enum TutorialStage
    {
        Offer,
        Ready,
        Retry,
        End,
    }

    private sealed class TutorialRun
    {
        public required bool Drums;
        public required TutorialSong Song;

        /// <summary>The song's sound being made (a second or so, off the main thread).</summary>
        public required Task<(short[] Backing, short[] Part)> Audio;

        /// <summary>Player 1's part before it, given back at the end: the tutorial never changes their settings.</summary>
        public required Part PartBefore;

        public TutorialStage Stage;
        public int Index;
        public int? LastPct;

        /// <summary>START was pressed while the sound was still being made.</summary>
        public bool Waiting;

        /// <summary>When the page opened: presses left over from playing don't choose anything on it.</summary>
        public double PageAt;

        // Coaching: the line on show and when it went up, and the judge's counts when it was last looked at.
        public string Coach = "";
        public bool CoachGood;
        public double CoachAt;
        public int Misses, Wrong, Stray, Strums;
        public bool SurgeUsed;
    }

    private const double TutorialGuardSec = 0.8;

    /// <summary>This much of a lesson hit moves on to the next one.</summary>
    private const int TutorialPassPct = 60;

    private TutorialRun? _tutorial;

    /// <summary>A lesson is on stage (or paused).</summary>
    private bool TutorialPlaying => _tutorial != null && _phase is Phase.Intro or Phase.Playing or Phase.Paused;

    /// <summary>A page has just opened after playing: a fret or strum still coming in isn't an answer to it.</summary>
    private bool TutorialGuarded => _phase == Phase.Tutorial && _tutorial is { Stage: not TutorialStage.Offer } t && Now - t.PageAt < TutorialGuardSec;

    /// <summary>Nothing played yet on this PC, and the tutorial not finished either.</summary>
    private bool NewPlayer => !_settings.TutorialDone && _scores.Songs.Count == 0;

    private TutorialLesson TutorialLessonNow => _tutorial!.Song.Lessons[_tutorial.Index];

    /// <summary>The lessons this player gets: hammer-ons mean nothing on a keyboard that never strums.</summary>
    private bool TutorialSkips(TutorialLesson l) => l.Id == TutorialSong.HammerOns && _controls.TapMode;

    private MenuEntry TutorialEntry() => new("tutorial", new MenuItem("LEARN TO PLAY",
            Hint: "About three minutes, on the stage: frets and strumming, long notes, chords, hammer-ons, Surge, then a short song you can't fail. Drums get their own lessons."),
        () => EnterTutorial(offer: false));

    private void EnterTutorial(bool offer)
    {
        if (InRoom || Multi)
        {
            Toast("LEARN TO PLAY is for one player", InRoom ? "Leave the room first." : "Have the other players leave on the PLAY screen first.");
            return;
        }

        var drums = (_controllerDrums && !_controllerGuitar) || DemoArg("--tutorial") == "drums";
        var song = new TutorialSong(drums);
        _tutorial = new TutorialRun { Drums = drums, Song = song, Audio = Task.Run(song.Render), PartBefore = P1.Part };
        GD.Print($"[tutorial] opened ({(drums ? "drums" : _controls.TapMode ? "keyboard" : "guitar")})");
        GoTutorial(offer ? TutorialStage.Offer : TutorialStage.Ready);
    }

    private void GoTutorial(TutorialStage stage)
    {
        var t = _tutorial!;
        t.Stage = stage;
        t.Waiting = false;
        t.PageAt = Now;
        _phase = Phase.Tutorial;
        _controls.ClearQueue();
        _menuSel.Remove(Phase.Tutorial); // the way forward is always first
    }

    /// <summary>The tutorial is over, however it was left (EnterMenu): the player's own part comes back.</summary>
    private void EndTutorial()
    {
        if (_tutorial is not { } t)
        {
            return;
        }

        P1.Part = t.PartBefore;
        _tutorial = null;
        GD.Print("[tutorial] closed");
    }

    private void TutorialBack()
    {
        if (_tutorial!.Stage is TutorialStage.Offer or TutorialStage.End)
        {
            LeaveTutorial();
            return;
        }

        // Asked: Red is also a fret, and one press too many shouldn't end the lesson.
        AskFirst(new ConfirmQuestion("LEAVE LEARN TO PLAY?", "It's on the main menu, and in Settings → HELP, whenever you want it.", "LEAVE", "", "Learn to play") { Danger = false }, LeaveTutorial);
    }

    private void LeaveTutorial()
    {
        if (_tutorial?.Stage == TutorialStage.End)
        {
            EnterMenu("", "");
            return;
        }

        EnterMenu(_tutorial?.Stage == TutorialStage.Offer ? "You're all set" : "Left the lesson", "LEARN TO PLAY is in Settings → HELP whenever you want it.");
    }

    // --- Playing a lesson ----------------------------------------------------------

    private void StartLesson()
    {
        var t = _tutorial!;
        if (!t.Audio.IsCompleted)
        {
            t.Waiting = true; // TickTutorial starts it as soon as the sound is there
            return;
        }

        if (!PlayingLocal && !ActivateTutorialSong(t))
        {
            EnterMenu("LEARN TO PLAY couldn't start", _switch.Local.LastError ?? "The game couldn't play its own song.");
            return;
        }

        P1.Part = new Part(t.Drums ? Instrument.Drums : Instrument.Guitar, Difficulty.Easy);
        t.Misses = t.Wrong = t.Stray = t.Strums = 0;
        t.SurgeUsed = false;
        Coach(LessonLine(), good: false);
        _practiceAt = TutorialLessonNow.Start;
        GD.Print($"[tutorial] {TutorialLessonNow.Id}");
        StartIntro(t.Song.Chart, KeyOf(_bridge.Current), _bridge.Current);
    }

    private bool ActivateTutorialSong(TutorialRun t)
    {
        if (!t.Audio.IsCompletedSuccessfully)
        {
            GD.PrintErr($"[tutorial] {t.Audio.Exception?.GetBaseException().Message}");
            return false;
        }

        if (_switch.System.Current.State == Bridge.PlaybackState.Playing)
        {
            _ = _switch.System.PauseAsync();
        }

        static AudioStreamWav Stream(short[] pcm)
        {
            var data = new byte[pcm.Length * 2];
            Buffer.BlockCopy(pcm, 0, data, 0, data.Length);
            return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = TutorialSong.SampleRate, Stereo = true, Data = data };
        }

        var (backing, part) = t.Audio.Result;
        var stem = Chart.Key(t.Drums ? Instrument.Drums : Instrument.Guitar);
        if (!_switch.Local.Load(TutorialSong.Title, TutorialSong.Artist, t.Song.Chart.DurationSec, new List<(string, AudioStream)> { ("song", Stream(backing)), (stem, Stream(part)) }))
        {
            return false;
        }

        _switch.UseLocal = true;
        _candidateKey = KeyOf(_bridge.Current);
        _candidateSince = Now - TrackSettleSec;
        return true;
    }

    /// <summary>The lesson's bars are over (PracticeLap): on to the next page, or the same one again.</summary>
    private void LessonOver()
    {
        var t = _tutorial!;
        var lesson = TutorialLessonNow;
        t.LastPct = _practice?.Lap(P1.Judge.Notes) ?? 0;
        LogJudge();
        LeaveLessonStage();
        var passed = lesson.Id == TutorialSong.Song || (lesson.Id == TutorialSong.Surge ? t.SurgeUsed : t.LastPct >= TutorialPassPct);
        GD.Print($"[tutorial] {lesson.Id}: {t.LastPct}%{(lesson.Id == TutorialSong.Surge ? t.SurgeUsed ? ", Surge used" : ", no Surge" : "")}");
        if (!passed)
        {
            GoTutorial(TutorialStage.Retry);
            return;
        }

        _crowd.Cheer(lesson.Id == TutorialSong.Song ? 1f : 0.5f);
        NextLesson();
    }

    private void LeaveLessonStage()
    {
        _ = _bridge.PauseAsync();
        EndPractice();
        _crowd.SongEnded();
        _clock.Set(_clock.PositionAt(Now), Now, running: false);
    }

    private void NextLesson()
    {
        var t = _tutorial!;
        do
        {
            t.Index++;
        }
        while (t.Index < t.Song.Lessons.Count && TutorialSkips(TutorialLessonNow));

        if (t.Index < t.Song.Lessons.Count)
        {
            GoTutorial(TutorialStage.Ready);
            return;
        }

        t.Index = t.Song.Lessons.Count - 1;
        _settings.TutorialDone = true;
        _settings.Save();
        GoTutorial(TutorialStage.End);
    }

    private void TickTutorial()
    {
        if (_tutorial is { Waiting: true, Audio.IsCompleted: true } && Asking == null)
        {
            StartLesson();
        }
        else if (DemoBot && !TutorialGuarded && _tutorial is { Waiting: false, Stage: not TutorialStage.End })
        {
            Confirm();
        }
    }

    // --- Coaching --------------------------------------------------------------------

    private bool TutorialPad => _controls.LastInputWasGuitar;

    private string SurgePress => TutorialPad ? "TILT YOUR GUITAR UP, OR PRESS SELECT" : "PRESS SHIFT";

    private void Coach(string line, bool good)
    {
        var t = _tutorial!;
        if (t.Coach != line)
        {
            t.Coach = line;
            t.CoachAt = Now;
        }

        t.CoachGood = good;
    }

    /// <summary>What to do, said once more while the notes come in.</summary>
    private string LessonLine() => (TutorialLessonNow.Id, _tutorial!.Drums, _controls.TapMode) switch
    {
        (TutorialSong.FirstNotes, true, _) => "HIT THE PAD AS ITS NOTE CROSSES THE LINE",
        (TutorialSong.FirstNotes, _, true) => "PRESS THE KEY AS THE NOTE CROSSES THE LINE",
        (TutorialSong.FirstNotes, _, _) => "HOLD THE FRET, THEN STRUM AS THE NOTE CROSSES THE LINE",
        (TutorialSong.LongNotes, _, _) => "KEEP HOLDING UNTIL THE TAIL RUNS OUT",
        (TutorialSong.Chords, _, true) => "TWO NOTES SIDE BY SIDE: PRESS BOTH KEYS TOGETHER",
        (TutorialSong.Chords, _, _) => "TWO NOTES SIDE BY SIDE: HOLD BOTH, STRUM ONCE",
        (TutorialSong.HammerOns, _, _) => "STRUM THE FIRST ONE, THEN JUST PRESS THE NEXT FRET",
        (TutorialSong.Kick, _, _) => "THE WIDE BAR IS THE KICK: PRESS THE PEDAL" + (TutorialPad ? "" : " (SPACE)"),
        (TutorialSong.TwoHands, _, _) => "TWO AT ONCE: HIT THEM TOGETHER",
        (TutorialSong.Surge, _, _) => "HIT EVERY GLOWING NOTE TO FILL YOUR SURGE",
        _ => "THIS ONE'S YOURS. YOU CAN'T FAIL IT",
    };

    /// <summary>Every frame of a lesson: a line about what's going wrong, held long enough to read, or the lesson's own.</summary>
    private void TickCoach()
    {
        if (_tutorial is not { } t || _phase != Phase.Playing)
        {
            return;
        }

        var j = P1.Judge;
        t.SurgeUsed |= j.SurgeActive;
        if (j.SurgeActive)
        {
            Coach("SURGE! EVERYTHING YOU HIT COUNTS DOUBLE", good: true);
            return;
        }

        if (j.SurgeReady && TutorialLessonNow.Id is TutorialSong.Surge or TutorialSong.Song)
        {
            if (DemoBot && !t.Drums)
            {
                TryActivateSurge(0, "bot");
            }

            Coach(t.Drums ? $"SURGE IS READY: HIT THE LAST NOTE OF THE MARKED FILL{(TutorialPad ? "" : ", OR PRESS SHIFT")}" : $"SURGE IS READY: {SurgePress}", good: true);
            return;
        }

        // New mistakes of one kind since the last look: say that. Two misses in a row, so one slip isn't lectured.
        var strums = j.StrumHits + j.GraceHits + j.Overstrums;
        var line = "";
        if (t.Drums || _controls.TapMode)
        {
            if (j.Misses >= t.Misses + 2)
            {
                line = t.Drums ? "WAIT FOR THE NOTE TO REACH THE LINE, THEN HIT ITS PAD" : "WAIT FOR THE NOTE TO REACH THE LINE, THEN PRESS ITS KEY";
            }
        }
        else if (j.WrongFretStrums >= t.Wrong + 2)
        {
            line = "MATCH THE COLOR: HOLD THE NOTE'S FRET BEFORE YOU STRUM";
        }
        else if (j.StrayStrums >= t.Stray + 2)
        {
            line = "TOO SOON OR TOO LATE: STRUM RIGHT AS IT CROSSES THE LINE";
        }
        else if (j.Misses >= t.Misses + 2)
        {
            line = strums > t.Strums ? "STRUM ONCE FOR EVERY NOTE, RIGHT ON THE LINE" : "HOLDING THE FRET ISN'T ENOUGH: STRUM TOO";
        }

        if (line.Length > 0)
        {
            (t.Misses, t.Wrong, t.Stray, t.Strums) = (j.Misses, j.WrongFretStrums, j.StrayStrums, strums);
            Coach(line, good: false);
        }
        else if (j.Streak >= 4 && Now - t.CoachAt > 1.5)
        {
            (t.Misses, t.Wrong, t.Stray, t.Strums) = (j.Misses, j.WrongFretStrums, j.StrayStrums, strums);
            Coach(j.Streak >= 10 ? $"{j.Streak / 10 * 10} IN A ROW! YOUR SCORE IS MULTIPLYING" : "THAT'S IT!", good: true);
        }
        else if (Now - t.CoachAt > 5)
        {
            Coach(LessonLine(), good: false);
        }
    }

    // --- Menus -----------------------------------------------------------------------

    private List<MenuEntry> TutorialMenu()
    {
        var t = _tutorial!;
        var last = t.Index == t.Song.Lessons.Count - 1;
        var start = new MenuEntry("start", new MenuItem(t.Waiting ? "TUNING UP…" : "START", Hint: "It counts you in first."), StartLesson);
        var skip = new MenuEntry("skip", new MenuItem(last ? "SKIP THE SONG" : "SKIP THIS ONE"), NextLesson);
        var leave = new MenuEntry("leave", new MenuItem("LEAVE"), TutorialBack);
        return t.Stage switch
        {
            TutorialStage.Offer => new()
            {
                new("start", new MenuItem("SHOW ME", Hint: "You can skip any part of it, or leave whenever you like."), () => GoTutorial(TutorialStage.Ready)),
                new("leave", new MenuItem("I KNOW HOW TO PLAY", Hint: "Straight to the main menu. It stays in Settings → HELP."), LeaveTutorial),
            },
            TutorialStage.Retry => new() { new("start", new MenuItem("TRY AGAIN"), StartLesson), new("skip", new MenuItem("MOVE ON"), NextLesson), leave },
            TutorialStage.End => new()
            {
                new("songs", new MenuItem("GET FREE SONGS", Hint: "EXPLORE has free songs with hand-made charts. Download one and it plays right here."), () => { EnterMenu("", ""); EnterExplore(); }),
                new("start", new MenuItem("PLAY IT AGAIN"), StartLesson),
                new("leave", new MenuItem("MAIN MENU"), LeaveTutorial),
            },
            _ => new() { start, skip, leave },
        };
    }

    /// <summary>Paused in a lesson: its own short menu, not practice's.</summary>
    private List<MenuEntry> TutorialPauseMenu() => new()
    {
        new("resume", new MenuItem("RESUME", "", "Count back in from here."), BeginResume),
        new("restart", new MenuItem("START IT AGAIN", "", "From the first note."), () =>
        {
            _tutorial!.SurgeUsed = false;
            (_tutorial.Misses, _tutorial.Wrong, _tutorial.Stray, _tutorial.Strums) = (0, 0, 0, 0);
            Coach(LessonLine(), good: false);
            RestartPractice();
        }),
        new("skip", new MenuItem(TutorialLessonNow.Id == TutorialSong.Song ? "SKIP THE SONG" : "SKIP THIS ONE"), () =>
        {
            LeaveLessonStage();
            _tutorial!.LastPct = null;
            NextLesson();
        }),
        new("leave", new MenuItem("LEAVE LEARN TO PLAY", "", "To the main menu. It's in Settings → HELP whenever you want it."), LeaveTutorial),
    };

    // --- The pages --------------------------------------------------------------------

    private void BuildTutorialHud(HudModel m)
    {
        var t = _tutorial!;
        var lessons = t.Song.Lessons.Where(l => !TutorialSkips(l)).ToList();
        ClearGuidedPage(m);
        m.CalEyebrow = "RIFFOVER";
        m.CalHeader = "LEARN TO PLAY";
        var lesson = TutorialLessonNow;
        if (t.Stage == TutorialStage.Offer)
        {
            m.CalTitle = "FIRST TIME? START HERE";
            m.CalLede = t.Drums
                ? "About three minutes: the pads, the kick and Surge, one at a time, then a short song. You can't fail any of it."
                : "About three minutes: notes, chords, hammer-ons and Surge, one at a time, then a short song. You can't fail any of it.";
            return;
        }

        if (t.Stage == TutorialStage.End)
        {
            m.CalTitle = "YOU CAN PLAY!";
            m.CalLede = "That's everything you need. Start songs on EASY, and move up when it stops being hard. NO FAIL is in Settings → GAMEPLAY if the crowd gets rough.";
            m.CalStatus = t.LastPct is { } song ? $"YOU HIT {song}% OF THE SONG" : "";
            return;
        }

        m.CalLesson = LessonPicture(lesson);
        m.CalStep = $"{Math.Max(0, lessons.IndexOf(lesson)) + 1} OF {lessons.Count}";
        if (t.Stage == TutorialStage.Retry)
        {
            var surge = lesson.Id == TutorialSong.Surge;
            m.CalTitle = surge ? "SURGE DIDN'T GO OFF" : $"YOU HIT {t.LastPct}%. ONCE MORE?";
            m.CalLede = surge
                ? t.Drums ? "Hit every glowing note in a group to fill it. When the meter's half full, play the marked fill through to its last note." : $"Hit every glowing note in a group to fill it. When it's ready, {(TutorialPad ? "tilt the neck straight up, or press Select" : "press Shift")}."
                : "Everyone misses at first. Look at the line, not at your hands.";
            if (lesson.Id == TutorialSong.FirstNotes)
            {
                m.CalPoints = new[] { "On time, but it still says miss? Your TV or speakers may be running behind. Settings → CALIBRATION fixes that in a minute." };
            }

            return;
        }

        m.CalStatus = t.Index > 0 && t.LastPct is { } pct ? $"{pct}% ON THE LAST ONE" : "";
        (m.CalTitle, m.CalLede, m.CalPoints) = LessonPage(lesson.Id, t.Drums);
    }

    private void LessonSongLine(HudModel m)
    {
        var l = TutorialLessonNow;
        if (l.Id != TutorialSong.Song)
        {
            m.Title = LessonPage(l.Id, _tutorial!.Drums).Title;
            m.Artist = "Learn to play";
        }

        m.SongDuration = l.End - l.Start;
        m.SongTime = Math.Clamp(m.SongTime - l.Start, 0, m.SongDuration);
        m.SongProgress = m.SongTime / m.SongDuration;
    }

    private (TutorialLesson For, bool Tap, bool Pad, LessonDemo Demo)? _lessonPicture;

    /// <summary>The lesson's first bars, for the picture beside it. Kept until the page or the controller changes.</summary>
    private LessonDemo LessonPicture(TutorialLesson lesson)
    {
        var (tap, pad) = (_controls.TapMode, TutorialPad);
        if (_lessonPicture is { } kept && ReferenceEquals(kept.For, lesson) && kept.Tap == tap && kept.Pad == pad)
        {
            return kept.Demo;
        }

        var t = _tutorial!;
        var instrument = t.Drums ? Instrument.Drums : Instrument.Guitar;
        // Hammer-ons get interesting in the fourth bar; the song's first bar is empty.
        var skip = lesson.Id switch { TutorialSong.HammerOns => 2, TutorialSong.Song => 9, TutorialSong.TwoHands => 2, _ => 0 };
        const double bar = 2.4;
        const double lead = 1.2; // so the first note is seen coming
        var from = lesson.Start + skip * bar;
        var length = 3 * bar;
        var surge = t.Song.Chart.SurgeFor(instrument, Difficulty.Easy) ?? new List<Phrase>();
        var notes = t.Song.Chart.NotesFor(instrument, Difficulty.Easy).Where(n => n.T >= from - 0.01 && n.T < from + length - 0.01)
            .Select(n => new LessonNote(n.T - from + lead, n.Lane, n.Len, n.Hopo, surge.Any(p => p.Contains(n.T)))).ToList();
        var keys = pad ? Array.Empty<string>() : t.Drums ? new[] { "D", "F", "J", "K" } : new[] { "A", "S", "D", "F", "G" };
        var demo = new LessonDemo(notes, length + lead, keys, !tap, t.Drums);
        _lessonPicture = (lesson, tap, pad, demo);
        return demo;
    }

    private (string Title, string Lede, string[] Points) LessonPage(string id, bool drums)
    {
        var tap = _controls.TapMode && !drums;
        var pad = TutorialPad;
        return id switch
        {
            TutorialSong.FirstNotes when drums => ("HIT THE PADS", "Notes slide toward you. Each color is a pad.", new[]
            {
                pad ? "Red is your snare, yellow is the next one along." : "On the keyboard, D F J K are the pads and Space is the kick.",
                "Hit the pad just as its note crosses the bright line.",
            }),
            TutorialSong.Kick => ("NOW THE KICK", "The wide bar across the whole track is the kick drum.", new[]
            {
                pad ? "Press the pedal as the bar crosses the line." : "Press Space as the bar crosses the line.",
                "Then trade off: kick, red, kick, red. That's most of rock music.",
            }),
            TutorialSong.TwoHands => ("TWO AT ONCE", "Notes on the same line are hit together.", new[] { "Kick and yellow, then red and yellow.", "Keep yellow going like a clock. The rest falls in around it." }),
            TutorialSong.Surge => ("SURGE", "Your comeback: it doubles your score and wins the crowd back.", new[]
            {
                "Glowing notes come in groups. Hit every one in a group and your Surge meter fills a little.",
                drums ? "Half full, it's ready: a fill lights up on the track. Play it through to the last note, and Surge goes off." + (pad ? "" : " Shift works too.")
                    : pad ? "Half full, it's ready: tilt the neck straight up, or press Select." : "Half full, it's ready: press Shift.",
            }),
            TutorialSong.Song => ("PLAY A SONG", "Soundcheck: forty seconds, everything you just learned. You can't fail it.", Array.Empty<string>()),
            TutorialSong.LongNotes => ("LONG NOTES", "Some notes have a tail.", new[]
            {
                tap ? "Press as the note crosses the line, and keep the key down." : "Strum once as the note crosses the line, and keep the fret down.",
                "Let go when the tail runs out. The longer you hold, the more it scores.",
            }),
            TutorialSong.Chords => ("CHORDS", "Two notes side by side are played as one.", new[]
            {
                tap ? "Press both keys at the same time." : "Hold both frets first, then strum once.",
                "Two frets, one shape: slide it up a fret for the next one.",
            }),
            TutorialSong.HammerOns => ("HAMMER-ONS", "Notes with an all-white top don't need a strum.", new[]
            {
                "Strum the first note.",
                "Keep that fret down and press the next one as it crosses the line. No strum.",
                "Miss the first, and you'll have to strum to get going again.",
            }),
            _ when tap => ("YOUR FIRST NOTES", "Notes slide toward you. Each color is a key: A is green, S is red, D is yellow.", new[]
            {
                "Rest three fingers on A, S and D.",
                "Press the key just as its note crosses the bright line.",
            }),
            _ => ("YOUR FIRST NOTES", "Notes slide toward you. Each color is a fret" + (pad ? ": green is the one nearest the end of the neck." : ": hold A for green, S for red, D for yellow. Enter strums."), new[]
            {
                "Hold down the fret that matches the next note. There's time.",
                "Strum, up or down, just as the note crosses the bright line.",
            }),
        };
    }
}
