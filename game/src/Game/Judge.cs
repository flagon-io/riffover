using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game;

public sealed class NoteState
{
    public NoteState(Note note)
    {
        Note = note;
    }

    public Note Note { get; }
    public bool Hit { get; set; }
    public bool Missed { get; set; }

    /// <summary>Notes before the playable start (e.g. intro we paused through) are ignored.</summary>
    public bool Skipped { get; set; }

    public bool SustainActive { get; set; }
    public double HitOffset { get; set; }

    /// <summary>Hammer-on / pull-off: can be played by fretting alone after the previous note was hit.</summary>
    public bool Hopo { get; set; }

    /// <summary>Which Surge phrase the note belongs to, or -1.</summary>
    public int SurgePhrase { get; set; } = -1;

    /// <summary>A note of its Surge phrase was missed, so the phrase no longer pays out.</summary>
    public bool SurgeLost { get; set; }

    /// <summary>Song time the sustain's fret was let go (for release grace), or NaN.</summary>
    public double ReleasedAt { get; set; } = double.NaN;

    /// <summary>A tap note: fretting it is a hit, no strum, even straight after a miss.</summary>
    public bool Tap { get; set; }

    /// <summary>In a lane marker (a roll, swell, tremolo or trill): played loosely, a late hit still counts.</summary>
    public bool InLane { get; set; }

    /// <summary>A drum fill's last note: with Surge ready, hitting it turns Surge on.</summary>
    public bool Activation { get; set; }

    /// <summary>Which solo the note is in, or -1.</summary>
    public int Solo { get; set; } = -1;

    public bool Resolved => Hit || Missed || Skipped;
    public double T => Note.T;
    public int Lane => Note.Lane;
    public bool Open => Note.Open;

    /// <summary>The note's bit in a chord mask: frets 0-4, open 5.</summary>
    public int Bit => Note.Open ? Judge.OpenBit : 1 << Note.Lane;
    public double End => Note.T + Note.Len;
}

/// <summary>How forgiving note timing is.</summary>
public enum Leniency
{
    Relaxed,
    Standard,
    Strict,
}

public enum JudgementKind
{
    Perfect,
    Good,
    Miss,
    Overstrum,
}

/// <summary>One scoring event, for the HUD's hit feedback.</summary>
public readonly record struct Judgement(JudgementKind Kind, double OffsetSec, int Lane, bool Hopo);

/// <summary>
/// Scoring rules, Guitar Hero style, tuned to feel forgiving rather than twitchy:
/// - Notes that start together are a chord and are played with one strum.
/// - Strum mode: hold the note's fret (lower frets may stay down: "anchoring") and strum within
///   the hit window. The frets may land a little after the strum (_strumGrace) and still count.
/// - HOPOs (fast notes after a different note) can be fretted without strumming, as long as
///   the note before was hit. Strumming them as well is fine. The natural rule is the
///   community's: a single note within the threshold of the previous chord, not on its lane
///   (after a chord: not one of its frets). A chart can force a note either way (forced HOPO /
///   forced strum), or turn the natural rule off and flag every HOPO itself (imported charts).
/// - Taps are HOPOs that need nothing before them: fret them at any time, even after a miss.
/// - Open notes are strummed with no frets held (letting go of every fret plays an open HOPO).
/// - Overstrum (strum with nothing to hit) breaks the streak, but strum-bar bounce and
///   strumming an already-hammered note are ignored.
/// - Tap mode (keyboard): pressing the fret is the hit; ghost taps aren't punished.
/// - Multiplier steps up every 10 notes, max 4x. Sustains score while held, with a short
///   release grace so a twitch doesn't drop them.
/// - Surge: the part's phrases (the chart's star power, or <see cref="SurgePlanner"/>'s when it
///   has none) fill the Surge meter by a quarter when every note in them is hit,
///   and the whammy on their sustains tops it up. With half a meter or more, activating Surge
///   doubles the multiplier until the meter drains (a full meter lasts 32 beats). On drums with
///   fills (<see cref="UseFills"/>), hitting a fill's last note while Surge is ready turns it on,
///   and missing that note then costs nothing.
/// - Lanes (<see cref="UseLanes"/>): notes in a roll, swell, tremolo or trill can be hit late (up
///   to <see cref="LaneLateWindow"/>), so fast notes only need to be played about as fast; a
///   trill's notes are played by fretting alone, like taps.
/// - Solos (<see cref="UseSolos"/>): when a solo ends, a bonus of 50 points a note hit, doubled
///   for hitting them all.
/// - A big rock ending (<see cref="UseBigRockEnding"/>): inside it the notes don't count and every
///   hit adds to a bonus, paid if the note after it is hit and lost if it's missed.
/// - Freestyle solos (<see cref="UseFreestyle"/>): inside one no note counts and nothing breaks the streak; every press
///   is played and scored by a <see cref="FreestyleRun"/>.
/// Pure C#: no Godot types.
/// </summary>
public sealed class Judge
{
    // Frets may go down this long after the strum and still make the hit. (These three: HIT FEEL, UseFeel.)
    private double _strumGrace = 0.07;

    // A second strum this soon after a hit (or a pending strum) is bounce, not an overstrum.
    private double _bounceGuard = 0.1;

