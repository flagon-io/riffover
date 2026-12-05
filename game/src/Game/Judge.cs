using System;
using System.Collections.Generic;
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

    public bool Resolved => Hit || Missed || Skipped;
    public double T => Note.T;
    public int Lane => Note.Lane;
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
///   the hit window. The frets may land a little after the strum (StrumGrace) and still count.
/// - HOPOs (fast notes after a different note) can be fretted without strumming, as long as
///   the note before was hit. Strumming them as well is fine.
/// - Overstrum (strum with nothing to hit) breaks the streak, but strum-bar bounce and
///   strumming an already-hammered note are ignored.
/// - Tap mode (keyboard): pressing the fret is the hit; ghost taps aren't punished.
/// - Multiplier steps up every 10 notes, max 4x. Sustains score while held, with a short
///   release grace so a twitch doesn't drop them.
/// - Surge: marked phrases fill the Surge meter by a quarter when every note in them is hit,
///   and the whammy on their sustains tops it up. With half a meter or more, activating Surge
///   doubles the multiplier until the meter drains (a full meter lasts 32 beats).
/// Pure C#: no Godot types.
/// </summary>
public sealed class Judge
{
    // Frets may go down this long after the strum and still make the hit.
    private const double StrumGrace = 0.07;

    // A second strum this soon after a hit (or a pending strum) is bounce, not an overstrum.
    private const double BounceGuard = 0.1;

    // Letting go of a sustain for less than this doesn't end it.
    private const double ReleaseGrace = 0.09;

    // Notes closer together than this start "together" (a chord).
    private const double ChordEpsilon = 0.012;

    // A single note this soon after a different single note is a HOPO (GH: 170/480 of a beat).
    private const double HopoBeatFraction = 0.354;

    private const int NotePoints = 50;

    // Surge: a phrase every SurgeEveryBeats, SurgeLenBeats long, worth a quarter meter.
    private const double SurgeEveryBeats = 48;
    private const double SurgeLenBeats = 8;
    private const double SurgeFirstAfterBeats = 16;
    private const int SurgeMinChords = 4;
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

    private sealed class Chord
    {
        public int Index;
        public double T;
        public int Mask;
        public int Lowest = 99;
        public bool Hopo;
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

    /// <summary>
    /// Diagnostics: how hits happened (strum on the note, strum completed by the fingers within
    /// StrumGrace, hammer-on/pull-off), and the frets held (bit 0 green … bit 4 orange) against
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

    /// <summary>For the screenshot harness: force the Surge state.</summary>
    public void DebugSetSurge(float meter, bool active)
    {
        SurgeMeter = meter;
        SurgeActive = active;
    }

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

    public void SetLeniency(Leniency leniency)
    {
        (HitWindow, PerfectWindow) = leniency switch
        {
            Leniency.Relaxed => (0.13, 0.055),
            Leniency.Strict => (0.075, 0.035),
            _ => (0.1, 0.045),
        };
    }

    /// <param name="beatLengthAt">Seconds per beat at a song time, for HOPO spacing (null: no HOPOs).</param>
    /// <param name="hopos">Mark fast single notes as HOPOs (guitar). Drums have none.</param>
    public void Load(IEnumerable<Note> notes, double playableFrom, Func<double, double>? beatLengthAt = null, bool hopos = true)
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
            if (last == null || n.T - last.T > ChordEpsilon || (last.Mask & (1 << n.Lane)) != 0)
            {
                last = new Chord { Index = _chords.Count, T = n.T };
                _chords.Add(last);
            }

            last.Notes.Add(n);
            last.Mask |= 1 << n.Lane;
            last.Lowest = Math.Min(last.Lowest, n.Lane);
        }

        if (beatLengthAt != null && hopos)
        {
            for (var i = 1; i < _chords.Count; i++)
            {
                var c = _chords[i];
                var prev = _chords[i - 1];
                var single = c.Notes.Count == 1 && prev.Notes.Count == 1;
                var gap = c.T - prev.T;
                c.Hopo = single && c.Mask != prev.Mask && gap > 0.02 && gap <= HopoBeatFraction * beatLengthAt(c.T);
                foreach (var n in c.Notes)
                {
                    n.Hopo = c.Hopo;
                }
            }
        }

        _beatLengthAt = beatLengthAt;
        MarkSurgePhrases(playableFrom);

