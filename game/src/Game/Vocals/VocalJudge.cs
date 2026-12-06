using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game.Vocals;

/// <summary>How a sung phrase went, from nothing to everything.</summary>
public enum VocalRating
{
    Missed,
    Messy,
    Okay,
    Good,
    Great,
    Perfect,
}

/// <summary>One lyric phrase as the judge scores it: its notes, and how much of them has been sung.</summary>
public sealed class VocalPhrase
{
    public double Start { get; init; }
    public double End { get; init; }

    /// <summary>Indexes into the part's notes.</summary>
    public IReadOnlyList<int> Notes { get; init; } = Array.Empty<int>();

    /// <summary>A Surge phrase: singing it well fills the Surge meter.</summary>
    public bool Surge { get; init; }

    /// <summary>Seconds of its notes to sing (spoken ones included).</summary>
    public double Singable { get; init; }

    /// <summary>Seconds sung in tune so far (partly in tune counts partly).</summary>
    public double Credit { get; internal set; }

    public bool Settled { get; internal set; }

    public VocalRating Rating { get; internal set; }

    /// <summary>The points it scored when it settled.</summary>
    public int Points { get; internal set; }
}

/// <summary>A settled phrase, for the banner and the crowd.</summary>
public readonly record struct VocalPhraseResult(int Index, VocalRating Rating, double Fill, int Points, bool Surge);

/// <summary>
/// Scores singing against a <see cref="VocalPart"/>, phrase by phrase. The game feeds it pitch
/// readings (<see cref="PitchReading"/>, already moved back by the microphone's latency) in song
/// time; each reading inside a note earns the time since the last reading, in full when the pitch
/// is within the difficulty's tolerance of the note, partly just outside it, in any octave (a
/// low voice sings a high part an octave down). A slide's target glides from the note before it.
/// Spoken notes earn their time for being heard at all. When a phrase ends it's settled: its
/// fill is the credit over the share of it the difficulty asks for (half on Easy, 80% on
/// Expert), which gives its rating and points, keeps or breaks the streak (a phrase at Good or
/// better keeps it), feeds the crowd meter one note at a time, and fills Surge on a Surge
/// phrase. Surge is turned on with <see cref="ActivateSurge"/>, or by singing out between
/// phrases when it's ready (no button needed on a microphone). Percussion notes aren't scored.
/// Engine-free and deterministic: the same readings always score the same.
/// </summary>
public sealed class VocalJudge
{
    /// <summary>Points per note of a phrase sung in full, before the multiplier (a guitar note is worth the same).</summary>
    public const int NotePoints = 50;

    /// <summary>A phrase at this fill or better keeps the streak, counts as hit, and completes a Surge phrase.</summary>
    public const double KeepsStreak = 0.6;

    /// <summary>A reading counts toward a note this early or late (the window of a sung syllable is loose).</summary>
    public const double NoteGrace = 0.06;

    /// <summary>The longest gap between readings that still earns credit (a stall isn't singing).</summary>
    private const double MaxStep = 0.05;

    /// <summary>A phrase is settled this long after its end, so late readings still count.</summary>
    private const double SettleAfter = NoteGrace + 0.04;

    /// <summary>A spoken note counts when it's at least this loud, voiced or not (dBFS).</summary>
    public const double SpokenDb = -45;

    /// <summary>Singing out this loud between phrases turns a ready Surge on (dBFS).</summary>
    public const double SurgeShoutDb = -30;

    private const float SurgePhraseFill = 0.25f;
    private const double SurgeFullBeats = 32;

    private VocalPart _part = new();
    private readonly List<VocalPhrase> _phrases = new();
    private double[] _noteCredit = Array.Empty<double>();
    private double[] _noteSingable = Array.Empty<double>();
    private Func<double, double>? _beatLengthAt;
    private int _cursor;
    private int _settleCursor;
    private double _lastReadingT = double.NaN;
    private double _lastAdvance = double.NaN;
    private double _creditTotal, _needTotal;

    public Difficulty Difficulty { get; private set; } = Difficulty.Expert;

    /// <summary>Full credit within this many semitones of the note, none from a semitone further out.</summary>
    public double Tolerance { get; private set; }

    /// <summary>The share of a phrase's singable time that fills it.</summary>
    public double Need { get; private set; }

    public Health? Health { get; set; }

    public IReadOnlyList<VocalNote> Notes => _part.Notes;
    public IReadOnlyList<VocalPhrase> Phrases => _phrases;