    // Letting go of a sustain for less than this doesn't end it.
    private double _releaseGrace = 0.09;

    // Notes closer together than this start "together" (a chord).
    private const double ChordEpsilon = 0.012;

    /// <summary>The open note's bit in a chord mask (frets are bits 0-4).</summary>
    public const int OpenBit = 1 << 5;

    private const int FretBits = 0x1F;

    // Slack on the HOPO threshold, in beats, for times rounded to 0.1 ms.
    private const double HopoSlackBeats = 0.002;

    private const int NotePoints = 50;

    /// <summary>How late a note in a lane may be hit.</summary>
    public const double LaneLateWindow = 0.25;

    private const int SoloNotePoints = 50;
    private const int EndingHitPoints = 25;
    private const double EndingHitSpacing = 0.05;

    // Surge: a completed phrase is worth a quarter meter.
    private const float SurgePhraseFill = 0.25f;
    private const float SurgeWhammyPerSec = 0.06f;
    private const double SurgeFullBeats = 32;
    private const double SustainPointsPerSec = 25;

    private readonly List<NoteState> _notes = new();
    private readonly List<Chord> _chords = new();
    private readonly List<double> _offsets = new();
    private int _cursor;
    private double _sustainAccum;
    private double _pendingStrum = double.NaN;
    private double _lastHitAt = double.NegativeInfinity;
    private Func<double, double>? _beatLengthAt;
    private readonly List<int> _surgeLeft = new(); // unresolved notes per phrase
    private readonly List<(int Total, int Left, int Hit)> _solos = new();
    private readonly List<FreestyleRun> _freestyle = new();
    private IReadOnlyList<Phrase> _surgePhrases = Array.Empty<Phrase>();
    private int _freestyleMask = -1; // the frets of the note that's ringing, or -1
    private Phrase? _ending;
    private int _endingPoints;
    private double _lastEndingHit = double.NegativeInfinity;
    private Chord? _endingNote;

    private sealed class Chord
    {
        public int Index;
        public double T;
        public int Mask;
        public int Lowest = 99;
        public bool Hopo;
        public bool Tap;

        /// <summary>How late (seconds) the chord may still be hit, when that's more than the hit window (lanes).</summary>
        public double Late;
        public bool Open => (Mask & OpenBit) != 0;
        public readonly List<NoteState> Notes = new();

        public bool Resolved => Notes.TrueForAll(n => n.Resolved);
        public bool AnyHit => Notes.Exists(n => n.Hit);
        public bool Skipped => Notes.TrueForAll(n => n.Skipped);
    }

    public IReadOnlyList<NoteState> Notes => _notes;

    /// <summary>± seconds around a note that count as a hit.</summary>
    public double HitWindow { get; private set; } = 0.1;

    /// <summary>± seconds that count as a perfect hit.</summary>
    public double PerfectWindow { get; private set; } = 0.045;

    public int Score { get; private set; }
    public int Streak { get; private set; }
    public int MaxStreak { get; private set; }
    public int Hits { get; private set; }
    public int Perfects { get; private set; }
    public int Misses { get; private set; }
    public int Overstrums { get; private set; }

    /// <summary>Overstrums with a note in the window but the wrong frets held (diagnostics).</summary>
    public int WrongFretStrums { get; private set; }

    /// <summary>Overstrums with no note anywhere near (diagnostics).</summary>
    public int StrayStrums { get; private set; }

    /// <summary>Taps (keyboard tap mode, drums) that hit no note. The score ignores them.</summary>
    public int GhostTaps { get; private set; }

    /// <summary>How early or late each strummed or tapped hit was, in song seconds (positive = late).</summary>
    public IReadOnlyList<double> Offsets => _offsets;

    /// <summary>
    /// Diagnostics: how hits happened (strum on the note, strum completed by the fingers within
    /// _strumGrace, hammer-on/pull-off), and the frets held (bit 0 green … bit 4 orange) against
    /// the chord's frets on each strummed hit. Logged after a song to check fret rules on real guitars.
    /// </summary>
    public int StrumHits { get; private set; }
    public int GraceHits { get; private set; }
    public int HopoHits { get; private set; }
    public Dictionary<(int Held, int Chord), int> StrumHitMasks { get; } = new();
    /// <summary>The streak multiplier, 1..4, before Surge.</summary>
    public int BaseMultiplier => Math.Min(4, 1 + Streak / 10);

    /// <summary>What scoring uses: doubled while Surge is on.</summary>
    public int Multiplier => BaseMultiplier * (SurgeActive ? 2 : 1);

    /// <summary>0..1.</summary>
    public float SurgeMeter { get; private set; }

    public bool SurgeActive { get; private set; }

    public bool SurgeReady => !SurgeActive && SurgeMeter >= 0.5f;

    /// <summary>Set each frame from the guitar's whammy bar (pressed or not).</summary>
    public bool Whammy { get; set; }

    /// <summary>Fires when every note of a Surge phrase was hit.</summary>
    public event Action? SurgePhraseCompleted;

    /// <summary>Fires with true when Surge starts and false when it runs out.</summary>
    public event Action<bool>? SurgeChanged;

    /// <summary>After <see cref="Load"/>: a song that starts with some Surge in hand.</summary>
    public void StartWithSurge(float meter) => SurgeMeter = Math.Clamp(meter, 0, 1);

