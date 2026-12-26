using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>
/// FREESTYLE SOLOS (a modifier): in a solo the charted notes are gone and the player plays whatever they like. Every press
/// sounds, in the song's key, and nothing can be missed. This is where the solos are and which note each fret plays; the
/// scoring is <see cref="FreestyleRun"/>, fed by the <see cref="Judge"/>, and the sound is Audio/LeadGuitar. No Godot here.
/// </summary>
public static class Freestyle
{
    private const double Shortest = 3;

    private static readonly string[] Others = { "bass", "drum", "key", "piano", "organ", "synth", "sax", "vocal", "vox", "harmonica", "horn", "flute", "violin", "trumpet" };

    /// <summary>A part's solos long enough to play in: the chart's markers, or without any, its sections called a solo on this instrument.</summary>
    public static List<Phrase> SolosOf(Chart chart, Instrument instrument, Difficulty difficulty)
    {
        if (instrument == Instrument.Vocals)
        {
            return new();
        }

        var notes = chart.NotesFor(instrument, difficulty);
        var marked = chart.SolosFor(instrument, difficulty) is { Count: > 0 } solos ? solos : Named(chart, instrument, notes);
        var merged = new List<Phrase>();
        foreach (var p in marked.OrderBy(p => p.T))
        {
            if (merged.Count > 0 && p.T - (merged[^1].T + merged[^1].Len) < 0.6)
            {
                merged[^1].Len = Math.Max(merged[^1].Len, p.T + p.Len - merged[^1].T);
                continue;
            }

            merged.Add(new Phrase { T = p.T, Len = p.Len });
        }

        return merged.Where(p => p.Len >= Shortest && notes.Any(n => p.Contains(n.T))).ToList();
    }

    /// <summary>The instruments with a solo to play freely, at the hardest difficulty each has.</summary>
    public static List<Instrument> PartsWithSolos(Chart chart) => chart.PartCounts().Keys.Where(i => i != Instrument.Vocals)
        .Where(i => chart.Difficulties(i) is { Count: > 0 } have && SolosOf(chart, i, have[^1]).Count > 0).ToList();

    private static List<Phrase> Named(Chart chart, Instrument instrument, List<Note> notes)
    {
        var found = new List<Phrase>();
        var sections = (chart.Sections ?? new List<Section>()).OrderBy(s => s.T).ToList();
        for (var i = 0; i < sections.Count; i++)
        {
            if (IsSoloFor(sections[i].Name, instrument))
            {
                var end = i + 1 < sections.Count ? sections[i + 1].T : notes.Count > 0 ? notes.Max(n => n.T + n.Len) + 0.01 : sections[i].T;
                found.Add(new Phrase { T = sections[i].T, Len = end - sections[i].T });
            }
        }

        return found;
    }

    /// <summary>"Guitar Solo 1b" is the guitar's, "Drum solo" the drums', and a plain "Solo" the guitar's.</summary>
    public static bool IsSoloFor(string section, Instrument instrument)
    {
        var name = section.ToLowerInvariant();
        if (!name.Contains("solo"))
        {
            return false;
        }

        return instrument switch
        {
            Instrument.Guitar => !Others.Any(name.Contains),
            Instrument.Bass => name.Contains("bass"),
            Instrument.Drums => name.Contains("drum"),
            Instrument.Keys => name.Contains("key") || name.Contains("piano") || name.Contains("organ") || name.Contains("synth"),
            _ => false,
        };
    }

    /// <summary>Semitones above the root for each fret: the minor pentatonic, which sits well over nearly any rock song.</summary>
    private static readonly int[] Steps = { 0, 3, 5, 7, 10 };

    /// <summary>
    /// The MIDI note for the frets held: the highest one counts, as when a guitarist's lower fingers stay down. No fret is
    /// the root an octave below green.
    /// </summary>
    /// <param name="root">The pitch class of the song's minor root (0 = C).</param>
    /// <param name="high">An octave up: a solo's last third climbs.</param>
    public static int Pitch(int mask, int root, Instrument instrument, bool high)
    {
        var low = instrument switch { Instrument.Bass => 28, Instrument.Keys => 60, _ => 52 }; // the open low E, or around it
        var note = low + ((root - low) % 12 + 12) % 12;
        var fret = System.Numerics.BitOperations.Log2((uint)(mask & 0x1F));
        return (mask & 0x1F) == 0 ? note - (instrument == Instrument.Bass ? 0 : 12) : note + Steps[fret] + (high && instrument != Instrument.Bass ? 12 : 0);
    }
}

/// <summary>One note played in a freestyle solo.</summary>
/// <param name="Mask">The frets it was played with (0 for an open strum), or a drum's lane bit.</param>
/// <param name="Legato">Played by fretting alone, while the note before still rang.</param>
/// <param name="InTime">On the beat, or a clean half, third or quarter of it.</param>
public readonly record struct FreestyleNote(double T, int Mask, bool Legato, bool InTime, bool High, int Points);