    public int Score { get; private set; }
    public int Streak { get; private set; }
    public int MaxStreak { get; private set; }

    /// <summary>Phrases kept (Good or better) and lost.</summary>
    public int Hits { get; private set; }
    public int Misses { get; private set; }

    /// <summary>Phrases sung Perfect.</summary>
    public int Perfects { get; private set; }

    /// <summary>Phrases in the part (what Hits and Misses count toward).</summary>
    public int Playable => _phrases.Count;

    public int BaseMultiplier => Math.Min(4, 1 + Streak);
    public int Multiplier => BaseMultiplier * (SurgeActive ? 2 : 1);

    public float SurgeMeter { get; private set; }
    public bool SurgeActive { get; private set; }
    public bool SurgeReady => !SurgeActive && SurgeMeter >= 0.5f;

    /// <summary>Singing out between phrases turns a ready Surge on.</summary>
    public bool VoiceActivatesSurge { get; set; } = true;

    /// <summary>Credit over need across settled phrases, 0 to 1.</summary>
    public double Accuracy => _needTotal <= 0 ? 0 : _creditTotal / _needTotal;

    /// <summary>The latest reading fed in, for the pitch cursor.</summary>
    public PitchReading? LastReading { get; private set; }

    /// <summary>The phrase being sung at the last reading or advance, or null between phrases.</summary>
    public VocalPhrase? CurrentPhrase { get; private set; }

    public event Action<VocalPhraseResult>? PhraseSettled;
    public event Action? SurgePhraseCompleted;
    public event Action<bool>? SurgeChanged;
    public event Action<int>? StreakBroken;

    public static double ToleranceFor(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => 3.0,
        Difficulty.Medium => 2.0,
        Difficulty.Hard => 1.25,
        _ => 0.75,
    };

    public static double NeedFor(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => 0.5,
        Difficulty.Medium => 0.6,
        Difficulty.Hard => 0.7,
        _ => 0.8,
    };

    public static VocalRating RatingFor(double fill) => fill switch
    {
        >= 0.999 => VocalRating.Perfect,
        >= 0.8 => VocalRating.Great,
        >= KeepsStreak => VocalRating.Good,
        >= 0.4 => VocalRating.Okay,
        >= 0.15 => VocalRating.Messy,
        _ => VocalRating.Missed,
    };

    public static string Words(VocalRating rating) => rating switch
    {
        VocalRating.Perfect => "PERFECT!",
        VocalRating.Great => "GREAT",
        VocalRating.Good => "GOOD",
        VocalRating.Okay => "OK",
        VocalRating.Messy => "MESSY",
        _ => "MISSED",
    };

    /// <summary>A new song: the part to sing, how strictly, and the tempo (for how fast Surge drains).</summary>
    public void Load(VocalPart part, Difficulty difficulty, Func<double, double>? beatLengthAt = null)
    {
        _part = part;
        Difficulty = difficulty;
        Tolerance = ToleranceFor(difficulty);
        Need = NeedFor(difficulty);
        _beatLengthAt = beatLengthAt;
        _phrases.Clear();
        _noteCredit = new double[part.Notes.Count];
        _noteSingable = part.Notes.Select(n => Math.Max(0.05, n.Len)).ToArray();
        _cursor = _settleCursor = 0;
        _lastReadingT = _lastAdvance = double.NaN;
        _creditTotal = _needTotal = 0;
        Score = Streak = MaxStreak = Hits = Misses = Perfects = 0;
        SurgeMeter = 0;
        SurgeActive = false;
        LastReading = null;
        CurrentPhrase = null;

        foreach (var (start, end, notes) in Group(part))
        {
            _phrases.Add(new VocalPhrase
            {
                Start = start,
                End = end,
                Notes = notes,
                Surge = part.Surge.Any(s => s.T < end && s.T + s.Len > start),
                Singable = notes.Sum(i => _noteSingable[i]),
            });
        }
    }

    /// <summary>For screenshots: a Surge meter to show.</summary>
    public void DebugSetSurge(float meter) => SurgeMeter = meter;

    /// <summary>A difficulty change mid-song: phrases already sung stay as they were; what's left is judged at the new one.</summary>
    public void SetDifficulty(Difficulty difficulty)
    {
        Difficulty = difficulty;
        Tolerance = ToleranceFor(difficulty);
        Need = NeedFor(difficulty);
    }