    /// <summary>For the screenshot harness: force the Surge state.</summary>
    public void DebugSetSurge(float meter, bool active)
    {
        SurgeMeter = meter;
        SurgeActive = active;
    }

    /// <summary>A solo finished: notes hit, notes in it, and the bonus scored.</summary>
    public event Action<int, int, int>? SoloEnded;

    /// <summary>A note was played in a freestyle solo; null when it was let go.</summary>
    public event Action<FreestyleNote?>? FreestylePlayed;

    public event Action<FreestyleResult>? FreestyleEnded;

    /// <summary>Song time is inside a freestyle solo.</summary>
    public bool InFreestyle(double t) => _freestyle.Exists(f => f.Phrase.Contains(t));

    /// <summary>The big rock ending was settled: whether it paid, and its points.</summary>
    public event Action<bool, int>? EndingSettled;

    /// <summary>The solo being played (the next note to play is in it): notes hit so far and notes in it, or null outside solos.</summary>
    public (int Hit, int Total)? ActiveSolo
    {
        get
        {
            var next = _cursor < _chords.Count ? _chords[_cursor].Notes.Find(n => !n.Resolved) ?? _chords[_cursor].Notes[0] : null;
            return next is { Solo: >= 0 } && next.Solo < _solos.Count ? (_solos[next.Solo].Hit, _solos[next.Solo].Total) : null;
        }
    }

    /// <summary>The big rock ending's bonus so far (0 outside one, or after it's settled).</summary>
    public int EndingPoints => _endingNote != null ? _endingPoints : 0;

    /// <summary>Song time is inside the big rock ending.</summary>
    public bool InEnding(double t) => _ending != null && _ending.Contains(t);

    /// <summary>Turn Surge on, if there's enough meter. True if it started.</summary>
    public bool ActivateSurge()
    {
        if (!SurgeReady)
        {
            return false;
        }

        SurgeActive = true;
        SurgeChanged?.Invoke(true);
        return true;
    }

    public int Playable { get; private set; }

    public double Accuracy => Hits + Misses == 0 ? 0 : (double)Hits / (Hits + Misses);

    /// <summary>Average timing of strummed/tapped hits in seconds (positive = late), once there are enough.</summary>
    public double? MeanOffsetSec
    {
        get
        {
            if (_offsets.Count < 16)
            {
                return null;
            }

            // Trimmed mean: drop the outer quarter on each side so flubs don't skew it.
            var sorted = new List<double>(_offsets);
            sorted.Sort();
            var cut = sorted.Count / 4;
            double sum = 0;
            for (var i = cut; i < sorted.Count - cut; i++)
            {
                sum += sorted[i];
            }

            return sum / (sorted.Count - 2 * cut);
        }
    }

    public event Action<NoteState>? NoteHit;
    public event Action<NoteState>? NoteMissed;
    public event Action? Overstrummed;
    public event Action<Judgement>? Judged;

    /// <summary>Fires with the streak length that was lost, when a streak breaks.</summary>
    public event Action<int>? StreakBroken;

    /// <summary>Fires at every 25-note streak milestone.</summary>
    public event Action<int>? StreakMilestone;

    /// <summary>
    /// The hit window (± seconds, as early as late) and the Perfect window. Standard narrows with difficulty, like the
    /// classic guitar games and their open-source successors: ±100 ms on Easy down to ±70 ms on Expert (140 ms in all),
    /// drums 5 ms wider; Relaxed adds 30 ms, Strict takes 10 off. A wide window on Expert made hits feel mushy rather
    /// than locked to the beat.
    /// </summary>
    public static (double Hit, double Perfect) Windows(Leniency leniency, Difficulty difficulty, bool drums)
    {
        var (hit, perfect) = difficulty switch
        {
            Difficulty.Easy => (0.100, 0.050),
            Difficulty.Medium => (0.090, 0.045),
            Difficulty.Hard => (0.080, 0.040),
            _ => (0.070, 0.038), // Expert, Expert+
        };
        if (drums)
        {
            hit += 0.005;
        }

        return leniency switch
        {
            Leniency.Relaxed => (hit + 0.030, perfect + 0.010),
            Leniency.Strict => (hit - 0.010, perfect - 0.005),
            _ => (hit, perfect),
        };
    }

    /// <param name="speed">How fast the song plays (1.5 = half again as fast). Every window is that much longer in song time, so a player has as long as ever.</param>
    /// <param name="extraMs">Added to the hit window, both ways (the tour's LOOSE HANDS).</param>
    /// <param name="feel">HIT FEEL: the player's own hit window and graces, or null for the standard ones.</param>
    public void SetLeniency(Leniency leniency, Difficulty difficulty = Difficulty.Expert, bool drums = false, double speed = 1, HitFeel? feel = null, int extraMs = 0)
    {
        var (hit, perfect) = Windows(leniency, difficulty, drums);
        feel ??= HitFeel.Standard;
        if (feel.HitMs > 0)
        {
            (hit, perfect) = (feel.HitMs / 1000.0, Math.Min(perfect, feel.HitMs / 1000.0 * 0.55)); // wider hits, never easier Perfects
        }

        hit += extraMs / 1000.0;
        (_strumGrace, _releaseGrace, _bounceGuard) = (feel.StrumMs / 1000.0, feel.ReleaseMs / 1000.0, feel.BounceMs / 1000.0);
        (HitWindow, PerfectWindow, _speed) = (hit * speed, perfect * speed, speed);
    }