        _cursor = 0;
        _sustainAccum = 0;
        _pendingStrum = double.NaN;
        _lastHitAt = double.NegativeInfinity;
        Score = Streak = MaxStreak = Hits = Perfects = Misses = Overstrums = WrongFretStrums = StrayStrums = 0;
        StrumHits = GraceHits = HopoHits = 0;
        StrumHitMasks.Clear();
        SurgeMeter = 0;
        SurgeActive = false;
        Playable = _notes.FindAll(n => !n.Skipped).Count;
    }

    /// <summary>Advance time: expire a pending strum and missed notes, score held sustains.</summary>
    public void Update(double songTime, double dt, bool[] held)
    {
        if (!double.IsNaN(_pendingStrum) && songTime - _pendingStrum > StrumGrace)
        {
            _pendingStrum = double.NaN;
            WrongFretStrums++;
            Overstrum();
        }

        while (_cursor < _chords.Count && _chords[_cursor].Resolved)
        {
            _cursor++;
        }

        for (var i = _cursor; i < _chords.Count; i++)
        {
            var c = _chords[i];
            if (c.T > songTime - HitWindow)
            {
                break;
            }

            if (c.Resolved)
            {
                continue;
            }

            foreach (var n in c.Notes)
            {
                if (!n.Resolved)
                {
                    n.Missed = true;
                    Misses++;
                    LoseSurgePhrase(n.SurgePhrase);
                    NoteMissed?.Invoke(n);
                }
            }

            Judged?.Invoke(new Judgement(JudgementKind.Miss, 0, c.Lowest, c.Hopo));
            BreakStreak();
        }

        UpdateSustains(songTime, dt, held);
        UpdateSurge(songTime, dt);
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
    /// Pick the Surge phrases: about every SurgeEveryBeats, the chords in the next SurgeLenBeats,
    /// if there are enough of them. Deterministic, so a chart always has the same phrases.
    /// </summary>
    private void MarkSurgePhrases(double playableFrom)
    {
        _surgeLeft.Clear();
        if (_beatLengthAt == null || _chords.Count == 0)
        {
            return;
        }

        var first = _chords.FindIndex(c => !c.Skipped);
        if (first < 0)
        {
            return;
        }

        var t = _chords[first].T + SurgeFirstAfterBeats * _beatLengthAt(_chords[first].T);
        var i = first;
        while (true)
        {
            while (i < _chords.Count && _chords[i].T < t)
            {
                i++;
            }

            if (i >= _chords.Count)
            {
                return;
            }

            var beat = _beatLengthAt(_chords[i].T);
            var start = _chords[i].T;
            var end = start + SurgeLenBeats * beat;
            var j = i;
            while (j < _chords.Count && _chords[j].T < end)
            {
                j++;
            }

            if (j - i >= SurgeMinChords)
            {
                var phrase = _surgeLeft.Count;
                var count = 0;
                for (var k = i; k < j; k++)
                {
                    foreach (var n in _chords[k].Notes)
                    {
                        n.SurgePhrase = phrase;
                        count++;
                    }
                }

                _surgeLeft.Add(count);
                t = start + SurgeEveryBeats * beat;
            }
            else
            {
                t = start + 4 * beat; // too sparse here: try a bar later
            }

            i = j;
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

                if (!held[n.Lane])
                {
                    if (double.IsNaN(n.ReleasedAt))
                    {
                        n.ReleasedAt = songTime;
                    }

                    if (songTime - n.ReleasedAt > ReleaseGrace)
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

    /// <summary>Strum mode: a strum at song time t with the given frets held.</summary>
    public void Strum(double t, bool[] held)
    {
        if (!double.IsNaN(_pendingStrum))
        {
            if (t - _pendingStrum < BounceGuard)
            {
                return; // strum-bar bounce while we wait for the frets
            }

            _pendingStrum = double.NaN;
            Overstrum();
        }

        var match = MatchingChord(t, held);
        if (match != null)
        {
            StrumHits++;
            NoteMasks(match, held);
            HitChord(match, t, counted: true);
            return;
        }

        if (OpenChordNear(t) != null)
        {
            // Wrong frets right now, but a note is here: give the fingers StrumGrace to land.
            _pendingStrum = t;
            return;
        }

        if (t - _lastHitAt < BounceGuard)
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

        // Hammer-on / pull-off: the earliest open note is a HOPO, the note before it was hit,
        // and the frets now match it.
        var c = OpenChordNear(t);
        if (c is { Hopo: true } && c.Index > 0 && _chords[c.Index - 1].AnyHit && FretsMatch(c, held))
        {
            HopoHits++;
            HitChord(c, t, counted: false);
        }
    }

    /// <summary>Tap mode: a fret pressed at song time t. Ghost taps aren't punished.</summary>
    public void Tap(double t, int lane)
    {
        for (var i = _cursor; i < _chords.Count; i++)
        {
            var c = _chords[i];
            if (c.T > t + HitWindow)
            {
                return;
            }

            if (c.T < t - HitWindow)
            {
                continue;
            }

            foreach (var n in c.Notes)
            {
                if (!n.Resolved && n.Lane == lane)
                {
                    RegisterHit(n, t);
                    _offsets.Add(t - n.T);
                    Judged?.Invoke(new Judgement(Grade(t - n.T), t - n.T, n.Lane, false));
                    return;
                }
            }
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

            if (!c.Resolved && c.T >= t - HitWindow)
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

            if (!c.Resolved && c.T >= t - HitWindow && FretsMatch(c, held))
            {
                return c;
            }
        }

        return null;
    }

    /// <summary>
    /// The chord's frets are down, nothing above its lowest fret that isn't in it. Frets below
    /// the chord may stay down (anchoring), for single notes and chords alike.
    /// </summary>
    private static bool FretsMatch(Chord c, bool[] held) => HeldMask(held) >> c.Lowest == c.Mask >> c.Lowest;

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