/// <summary>How a freestyle solo went: 0..1, the points it added at the end, and how many notes were played.</summary>
public readonly record struct FreestyleResult(double Rating, int Bonus, int Notes)
{
    public string Call => Notes == 0 ? "NOT A NOTE" : Rating switch
    {
        >= 0.85 => "FACE MELTER!",
        >= 0.65 => "SHREDDING!",
        >= 0.4 => "NICE SOLO!",
        _ => "LOOSENING UP",
    };
}

/// <summary>
/// Scores one freestyle solo. There's no wrong note. What earns points is what makes a solo sound like one: notes in time
/// with the song, a mix of them, and not leaving the stage empty. Hammering one fret, or mashing faster than anyone plays,
/// earns little.
/// </summary>
public sealed class FreestyleRun
{
    /// <summary>A strum this close to the solo's edges belongs to it, so nobody pays for starting early or ending late.</summary>
    public const double LeadIn = 0.15, RunOut = 0.3;

    private const double TimingSec = 0.045;
    private const double FastestSec = 0.07;
    private const int NotePoints = 25;

    private readonly Func<double, double> _beatAt;
    private readonly int _charted;
    private readonly double _speed;
    private readonly Queue<int> _recent = new();
    private readonly HashSet<int> _beats = new();
    private int _notes, _inTime, _mixed;
    private double _last = double.NegativeInfinity;
    private double _luck; // of the notes so far, how many would be in time by chance

    /// <param name="charted">How many notes the chart has here: the best bonus is what hitting them all would have paid.</param>
    /// <param name="beatAt">Song time to position in beats.</param>
    public FreestyleRun(Phrase phrase, int charted, Func<double, double> beatAt, double speed = 1)
    {
        (Phrase, _charted, _beatAt, _speed) = (phrase, charted, beatAt, speed);
    }

    public Phrase Phrase { get; }

    public double End => Phrase.T + Phrase.Len;

    public bool Takes(double t) => t >= Phrase.T - LeadIn * _speed && t <= End + RunOut * _speed;

    /// <summary>A note at song time <paramref name="t"/>. Points are before the multiplier.</summary>
    public FreestyleNote Play(double t, int mask, bool legato)
    {
        var inTime = InTime(t);
        var points = 0;
        if (t - _last >= FastestSec * _speed)
        {
            _last = t;
            _recent.Enqueue(mask);
            if (_recent.Count > 8)
            {
                _recent.Dequeue();
            }

            var mixed = _recent.Distinct().Count() >= Math.Min(3, _recent.Count);
            _notes++;
            _inTime += inTime ? 1 : 0;
            _luck += Luck(t);
            _mixed += mixed ? 1 : 0;
            _beats.Add((int)Math.Floor(_beatAt(t)));
            points = NotePoints * (inTime ? 2 : 1) / (mixed ? 1 : 2);
        }

        return new FreestyleNote(t, mask, legato, inTime, t > Phrase.T + Phrase.Len * 2 / 3, points);
    }

    private bool InTime(double t)
    {
        var beat = _beatAt(t);
        double Off(int parts) => Math.Abs(beat * parts - Math.Round(beat * parts)) / parts;
        return Math.Min(Off(4), Off(3)) <= Window(t);
    }

    /// <summary>How far off the beat or a part of it still counts, in beats.</summary>
    private double Window(double t) => Math.Min(TimingSec * _speed * (_beatAt(t + 0.5) - _beatAt(t - 0.5)), 1 / 14.0);

    /// <summary>
    /// The share of a beat that counts as in time: its start, half, thirds and quarters, each with the window around it (a
    /// third and the quarter next to it can overlap). Pressing with no regard for the beat scores this, so it earns nothing.
    /// </summary>
    private double Luck(double t)
    {
        var w = Window(t);
        return 4 * w + 2 * (2 * w + Math.Min(2 * w, 1 / 12.0));
    }

    public FreestyleResult Finish()
    {
        if (_notes == 0)
        {
            return new(0, 0, 0);
        }

        var beats = Math.Max(1, Math.Round(_beatAt(End) - _beatAt(Phrase.T)));
        var filled = Math.Min(1, _beats.Count / (beats * 0.75)); // a solo breathes: a quarter of its beats can be silence
        var luck = _luck / _notes;
        var timing = Math.Clamp(((double)_inTime / _notes - luck) / (0.95 - luck), 0, 1); // better than chance; one in twenty may stray
        var rating = 0.35 * filled + 0.4 * timing + 0.25 * _mixed / _notes;
        rating *= Math.Min(1, 0.4 + 0.6 * filled); // three perfect notes aren't a solo
        return new(rating, (int)Math.Round(rating * _charted * 100 / 50) * 50, _notes);
    }
}