    private double _speed = 1;

    /// <param name="beatLengthAt">Seconds per beat at a song time, for HOPO spacing (null: no natural HOPOs).</param>
    /// <param name="hopos">Guitar-style: HOPOs, taps and open notes count. Drums have none.</param>
    /// <param name="hopoThreshold">The chart's natural HOPO threshold in beats (<see cref="Chart.HopoThreshold"/>): null for Riffover's, 0 for none.</param>
    /// <param name="surge">The part's Surge phrases: the chart's own, or <see cref="SurgePlanner"/>'s. None when null.</param>
    public void Load(IEnumerable<Note> notes, double playableFrom, Func<double, double>? beatLengthAt = null, bool hopos = true,
        double? hopoThreshold = null, IReadOnlyList<Phrase>? surge = null)
    {
        _notes.Clear();
        _chords.Clear();
        _offsets.Clear();
        foreach (var n in notes)
        {
            _notes.Add(new NoteState(n) { Skipped = n.T < playableFrom });
        }

        _notes.Sort((a, b) => a.T != b.T ? a.T.CompareTo(b.T) : a.Lane.CompareTo(b.Lane));
        foreach (var n in _notes)
        {
            var last = _chords.Count > 0 ? _chords[^1] : null;
            var bit = hopos ? n.Bit : 1 << n.Lane;
            if (last == null || n.T - last.T > ChordEpsilon || (last.Mask & bit) != 0)
            {
                last = new Chord { Index = _chords.Count, T = n.T };
                _chords.Add(last);
            }

            last.Notes.Add(n);
            last.Mask |= bit;
            last.Lowest = Math.Min(last.Lowest, n.Open && hopos ? 0 : n.Lane);
        }

        if (hopos)
        {
            var threshold = hopoThreshold ?? Chart.DefaultHopoThreshold;
            for (var i = 0; i < _chords.Count; i++)
            {
                var c = _chords[i];
                var forcedHopo = c.Notes.Exists(n => n.Note.Hopo);
                var forcedStrum = c.Notes.Exists(n => n.Note.Strum);
                c.Tap = c.Notes.Exists(n => n.Note.Tap);
                var natural = false;
                if (i > 0 && threshold > 0 && beatLengthAt != null && !forcedStrum)
                {
                    var prev = _chords[i - 1];
                    var single = (c.Mask & (c.Mask - 1)) == 0;
                    var prevSingle = (prev.Mask & (prev.Mask - 1)) == 0;
                    var gap = c.T - prev.T;
                    natural = single && (prevSingle ? c.Mask != prev.Mask : (prev.Mask & c.Mask) == 0)
                        && gap > 0.02 && gap <= (threshold + HopoSlackBeats) * beatLengthAt(c.T);
                }

                c.Hopo = c.Tap || forcedHopo || natural;
                foreach (var n in c.Notes)
                {
                    n.Hopo = c.Hopo;
                    n.Tap = c.Tap;
                }
            }
        }

        _beatLengthAt = beatLengthAt;
        UseSurgePhrases(_surgePhrases = surge ?? Array.Empty<Phrase>());
        _solos.Clear();
        _freestyle.Clear();
        _ended = null;
        _freestyleMask = -1;
        _ending = null;
        _endingNote = null;
        _endingPoints = 0;
        _lastEndingHit = double.NegativeInfinity;

        _cursor = 0;
        _sustainAccum = 0;
        _pendingStrum = double.NaN;
        _lastHitAt = double.NegativeInfinity;
        Score = Streak = MaxStreak = Hits = Perfects = Misses = Overstrums = WrongFretStrums = StrayStrums = GhostTaps = 0;
        StrumHits = GraceHits = HopoHits = 0;
        StrumHitMasks.Clear();
        SurgeMeter = 0;
        SurgeActive = false;
        Playable = _notes.FindAll(n => !n.Skipped).Count;
    }

    /// <summary>What a run has earned so far, carried across a mid-song part change (<see cref="Tally"/>, <see cref="Resume"/>).</summary>
    public sealed record JudgeTally(int Score, int Streak, int MaxStreak, int Hits, int Perfects, int Misses, int Overstrums, int WrongFretStrums,
        int StrayStrums, int StrumHits, int GraceHits, int HopoHits, float SurgeMeter, bool SurgeActive, double[] Offsets, int Judged);

    /// <summary>The run so far: score, streak, counts, Surge, timing, and how many notes have been judged.</summary>
    public JudgeTally Tally() => new(Score, Streak, MaxStreak, Hits, Perfects, Misses, Overstrums, WrongFretStrums, StrayStrums, StrumHits, GraceHits,
        HopoHits, SurgeMeter, SurgeActive, _offsets.ToArray(), _notes.Count(n => n.Hit || n.Missed));