    /// <summary>Notes into phrases: the chart's, or (when it has none) runs split at gaps of 1.5 s.</summary>
    private static IEnumerable<(double Start, double End, List<int> Notes)> Group(VocalPart part)
    {
        var notes = part.Notes;
        var taken = new bool[notes.Count];
        var groups = new List<(double, double, List<int>)>();
        foreach (var p in part.Phrases.OrderBy(p => p.T))
        {
            var inside = Enumerable.Range(0, notes.Count).Where(i => !taken[i] && notes[i].T >= p.T - 1e-6 && notes[i].T < p.T + p.Len).ToList();
            if (inside.Count == 0)
            {
                continue;
            }

            inside.ForEach(i => taken[i] = true);
            groups.Add((p.T, Math.Max(p.T + p.Len, inside.Max(i => notes[i].T + notes[i].Len)), inside));
        }

        // Notes no phrase covers make their own, split where the singer would breathe.
        List<int>? run = null;
        for (var i = 0; i < notes.Count; i++)
        {
            if (taken[i])
            {
                continue;
            }

            if (run != null && notes[i].T - (notes[run[^1]].T + notes[run[^1]].Len) > 1.5)
            {
                groups.Add(Span(run));
                run = null;
            }

            (run ??= new List<int>()).Add(i);
        }

        if (run != null)
        {
            groups.Add(Span(run));
        }

        return groups.Where(g => g.Item3.Exists(i => !notes[i].Spoken || notes[i].Len > 0)).OrderBy(g => g.Item1);

        (double, double, List<int>) Span(List<int> idx) => (notes[idx[0]].T, idx.Max(i => notes[i].T + notes[i].Len), idx);
    }

    /// <summary>The pitch a note asks for at time <paramref name="t"/>: a slide glides there from the note before.</summary>
    public double TargetAt(int index, double t)
    {
        var n = _part.Notes[index];
        if (!n.Slide || index == 0)
        {
            return n.Pitch;
        }

        var from = _part.Notes[index - 1].Pitch;
        var frac = n.Len <= 0 ? 1 : Math.Clamp((t - n.T) / n.Len, 0, 1);
        return from + (n.Pitch - from) * frac;
    }

    /// <summary>How far a sung pitch is from a target, in semitones, in whichever octave is closest.</summary>
    public static double OctaveDistance(double sung, double target)
    {
        var d = sung - target;
        return Math.Abs(d - 12 * Math.Round(d / 12));
    }

    /// <summary>Credit (0 to 1) for singing <paramref name="sung"/> against <paramref name="target"/>.</summary>
    public double PitchCredit(double sung, double target)
    {
        var d = OctaveDistance(sung, target);
        return d <= Tolerance ? 1 : Math.Max(0, 1 - (d - Tolerance));
    }

    /// <summary>One reading, in song time (latency already taken off). Readings must come in time order.</summary>
    public void Sing(PitchReading reading)
    {
        var t = reading.T;
        var step = double.IsNaN(_lastReadingT) ? 0.01 : Math.Clamp(t - _lastReadingT, 0, MaxStep);
        _lastReadingT = t;
        LastReading = reading;
        Advance(t);

        var notes = _part.Notes;
        while (_cursor < notes.Count && notes[_cursor].T + notes[_cursor].Len + NoteGrace < t)
        {
            _cursor++;
        }

        var phrase = CurrentPhrase;
        for (var i = _cursor; i < notes.Count && notes[i].T - NoteGrace <= t; i++)
        {
            var n = notes[i];
            if (t > n.T + n.Len + NoteGrace)
            {
                continue;
            }

            var credit = n.Spoken
                ? (reading.Voiced || reading.Level >= SpokenDb ? 1 : 0)
                : reading.Voiced ? PitchCredit(reading.Midi, TargetAt(i, Math.Clamp(t, n.T, n.T + n.Len))) : 0;
            if (credit <= 0)
            {
                continue;
            }

            // A reading in the grace between two notes counts once, for the better of them.
            var earned = Math.Min(step * credit, _noteSingable[i] - _noteCredit[i]);
            if (earned > 0)
            {
                _noteCredit[i] += earned;
                var owner = PhraseOf(i);
                if (owner != null && !owner.Settled)
                {
                    owner.Credit += earned;
                }
            }

            break;
        }

        if (phrase == null && VoiceActivatesSurge && SurgeReady && reading.Voiced && reading.Level >= SurgeShoutDb && !NearNotes(t))
        {
            ActivateSurge();
        }
    }