    /// <summary>
    /// Carries a run on after loading another part mid-song (call after <see cref="Load"/> with
    /// <c>playableFrom</c> at the switch, and the Use* calls): the score, streak, counts and Surge go on
    /// from <paramref name="tally"/>, and the notes already judged still count toward the total.
    /// </summary>
    public void Resume(JudgeTally tally)
    {
        (Score, Streak, MaxStreak, Hits, Perfects, Misses, Overstrums) =
            (tally.Score, tally.Streak, tally.MaxStreak, tally.Hits, tally.Perfects, tally.Misses, tally.Overstrums);
        (WrongFretStrums, StrayStrums, StrumHits, GraceHits, HopoHits) =
            (tally.WrongFretStrums, tally.StrayStrums, tally.StrumHits, tally.GraceHits, tally.HopoHits);
        SurgeMeter = tally.SurgeMeter;
        SurgeActive = tally.SurgeActive;
        _offsets.Clear();
        _offsets.AddRange(tally.Offsets);
        Playable += tally.Judged;
    }

    /// <summary>Advance time: expire a pending strum and missed notes, score held sustains.</summary>
    public void Update(double songTime, double dt, bool[] held)
    {
        if (!double.IsNaN(_pendingStrum) && songTime - _pendingStrum > _strumGrace * _speed)
        {
            WrongFretStrums += PendingStrumMissed() ? 1 : 0;
        }

        while (_cursor < _chords.Count && _chords[_cursor].Resolved)
        {
            _cursor++;
        }

        // With LATE FRETS above the standard, a note waits for the fingers of a strum that was on time. The standard feel
        // doesn't, and can't: the website judges its replays the same way.
        var due = !double.IsNaN(_pendingStrum) && _strumGrace * 1000 > HitFeel.Standard.StrumMs + 0.5 ? _pendingStrum : songTime;
        for (var i = _cursor; i < _chords.Count; i++)
        {
            var c = _chords[i];
            if (c.T > due - HitWindow)
            {
                break;
            }

            if (c.Resolved || c.T > due - LateOf(c))
            {
                continue;
            }

            // A fill's last note missed with Surge ready costs nothing (the fill was a way in, not a test).
            var free = SurgeReady && c.Notes.Exists(n => n.Activation);
            foreach (var n in c.Notes)
            {
                if (!n.Resolved)
                {
                    if (free)
                    {
                        n.Skipped = true;
                        continue;
                    }

                    n.Missed = true;
                    Misses++;
                    LoseSurgePhrase(n.SurgePhrase);
                    SoloNoteDone(n, hit: false);
                    NoteMissed?.Invoke(n);
                }
            }

            if (c == _endingNote)
            {
                SettleEnding(paid: false);
            }

            if (free)
            {
                continue;
            }

            Judged?.Invoke(new Judgement(JudgementKind.Miss, 0, c.Lowest, c.Hopo));
            BreakStreak();
        }

        UpdateSustains(songTime, dt, held);
        UpdateSurge(songTime, dt);
        while (_freestyle.Count > 0 && songTime > _freestyle[0].End)
        {
            EndFreestyle(_freestyle[0]);
        }
    }

    private void UpdateSurge(double songTime, double dt)
    {
        if (!SurgeActive)
        {
            return;
        }

        var beat = _beatLengthAt?.Invoke(songTime) ?? 0.5;
        SurgeMeter -= (float)(dt / (SurgeFullBeats * Math.Clamp(beat, 0.25, 1.5)));
        if (SurgeMeter <= 0)
        {
            SurgeMeter = 0;
            SurgeActive = false;
            SurgeChanged?.Invoke(false);
        }
    }

    /// <summary>
    /// The part's lane markers (call after <see cref="Load"/>): their notes may be hit up to
    /// <see cref="LaneLateWindow"/> late, so a roll or tremolo is played by keeping up rather than
    /// hitting each note on time. With <paramref name="trillsAsTaps"/> (guitar), a double lane's
    /// notes are played by fretting alone, like taps.
    /// </summary>
    public void UseLanes(IReadOnlyList<LaneMarker>? lanes, bool trillsAsTaps)
    {
        foreach (var lane in lanes ?? Array.Empty<LaneMarker>())
        {
            foreach (var c in _chords.Where(c => lane.Contains(c.T)))
            {
                c.Late = LaneLateWindow * _speed;
                if (trillsAsTaps && lane.Kind == LaneKind.Double)
                {
                    c.Tap = c.Hopo = true;
                }

                foreach (var n in c.Notes)
                {
                    n.InLane = true;
                    n.Tap |= c.Tap;
                    n.Hopo |= c.Hopo;
                }
            }
        }
    }

    /// <summary>
    /// Drum fills (call after <see cref="Load"/>): each fill's last note (the latest note in it, its
    /// end included) is an activation note. With Surge ready, hitting it turns Surge on.
    /// </summary>
    public void UseFills(IReadOnlyList<Phrase>? fills)
    {
        foreach (var fill in fills ?? Array.Empty<Phrase>())
        {
            var last = _chords.LastOrDefault(c => c.T >= fill.T - 0.0005 && c.T <= fill.T + fill.Len + 0.0005);
            foreach (var n in last?.Notes ?? new List<NoteState>())
            {
                n.Activation = !n.Skipped;
            }
        }
    }

    /// <summary>The part's solos (call after <see cref="Load"/>): a bonus when each one ends.</summary>
    public void UseSolos(IReadOnlyList<Phrase>? solos)
    {
        _solos.Clear();
        foreach (var solo in (solos ?? Array.Empty<Phrase>()).OrderBy(p => p.T))
        {
            var members = _notes.Where(n => !n.Skipped && n.Solo < 0 && solo.Contains(n.T)).ToList();
            if (members.Count == 0)
            {
                continue;
            }

            foreach (var n in members)
            {
                n.Solo = _solos.Count;
            }

            _solos.Add((members.Count, members.Count, 0));
        }
    }

    /// <summary>
    /// Solos to play freely (call right after <see cref="Load"/>, before the other Use calls): their notes don't count, and
    /// a solo played well makes up for the Surge phrases that were in it.
    /// </summary>
    public void UseFreestyle(IReadOnlyList<Phrase> solos, Func<double, double> beatAt)
    {
        foreach (var solo in solos.OrderBy(p => p.T))
        {
            var inside = _notes.Where(n => !n.Skipped && solo.Contains(n.T)).ToList();
            if (inside.Count == 0)
            {
                continue; // behind us already (a difficulty change mid-song)
            }

            foreach (var n in inside)
            {
                n.Skipped = true;
            }

            _freestyle.Add(new FreestyleRun(solo, inside.Count, beatAt, _speed));
        }

        foreach (var n in _notes)
        {
            n.SurgePhrase = -1;
        }

        UseSurgePhrases(_surgePhrases);
        Playable = _notes.FindAll(n => !n.Skipped).Count;
    }

    private void EndFreestyle(FreestyleRun run)
    {
        _freestyle.Remove(run);
        _ended = run;
        _freestyleMask = -1;
        var result = run.Finish();
        Score += result.Bonus;
        if (result.Rating >= 0.4 && _surgePhrases.Any(p => run.Phrase.Contains(p.T)))
        {
            SurgeMeter = Math.Min(1f, SurgeMeter + SurgePhraseFill);
        }

        FreestylePlayed?.Invoke(null);
        FreestyleEnded?.Invoke(result);
    }

    private FreestyleRun? _ended; // the last one, for a strum just past its end

    /// <summary>A press with no charted note for it: played, when it's in (or right at the edge of) a freestyle solo. True when it was.</summary>
    private bool FreestylePress(double t, int mask, bool strum)
    {
        var run = _freestyle.Find(f => f.Takes(t));
        if (run == null)
        {
            return strum && _ended != null && _ended.Takes(t) && OpenChordNear(t) == null; // just after the end: free, and silent
        }

        if (!run.Phrase.Contains(t))
        {
            return strum && OpenChordNear(t) == null; // just before the start. With a note here, it's that note's strum, frets a moment behind
        }

        if (!strum)
        {
            // Fretting alone: a hammer-on or pull-off while a note rings, and letting go of every fret stops it.
            if (_freestyleMask < 0 || Top(mask) == Top(_freestyleMask))
            {
                return true;
            }

            if (mask == 0)
            {
                _freestyleMask = -1;
                FreestylePlayed?.Invoke(null);
                return true;
            }
        }

        _freestyleMask = mask;
        var note = run.Play(t, mask, legato: !strum);
        Score += note.Points * Multiplier;
        FreestylePlayed?.Invoke(note);
        return true;
    }

    private static int Top(int mask) => mask == 0 ? -1 : System.Numerics.BitOperations.Log2((uint)mask);

    /// <summary>
    /// A big rock ending (call after <see cref="Load"/>): the notes inside it don't count; every hit
    /// in it adds <see cref="EndingHitPoints"/>, paid when the first note after it is hit.
    /// </summary>
    public void UseBigRockEnding(Phrase? ending)
    {
        _ending = null;
        _endingNote = null;
        _endingPoints = 0;
        if (ending == null)
        {
            return;
        }

        foreach (var n in _notes.Where(n => ending.Contains(n.T)))
        {
            n.Skipped = true;
        }

        _endingNote = _chords.FirstOrDefault(c => c.T >= ending.T + ending.Len - 0.0005 && !c.Skipped);
        if (_endingNote != null)
        {
            _ending = ending;
        }

        Playable = _notes.FindAll(n => !n.Skipped).Count;
    }

    /// <summary>A hit inside the big rock ending: adds to its bonus. True when the input was used up by it.</summary>
    private bool EndingHit(double t)
    {
        if (_ending == null || _endingNote == null || !_ending.Contains(t))
        {
            return false;
        }

        if (t - _lastEndingHit >= EndingHitSpacing)
        {
            _endingPoints += EndingHitPoints;
            _lastEndingHit = t;
        }

        return true;
    }

    private void SettleEnding(bool paid)
    {
        if (_endingNote == null)
        {
            return;
        }

        var points = _endingPoints;
        _endingNote = null;
        _ending = null;
        if (paid)
        {
            Score += points;
        }

        EndingSettled?.Invoke(paid, points);
    }

    private void SoloNoteDone(NoteState n, bool hit)
    {
        if (n.Solo < 0 || n.Solo >= _solos.Count)
        {
            return;
        }

        var (total, left, hits) = _solos[n.Solo];
        left--;
        hits += hit ? 1 : 0;
        _solos[n.Solo] = (total, left, hits);
        if (left == 0)
        {
            var bonus = hits * SoloNotePoints * (hits == total ? 2 : 1);
            Score += bonus;
            SoloEnded?.Invoke(hits, total, bonus);
        }
    }