    /// <summary>Moves the song on to <paramref name="t"/>: settles phrases that have ended and drains an active Surge.</summary>
    public void Advance(double t)
    {
        if (!double.IsNaN(_lastAdvance) && t < _lastAdvance)
        {
            return;
        }

        var dt = double.IsNaN(_lastAdvance) ? 0 : t - _lastAdvance;
        _lastAdvance = t;

        while (_settleCursor < _phrases.Count && _phrases[_settleCursor].End + SettleAfter <= t)
        {
            Settle(_settleCursor++);
        }

        CurrentPhrase = _settleCursor < _phrases.Count && _phrases[_settleCursor].Start - NoteGrace <= t ? _phrases[_settleCursor] : null;

        if (SurgeActive && dt > 0)
        {
            var beat = _beatLengthAt?.Invoke(t) ?? 0.5;
            SurgeMeter -= (float)(dt / (SurgeFullBeats * Math.Clamp(beat, 0.25, 1.5)));
            if (SurgeMeter <= 0)
            {
                SurgeMeter = 0;
                SurgeActive = false;
                SurgeChanged?.Invoke(false);
            }
        }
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

    /// <summary>The fill of the phrase being sung so far, 0 to 1 (for the live meter).</summary>
    public double LiveFill => CurrentPhrase is { } p ? Fill(p) : 0;

    public double Fill(VocalPhrase p) => p.Singable <= 0 ? 1 : Math.Min(1, p.Credit / (p.Singable * Need));

    /// <summary>How a note went: hit once it's earned the share of its time a phrase needs, missed once it's past without that.</summary>
    public NoteMark Mark(int index)
    {
        if (index < 0 || index >= _noteCredit.Length)
        {
            return NoteMark.Pending;
        }

        if (_noteCredit[index] >= _noteSingable[index] * Need - 1e-9)
        {
            return NoteMark.Hit;
        }

        var n = _part.Notes[index];
        return !double.IsNaN(_lastAdvance) && _lastAdvance > n.T + n.Len + NoteGrace ? NoteMark.Missed : NoteMark.Pending;
    }

    /// <summary>The share of a note's time sung in tune, 0 to 1.</summary>
    public double NoteFill(int index) => index < 0 || index >= _noteCredit.Length ? 0 : _noteCredit[index] / _noteSingable[index];

    private VocalPhrase? PhraseOf(int note)
    {
        for (var i = _settleCursor; i < _phrases.Count; i++)
        {
            var p = _phrases[i];
            if (p.Start - NoteGrace > _part.Notes[note].T)
            {
                break;
            }

            if (p.Notes.Contains(note))
            {
                return p;
            }
        }

        return null;
    }

    private bool NearNotes(double t)
    {
        var notes = _part.Notes;
        for (var i = Math.Max(0, _cursor - 1); i < notes.Count && notes[i].T - 0.5 <= t; i++)
        {
            if (t >= notes[i].T - 0.5 && t <= notes[i].T + notes[i].Len + 0.25)
            {
                return true;
            }
        }

        return false;
    }

    private void Settle(int index)
    {
        var p = _phrases[index];
        var fill = Fill(p);
        p.Settled = true;
        p.Rating = RatingFor(fill);
        p.Points = (int)Math.Round(NotePoints * p.Notes.Count * fill) * Multiplier;
        Score += p.Points;
        _creditTotal += Math.Min(p.Credit, p.Singable * Need);
        _needTotal += p.Singable * Need;

        var kept = fill >= KeepsStreak;
        if (p.Rating == VocalRating.Perfect)
        {
            Perfects++;
        }

        if (kept)
        {
            Hits++;
            Streak++;
            MaxStreak = Math.Max(MaxStreak, Streak);
        }
        else
        {
            Misses++;
            var lost = Streak;
            Streak = 0;
            if (lost > 0)
            {
                StreakBroken?.Invoke(lost);
            }
        }

        if (Health != null)
        {
            // A kept phrase cheers the crowd on every note; a lost one loses the crowd for the share short of keeping it.
            var hit = (int)Math.Round(Math.Min(1, fill / KeepsStreak) * p.Notes.Count);
            for (var i = 0; i < p.Notes.Count; i++)
            {
                if (i < hit)
                {
                    Health.Hit(SurgeActive);
                }
                else
                {
                    Health.Miss();
                }
            }
        }

        if (p.Surge && kept && !SurgeActive)
        {
            SurgeMeter = Math.Min(1f, SurgeMeter + SurgePhraseFill);
            SurgePhraseCompleted?.Invoke();
        }

        PhraseSettled?.Invoke(new VocalPhraseResult(index, p.Rating, fill, p.Points, p.Surge));
    }
}