    /// <summary>The part's Surge phrases: a phrase is the notes starting inside it; empty ones are dropped.</summary>
    private void UseSurgePhrases(IReadOnlyList<Phrase> phrases)
    {
        _surgeLeft.Clear();
        foreach (var p in phrases.OrderBy(p => p.T))
        {
            var members = _notes.Where(n => !n.Skipped && n.SurgePhrase < 0 && p.Contains(n.T)).ToList();
            if (members.Count == 0)
            {
                continue;
            }

            foreach (var n in members)
            {
                n.SurgePhrase = _surgeLeft.Count;
            }

            _surgeLeft.Add(members.Count);
        }
    }

    private void LoseSurgePhrase(int phrase)
    {
        if (phrase < 0 || _surgeLeft[phrase] < 0)
        {
            return;
        }

        _surgeLeft[phrase] = -1;
        foreach (var n in _notes)
        {
            if (n.SurgePhrase == phrase)
            {
                n.SurgeLost = true;
            }
        }
    }

    private void SurgeNoteHit(NoteState n)
    {
        var p = n.SurgePhrase;
        if (p < 0 || _surgeLeft[p] <= 0)
        {
            return;
        }

        if (--_surgeLeft[p] == 0)
        {
            SurgeMeter = Math.Min(1f, SurgeMeter + SurgePhraseFill);
            SurgePhraseCompleted?.Invoke();
        }
    }

    private void UpdateSustains(double songTime, double dt, bool[] held)
    {
        // Sustains trail behind the cursor, so scan back over recent chords.
        var start = Math.Max(0, _cursor - 24);
        for (var i = start; i < _chords.Count && _chords[i].T <= songTime; i++)
        {
            foreach (var n in _chords[i].Notes)
            {
                if (!n.SustainActive)
                {
                    continue;
                }

                if (songTime >= n.End)
                {
                    n.SustainActive = false;
                    continue;
                }

                // Open sustains need no fret; any other needs its own.
                if (!n.Open && !held[n.Lane])
                {
                    if (double.IsNaN(n.ReleasedAt))
                    {
                        n.ReleasedAt = songTime;
                    }

                    if (songTime - n.ReleasedAt > _releaseGrace * _speed)
                    {
                        n.SustainActive = false;
                    }

                    continue;
                }

                n.ReleasedAt = double.NaN;
                if (Whammy && n.SurgePhrase >= 0 && !n.SurgeLost)
                {
                    SurgeMeter = Math.Min(1f, SurgeMeter + (float)dt * SurgeWhammyPerSec);
                }

                _sustainAccum += dt * SustainPointsPerSec * Multiplier;
                if (_sustainAccum >= 1)
                {
                    var whole = (int)_sustainAccum;
                    Score += whole;
                    _sustainAccum -= whole;
                }
            }
        }
    }

    /// <summary>The frets never came. Beside a freestyle solo that's still part of playing freely.</summary>
    private bool PendingStrumMissed()
    {
        var t = _pendingStrum;
        _pendingStrum = double.NaN;
        if (_freestyle.Exists(f => f.Takes(t)) || _ended?.Takes(t) == true)
        {
            return false;
        }

        Overstrum();
        return true;
    }

    /// <summary>Strum mode: a strum at song time t with the given frets held.</summary>
    public void Strum(double t, bool[] held)
    {
        if (EndingHit(t))
        {
            return;
        }

        if (!double.IsNaN(_pendingStrum))
        {
            if (t - _pendingStrum < _bounceGuard * _speed)
            {
                return; // strum-bar bounce while we wait for the frets
            }

            PendingStrumMissed();
        }

        var match = MatchingChord(t, held);
        if (match != null)
        {
            StrumHits++;
            NoteMasks(match, held);
            HitChord(match, t, counted: true);
            return;
        }

        if (FreestylePress(t, HeldMask(held) & FretBits, strum: true))
        {
            return;
        }

        if (OpenChordNear(t) != null)
        {
            // Wrong frets right now, but a note is here: give the fingers _strumGrace to land.
            _pendingStrum = t;
            return;
        }

        if (t - _lastHitAt < _bounceGuard * _speed)
        {
            return; // bounce after a hit, or strumming a note that was already hammered on
        }

        StrayStrums++;
        Overstrum();
    }

    /// <summary>Strum mode: frets changed at song time t (press or release). Completes pending strums and HOPOs.</summary>
    public void FretsChanged(double t, bool[] held)
    {
        if (!double.IsNaN(_pendingStrum))
        {
            var strum = _pendingStrum;
            var match = MatchingChord(strum, held);
            if (match != null)
            {
                _pendingStrum = double.NaN;
                GraceHits++;
                NoteMasks(match, held);
                HitChord(match, strum, counted: true);
            }

            return;
        }

        // Hammer-on / pull-off: the earliest unplayed note is a HOPO, the note before it was hit
        // (or it's the first), and the frets now match it. A tap needs nothing before it.
        var c = OpenChordNear(t);
        if (c is { Hopo: true } && (c.Tap || c.Index == 0 || _chords[c.Index - 1].AnyHit) && FretsMatch(c, held))
        {
            HopoHits++;
            HitChord(c, t, counted: false);
            return;
        }

        FreestylePress(t, HeldMask(held) & FretBits, strum: false);
    }

    /// <summary>
    /// Keyboard tap mode: the strum key plays an open note (there's no fret to press for one).
    /// Ignored when no open note is in the window.
    /// </summary>
    public void TapOpen(double t)
    {
        if (EndingHit(t))
        {
            return;
        }

        var c = OpenChordNear(t);
        if (c is { Open: true } && (c.Mask & FretBits) == 0)
        {
            HitChord(c, t, counted: true);
        }
        else if (!FreestylePress(t, 0, strum: true))
        {
            GhostTaps++;
        }
    }

    /// <summary>Tap mode: a fret pressed at song time t. Ghost taps aren't punished.</summary>
    public void Tap(double t, int lane)
    {
        if (EndingHit(t))
        {
            return;
        }

        for (var i = _cursor; i < _chords.Count; i++)
        {
            var c = _chords[i];
            if (c.T > t + HitWindow)
            {
                break;
            }

            if (c.T < t - LateOf(c))
            {
                continue;
            }

            foreach (var n in c.Notes)
            {
                if (!n.Resolved && !n.Open && n.Lane == lane)
                {
                    RegisterHit(n, t);
                    _offsets.Add(t - n.T);
                    Judged?.Invoke(new Judgement(Grade(t - n.T), t - n.T, n.Lane, false));
                    return;
                }
            }
        }

        if (!FreestylePress(t, 1 << lane, strum: true))
        {
            GhostTaps++;
        }
    }

    private Chord? OpenChordNear(double t)
    {
        for (var i = _cursor; i < _chords.Count; i++)
        {
            var c = _chords[i];
            if (c.T > t + HitWindow)
            {
                return null;
            }

            if (!c.Resolved && c.T >= t - LateOf(c))
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>The earliest open chord in the window that the held frets play.</summary>
    private Chord? MatchingChord(double t, bool[] held)
    {
        for (var i = _cursor; i < _chords.Count; i++)
        {
            var c = _chords[i];
            if (c.T > t + HitWindow)
            {
                return null;
            }

            if (!c.Resolved && c.T >= t - LateOf(c) && FretsMatch(c, held))
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>
    /// The chord's frets are down, nothing above its lowest fret that isn't in it. Frets below
    /// the chord may stay down (anchoring), for single notes and chords alike. An open note
    /// wants no fret at all; an open note in a chord with frets wants exactly those frets
    /// (no anchoring), as the community's engines play them.
    /// </summary>
    private static bool FretsMatch(Chord c, bool[] held)
    {
        var mask = HeldMask(held) & FretBits;
        var frets = c.Mask & FretBits;
        if (c.Open)
        {
            return mask == frets;
        }

        return mask >> c.Lowest == frets >> c.Lowest;
    }

    private static int HeldMask(bool[] held)
    {
        var mask = 0;
        for (var i = 0; i < held.Length; i++)
        {
            if (held[i])
            {
                mask |= 1 << i;
            }
        }

        return mask;
    }

    private void NoteMasks(Chord c, bool[] held)
    {
        var key = (HeldMask(held), c.Mask);
        StrumHitMasks[key] = StrumHitMasks.GetValueOrDefault(key) + 1;
    }

    private double LateOf(Chord c) => Math.Max(HitWindow, c.Late);

    private JudgementKind Grade(double offset) => Math.Abs(offset) <= PerfectWindow ? JudgementKind.Perfect : JudgementKind.Good;

    private void HitChord(Chord c, double t, bool counted)
    {
        foreach (var n in c.Notes)
        {
            if (!n.Resolved)
            {
                RegisterHit(n, t);
            }
        }

        var offset = t - c.T;
        if (counted)
        {
            _offsets.Add(offset);
        }

        _lastHitAt = t;
        Judged?.Invoke(new Judgement(Grade(offset), offset, c.Lowest, c.Hopo && !counted));
    }

    private void RegisterHit(NoteState n, double t)
    {
        n.Hit = true;
        n.HitOffset = t - n.T;
        n.SustainActive = n.Note.Len > 0.15;
        n.ReleasedAt = double.NaN;
        Hits++;
        if (Math.Abs(n.HitOffset) <= PerfectWindow)
        {
            Perfects++;
        }

        Streak++;
        MaxStreak = Math.Max(MaxStreak, Streak);
        Score += NotePoints * Multiplier;
        SurgeNoteHit(n);
        SoloNoteDone(n, hit: true);
        if (n.Activation && SurgeReady)
        {
            ActivateSurge();
        }

        if (_endingNote != null && _endingNote.Notes.Contains(n))
        {
            SettleEnding(paid: true);
        }

        NoteHit?.Invoke(n);

        if (Streak % 25 == 0)
        {
            StreakMilestone?.Invoke(Streak);
        }
    }

    private void Overstrum()
    {
        Overstrums++;
        Overstrummed?.Invoke();
        Judged?.Invoke(new Judgement(JudgementKind.Overstrum, 0, -1, false));
        BreakStreak();
    }

    private void BreakStreak()
    {
        if (Streak > 0)
        {
            StreakBroken?.Invoke(Streak);
        }

        Streak = 0;
    }
}
