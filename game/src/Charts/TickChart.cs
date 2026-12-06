using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Riffover.Charts;

/// <summary>Per-note flags at tick level. <see cref="Flip"/> exists only while a notes.chart is being read.</summary>
[Flags]
public enum TickFlags : ushort
{
    None = 0,

    /// <summary>An open note (its lane is 0).</summary>
    Open = 1,

    /// <summary>A HOPO. While reading notes.mid: the force-HOPO marker.</summary>
    Hopo = 2,

    /// <summary>While reading notes.mid: the force-strum marker. Never left on a resolved note.</summary>
    Strum = 4,

    /// <summary>A tap note.</summary>
    Tap = 8,

    /// <summary>notes.chart's N 5: flips the note's natural HOPO / strum state. Resolved away by <see cref="HopoRules.Resolve"/>.</summary>
    Flip = 16,

    /// <summary>Drums: a cymbal.</summary>
    Cymbal = 32,

    /// <summary>Drums: an accent.</summary>
    Accent = 64,

    /// <summary>Drums: a ghost note.</summary>
    Ghost = 128,

    /// <summary>Drums: a flam.</summary>
    Flam = 256,

    /// <summary>Drums: a 2x kick (Expert+ only; notes.mid 95, notes.chart N 32).</summary>
    DoubleKick = 512,
}

/// <summary>A note in ticks, before the tempo map turns it into seconds. <see cref="Lane"/> as in <see cref="Note"/>.</summary>
public readonly record struct TickNote(long On, long Off, int Lane, TickFlags Flags = TickFlags.None)
{
    public bool Open => (Flags & TickFlags.Open) != 0;

    /// <summary>The note's bit in a chord mask: frets 0-4, open 5.</summary>
    public int Bit => Open ? 1 << 5 : 1 << Lane;
}

/// <summary>A tempo change: from <see cref="Tick"/>, a beat lasts <see cref="UsPerBeat"/> microseconds.</summary>
public readonly record struct TempoChange(long Tick, int UsPerBeat);

/// <summary>A phrase in ticks: notes starting in [On, Off) are in it.</summary>
public readonly record struct TickPhrase(long On, long Off);

public readonly record struct TickTimeSignature(long Tick, int Num, int Den);

public readonly record struct TickSection(long Tick, string Name);

public readonly record struct TickLane(long On, long Off, LaneKind Kind);

/// <summary>A sung note in ticks: its pitch (MIDI note number) and its lyric as written.</summary>
public readonly record struct TickVocalNote(long On, long Off, int Pitch, string Lyric);

/// <summary>A sung part in ticks (see <see cref="VocalPart"/>).</summary>
public sealed class TickVocals
{
    public List<TickVocalNote> Notes { get; } = new();
    public List<TickPhrase> Phrases { get; } = new();
    public List<TickPhrase> StarPower { get; } = new();
    public List<long> Percussion { get; } = new();
    public List<long> HiddenPercussion { get; } = new();
}

/// <summary>One instrument's notes and phrases, per difficulty.</summary>
public sealed class TickPart
{
    public Dictionary<Difficulty, List<TickNote>> Notes { get; } = new();

    /// <summary>Star power phrases, or null when the source marks none for this part (Riffover then generates its own).</summary>
    public Dictionary<Difficulty, List<TickPhrase>>? StarPower { get; set; }

    public Dictionary<Difficulty, List<TickPhrase>> Solos { get; } = new();

    /// <summary>Lane markers (rolls, swells, tremolos, trills).</summary>
    public Dictionary<Difficulty, List<TickLane>> Lanes { get; } = new();

    /// <summary>Drum fills (star power activation phrases). A note on the end tick is in the fill.</summary>
    public Dictionary<Difficulty, List<TickPhrase>> Fills { get; } = new();

    /// <summary>Disco flip stretches (drums).</summary>
    public Dictionary<Difficulty, List<TickPhrase>> DiscoFlips { get; } = new();

    /// <summary>Big rock endings, one set for the part.</summary>
    public List<TickPhrase> BigRockEndings { get; } = new();

    /// <summary>Copy every per-difficulty phrase list of <paramref name="from"/> to <paramref name="to"/> where <paramref name="to"/> has none (Expert+ shares Expert's).</summary>
    public void SharePhrases(Difficulty from, Difficulty to)
    {
        static void Copy<T>(Dictionary<Difficulty, List<T>>? d, Difficulty a, Difficulty b)
        {
            if (d != null && d.TryGetValue(a, out var list) && !d.ContainsKey(b))
            {
                d[b] = list.ToList();
            }
        }

        Copy(StarPower, from, to);
        Copy(Solos, from, to);
        Copy(Lanes, from, to);
        Copy(Fills, from, to);
        Copy(DiscoFlips, from, to);
    }
}

/// <summary>A drum track as charted, before <see cref="TickChart.Build"/> settles it into a 4-pad kit.</summary>
public enum TickDrumKit
{
    FourLane,
    Pro,
    FiveLane,
}

/// <summary>
/// A chart in ticks: what notes.chart and notes.mid both carry, read by <see cref="Import.DotChart"/>
/// and <see cref="MidiChart"/> and written by the exporters, so both formats go through one
/// conversion to and from Riffover's <see cref="Chart"/> (<see cref="Build"/>). Engine-free.
/// HOPO state here is resolved: <see cref="TickFlags.Hopo"/> on a note means it is a HOPO.
/// </summary>
public sealed class TickChart
{
    /// <summary>Ticks per quarter note.</summary>
    public int Resolution { get; set; } = 192;

    public List<TempoChange> Tempos { get; } = new();
    public List<TickTimeSignature> TimeSignatures { get; } = new();
    public List<TickSection> Sections { get; } = new();
    public Dictionary<Instrument, TickPart> Parts { get; } = new();

    /// <summary>Sung parts by <see cref="Chart.Vocals"/> key ("lead", "harm1"…).</summary>
    public Dictionary<string, TickVocals> Vocals { get; } = new();

    /// <summary>
    /// The drum part's kit. Readers set it from song.ini (pro_drums, five_lane_drums) or the notes
    /// (cymbal or tom markers: pro; the fifth pad or sustains: five-lane), and mark cymbals with
    /// <see cref="TickFlags.Cymbal"/> on a pro kit. Five-lane is converted by <see cref="Build"/>.
    /// </summary>
    public TickDrumKit Drums { get; set; } = TickDrumKit.FourLane;

    /// <summary>Notes held for fewer ticks than this are plain notes. 0: any length is a sustain (notes.chart).</summary>
    public long SustainCutoff { get; set; }

    /// <summary>Notes held this many beats or less are plain notes in notes.mid by default (a 1/12 step).</summary>
    public const double MidiSustainCutoffBeats = 1.0 / 3;

    public TickPart Part(Instrument instrument)
    {
        if (!Parts.TryGetValue(instrument, out var part))
        {
            Parts[instrument] = part = new TickPart();
        }

        return part;
    }

    /// <summary>The tempo map, sorted, one change per tick (the last one written wins), starting at tick 0 (120 BPM when the file has none there).</summary>
    public List<TempoChange> NormalizedTempos()
    {
        var tempos = Tempos.Select((t, k) => (t, k)).OrderBy(x => x.t.Tick).ThenBy(x => x.k).Select(x => x.t)
            .GroupBy(t => t.Tick).Select(g => g.Last()).Where(t => t.UsPerBeat > 0 && t.Tick >= 0).ToList();
        if (tempos.Count == 0 || tempos[0].Tick > 0)
        {
            tempos.Insert(0, new TempoChange(0, 500000));
        }

        return tempos;
    }

    /// <summary>Ticks to seconds through the tempo map.</summary>
    public Func<long, double> Clock()
    {
        var tempos = NormalizedTempos();
        var starts = new double[tempos.Count];
        for (var k = 1; k < tempos.Count; k++)
        {
            starts[k] = starts[k - 1] + (tempos[k].Tick - tempos[k - 1].Tick) * (double)tempos[k - 1].UsPerBeat / 1e6 / Resolution;
        }

        var ticks = tempos.Select(t => t.Tick).ToArray();
        return tick =>
        {
            var k = Array.BinarySearch(ticks, tick);
            if (k < 0)
            {
                k = Math.Max(0, ~k - 1);
            }

            return starts[k] + (tick - ticks[k]) * (double)tempos[k].UsPerBeat / 1e6 / Resolution;
        };
    }

    /// <summary>
    /// The playable chart: times through the tempo map, from tick 0 (no offset
    /// applied), sustains at least <see cref="SustainCutoff"/> long kept (drum notes have no
    /// length), HOPOs and taps as flags (<see cref="Chart.HopoThreshold"/> 0: no natural HOPOs on
    /// top), phrases, sections, time signatures and a beat grid every <see cref="Resolution"/>
    /// ticks. Drum lane 5 (5-lane kits' green) becomes blue. Throws if there are no notes at all.
    /// </summary>
    public Chart Build(string title, string artist, double durationSec)
    {
        if (Resolution <= 0)
        {
            throw new InvalidDataException("the chart's resolution isn't valid");
        }

        var seconds = Clock();
        double S(long tick) => Math.Round(seconds(tick), 4);
        var chart = new Chart
        {
            Title = title,
            Artist = artist,
            DurationSec = durationSec,
            ChartStartSec = 0,
            HopoThreshold = 0,
        };

        long lastOn = 0, lastOff = 0;
        foreach (var (instrument, part) in Parts.OrderBy(kv => kv.Key))
        {
            var drums = instrument == Instrument.Drums;
            var written = new Dictionary<string, List<Note>>();
            var lanes = new Dictionary<Difficulty, List<TickLane>>();
            foreach (var (difficulty, notes) in part.Notes.OrderBy(kv => kv.Key))
            {
                var source = notes;
                lanes[difficulty] = part.Lanes.GetValueOrDefault(difficulty)?.ToList() ?? new List<TickLane>();
                if (drums)
                {
                    if (Drums == TickDrumKit.FiveLane)
                    {
                        source = DrumKits.FromFiveLane(source, Math.Max(1, SustainCutoff), lanes[difficulty]);
                    }
                    else if (Drums == TickDrumKit.Pro)
                    {
                        source = DrumKits.DiscoFlip(source, part.DiscoFlips.GetValueOrDefault(difficulty));
                    }
                }

                var kept = source
                    .Where(n => n.Lane is >= 0 and <= 4 && n.On >= 0)
                    .GroupBy(n => (n.On, n.Bit)).Select(g => g.OrderByDescending(n => n.Off).First())
                    .ToList();
                if (kept.Count == 0)
                {
                    continue;
                }

                written[Chart.Key(difficulty)] = kept
                    .Select(n => new Note
                    {
                        T = S(n.On),
                        Lane = n.Open ? 0 : n.Lane,
                        Len = !drums && n.Off > n.On && n.Off - n.On >= Math.Max(1, SustainCutoff) ? Math.Round(seconds(n.Off) - seconds(n.On), 4) : 0,
                        Open = !drums && n.Open,
                        Hopo = !drums && (n.Flags & TickFlags.Hopo) != 0 && (n.Flags & TickFlags.Tap) == 0,
                        Tap = !drums && (n.Flags & TickFlags.Tap) != 0,
                        Cymbal = drums && n.Lane >= 2 && (n.Flags & TickFlags.Cymbal) != 0,
                        Accent = drums && (n.Flags & TickFlags.Accent) != 0,
                        Ghost = drums && (n.Flags & TickFlags.Ghost) != 0 && (n.Flags & TickFlags.Accent) == 0,
                        Flam = drums && (n.Flags & TickFlags.Flam) != 0,
                    })
                    .OrderBy(n => n.T).ThenBy(n => n.Open ? -1 : n.Lane).ToList();
                lastOn = Math.Max(lastOn, kept.Max(n => n.On));
                lastOff = Math.Max(lastOff, kept.Max(n => Math.Max(n.On, n.Off)));
            }

            if (written.Count == 0)
            {
                continue;
            }

            var key = Chart.Key(instrument);
            chart.Parts[key] = written;
            var have = written.Keys.Select(k => Chart.TryParseDifficulty(k, out var d) ? d : Difficulty.Expert).ToList();
            if (part.StarPower != null)
            {
                chart.Surge ??= new();
                chart.Surge[key] = Phrases(part.StarPower, have, S);
            }

            if (part.Solos.Values.Any(l => l.Count > 0))
            {
                chart.Solos ??= new();
                chart.Solos[key] = Phrases(part.Solos, have, S);
            }

            if (lanes.Values.Any(l => l.Count > 0))
            {
                chart.Lanes ??= new();
                chart.Lanes[key] = have.ToDictionary(Chart.Key, d => (lanes.GetValueOrDefault(d) ?? new List<TickLane>())
                    .Where(l => l.Off > l.On).OrderBy(l => l.On).Distinct()
                    .Select(l => new LaneMarker { T = S(l.On), Len = Math.Round(S(l.Off) - S(l.On), 4), Kind = l.Kind }).ToList());
            }

            if (part.Fills.Values.Any(l => l.Count > 0))
            {
                chart.Fills ??= new();
                chart.Fills[key] = Phrases(part.Fills, have, S);
            }

            if (part.BigRockEndings.Count > 0)
            {
                chart.BigRockEndings ??= new();
                chart.BigRockEndings[key] = part.BigRockEndings.Where(p => p.Off > p.On).OrderBy(p => p.On).Distinct()
                    .Select(p => new Phrase { T = S(p.On), Len = Math.Round(S(p.Off) - S(p.On), 4) }).ToList();
            }

            if (drums)
            {
                chart.Drums = Drums == TickDrumKit.FourLane ? DrumKit.FourLane : DrumKit.Pro;
                if (Drums == TickDrumKit.Pro && part.DiscoFlips.Values.Any(l => l.Count > 0))
                {
                    chart.DiscoFlips = Phrases(part.DiscoFlips, have, S);
                }
            }
        }

        if (chart.Parts.Count == 0)
        {
            throw new InvalidDataException("the chart has no notes Riffover can play");
        }

        var tempos = NormalizedTempos();
        chart.Bpm = Math.Round(WeightedBpm(tempos, lastOn), 2);
        chart.Beats = BeatGrid(Math.Max(durationSec, seconds(lastOff)), seconds);
        if (TimeSignatures.Count > 0)
        {
            chart.TimeSignatures = TimeSignatures.Where(s => s.Num > 0 && s.Den > 0).OrderBy(s => s.Tick).GroupBy(s => s.Tick).Select(g => g.Last())
                .Select(s => new TimeSignature { T = S(s.Tick), Num = s.Num, Den = s.Den }).ToList();
        }

        if (Sections.Count > 0)
        {
            chart.Sections = Sections.OrderBy(s => s.Tick).Select(s => new Section { T = S(s.Tick), Name = s.Name }).ToList();
        }

        foreach (var (key, vocals) in Vocals.Where(v => v.Value.Notes.Count > 0))
        {
            List<Phrase> Spans(IEnumerable<TickPhrase> phrases) => phrases.Where(p => p.Off > p.On).OrderBy(p => p.On).Distinct()
                .Select(p => new Phrase { T = S(p.On), Len = Math.Round(S(p.Off) - S(p.On), 4) }).ToList();
            chart.Vocals ??= new();
            chart.Vocals[key] = new VocalPart
            {
                Notes = vocals.Notes.OrderBy(n => n.On).Select(n => new VocalNote
                {
                    T = S(n.On),
                    Len = Math.Round(S(Math.Max(n.On, n.Off)) - S(n.On), 4),
                    Pitch = n.Pitch,
                    Lyric = n.Lyric,
                }).ToList(),
                Phrases = Spans(vocals.Phrases),
                Surge = Spans(vocals.StarPower),
                Percussion = vocals.Percussion.Distinct().Order().Select(S).ToList(),
                HiddenPercussion = vocals.HiddenPercussion.Distinct().Order().Select(S).ToList(),
            };
        }

        return chart;
    }

    /// <summary>Phrases in seconds, for the difficulties the part has notes for.</summary>
    private static Dictionary<string, List<Phrase>> Phrases(Dictionary<Difficulty, List<TickPhrase>> byDifficulty, IEnumerable<Difficulty> difficulties, Func<long, double> s)
    {
        var result = new Dictionary<string, List<Phrase>>();
        foreach (var d in difficulties)
        {
            result[Chart.Key(d)] = (byDifficulty.GetValueOrDefault(d) ?? new List<TickPhrase>())
                .Where(p => p.Off > p.On).OrderBy(p => p.On).Distinct()
                .Select(p => new Phrase { T = s(p.On), Len = Math.Round(s(p.Off) - s(p.On), 4) }).ToList();
        }

        return result;
    }

    /// <summary>Tempo weighted by how long each lasts, up to the last note.</summary>
    private static double WeightedBpm(List<TempoChange> tempos, long last)
    {
        double sum = 0, weight = 0;
        for (var k = 0; k < tempos.Count; k++)
        {
            double from = tempos[k].Tick, to = k + 1 < tempos.Count ? tempos[k + 1].Tick : Math.Max(last, from + 1);
            if (to <= from)
            {
                continue;
            }

            sum += (to - from) * (60e6 / tempos[k].UsPerBeat);
            weight += to - from;
        }

        return weight > 0 ? sum / weight : 120;
    }

    /// <summary>A beat every <see cref="Resolution"/> ticks from tick 0, until <paramref name="untilSec"/>.</summary>
    private List<double> BeatGrid(double untilSec, Func<long, double> seconds)
    {
        var beats = new List<double>();
        for (long tick = 0; beats.Count < 20000; tick += Resolution)
        {
            var t = seconds(tick);
            if (t > untilSec + 0.001)
            {
                break;
            }

            beats.Add(Math.Round(t, 4));
        }

        return beats;
    }
}

/// <summary>
/// Drum kit conversions, as the community format docs give them (GuitarGame_ChartFormats, "Drums").
/// </summary>
public static class DrumKits
{
    /// <summary>
    /// A five-lane part (lanes 0 kick, 1 red, 2 yellow, 3 blue, 4 orange, 5 green) as a pro kit:
    /// red stays, yellow is a yellow cymbal, blue a blue tom, orange a green cymbal, green a green
    /// tom, and orange + green together a green cymbal and a blue tom. Sustains (drum rolls in
    /// five-lane) become single-lane markers, added to <paramref name="lanes"/>.
    /// </summary>
    public static List<TickNote> FromFiveLane(List<TickNote> notes, long sustainCutoff, List<TickLane> lanes)
    {
        var greens = notes.Where(n => n.Lane == 5).Select(n => n.On).ToHashSet();
        var oranges = notes.Where(n => n.Lane == 4).Select(n => n.On).ToHashSet();
        var keep = TickFlags.Accent | TickFlags.Ghost | TickFlags.Flam | TickFlags.DoubleKick;
        var result = new List<TickNote>();
        foreach (var n in notes)
        {
            var f = n.Flags & keep;
            if (n.Off - n.On >= sustainCutoff && n.Off > n.On)
            {
                lanes.Add(new TickLane(n.On, n.Off, LaneKind.Single));
            }

            var plain = n with { Off = n.On };
            result.Add(n.Lane switch
            {
                2 => plain with { Flags = f | TickFlags.Cymbal },
                3 => plain with { Flags = f },
                4 => plain with { Flags = f | TickFlags.Cymbal },
                5 when oranges.Contains(n.On) => plain with { Lane = 3, Flags = f },
                5 => plain with { Lane = 4, Flags = f },
                _ => plain with { Flags = f },
            });
        }

        // An orange and a green together: the green went to blue. A blue already there stays one note.
        return result.GroupBy(n => (n.On, n.Lane)).Select(g => g.First()).OrderBy(n => n.On).ThenBy(n => n.Lane).ToList();
    }

    /// <summary>
    /// Disco flip on a pro kit: inside a flip, red notes are played as yellow cymbals and yellow
    /// notes as red (the chart is written for four-lane play, where the swap feels natural).
    /// <see cref="Unflip"/> undoes it for writing.
    /// </summary>
    public static List<TickNote> DiscoFlip(List<TickNote> notes, List<TickPhrase>? flips)
    {
        if (flips is not { Count: > 0 })
        {
            return notes;
        }

        return notes.Select(n =>
        {
            if (!flips.Any(p => n.On >= p.On && n.On < p.Off))
            {
                return n;
            }

            return n.Lane switch
            {
                1 => n with { Lane = 2, Flags = n.Flags | TickFlags.Cymbal },
                2 => n with { Lane = 1, Flags = n.Flags & ~TickFlags.Cymbal },
                _ => n,
            };
        }).ToList();
    }

    /// <summary>The notes as written in the chart file inside disco flips: yellow cymbals back to red, red back to yellow (a cymbal).</summary>
    public static List<TickNote> Unflip(List<TickNote> notes, List<TickPhrase>? flips)
    {
        if (flips is not { Count: > 0 })
        {
            return notes;
        }

        return notes.Select(n =>
        {
            if (!flips.Any(p => n.On >= p.On && n.On < p.Off))
            {
                return n;
            }

            return n.Lane switch
            {
                2 when (n.Flags & TickFlags.Cymbal) != 0 => n with { Lane = 1, Flags = n.Flags & ~TickFlags.Cymbal },
                1 => n with { Lane = 2, Flags = n.Flags | TickFlags.Cymbal },
                _ => n,
            };
        }).ToList();
    }
}

/// <summary>
/// The community's natural HOPO rule (GuitarGame_ChartFormats, "5-Fret-Guitar"): notes are strums
/// unless they follow the previous note closely enough, aren't a chord and aren't on the
/// previous note's lane. notes.chart lets a single note after a chord be a HOPO even when the
/// chord holds its fret; notes.mid doesn't (<paramref name="midi"/>). Open notes count as a lane.
/// </summary>
public static class HopoRules
{
    /// <summary>The default threshold in ticks: notes.chart (65/192 of a beat, rounded down) or notes.mid (a third of a beat, plus a tick).</summary>
    public static long DefaultThreshold(int resolution, bool midi) => midi ? resolution / 3 + 1 : 65L * resolution / 192;

    /// <summary>
    /// The threshold from song.ini when it sets one (hopo_frequency in ticks, or eighthnote_hopo),
    /// else the format's default.
    /// </summary>
    public static long Threshold(int resolution, bool midi, Import.SongIni? ini)
    {
        if (ini?.Number("hopo_frequency") is > 0 and var ticks)
        {
            return (long)ticks + (midi ? 1 : 0);
        }

        if (ini != null && IsTrue(ini.Raw("eighthnote_hopo")))
        {
            return resolution / 2 + (midi ? 1 : resolution / 192);
        }

        return DefaultThreshold(resolution, midi);
    }

    public static bool IsTrue(string value) => value.Trim() is "1" || value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Notes grouped by start tick, in order.</summary>
    public static List<(long Tick, int Mask, List<int> Index)> Chords(IReadOnlyList<TickNote> notes)
    {
        var chords = new List<(long Tick, int Mask, List<int> Index)>();
        foreach (var i in Enumerable.Range(0, notes.Count).OrderBy(i => notes[i].On))
        {
            if (chords.Count > 0 && chords[^1].Tick == notes[i].On)
            {
                var c = chords[^1];
                c.Index.Add(i);
                chords[^1] = (c.Tick, c.Mask | notes[i].Bit, c.Index);
            }
            else
            {
                chords.Add((notes[i].On, notes[i].Bit, new List<int> { i }));
            }
        }

        return chords;
    }

    /// <summary>Whether each chord (from <see cref="Chords"/>) is a natural HOPO.</summary>
    public static bool[] Natural(IReadOnlyList<(long Tick, int Mask, List<int> Index)> chords, long threshold, bool midi)
    {
        var natural = new bool[chords.Count];
        for (var k = 1; k < chords.Count; k++)
        {
            var (tick, mask, _) = chords[k];
            var prev = chords[k - 1];
            var single = (mask & (mask - 1)) == 0;
            var prevSingle = (prev.Mask & (prev.Mask - 1)) == 0;
            natural[k] = single
                && (prevSingle ? mask != prev.Mask : !midi || (prev.Mask & mask) == 0)
                && tick - prev.Tick <= threshold;
        }

        return natural;
    }

    /// <summary>
    /// Settle every note's HOPO state. notes.chart: tap (N 6) wins, else the natural state
    /// flipped by N 5 (<see cref="TickFlags.Flip"/>). notes.mid: tap wins, else force HOPO, else
    /// force strum, else natural. Afterwards <see cref="TickFlags.Hopo"/> means "is a HOPO" and
    /// the marker flags are gone. Modifiers apply to every note on their tick.
    /// </summary>
    public static List<TickNote> Resolve(List<TickNote> notes, long threshold, bool midi)
    {
        var chords = Chords(notes);
        var natural = Natural(chords, threshold, midi);
        var result = notes.ToArray();
        for (var k = 0; k < chords.Count; k++)
        {
            var flags = TickFlags.None;
            foreach (var i in chords[k].Index)
            {
                flags |= notes[i].Flags;
            }

            var tap = (flags & TickFlags.Tap) != 0;
            bool hopo;
            if (midi)
            {
                hopo = (flags & TickFlags.Hopo) != 0 || ((flags & TickFlags.Strum) == 0 && natural[k]);
            }
            else
            {
                hopo = natural[k] ^ ((flags & TickFlags.Flip) != 0);
            }

            foreach (var i in chords[k].Index)
            {
                var keep = notes[i].Flags & TickFlags.Open;
                result[i] = notes[i] with { Flags = keep | (tap ? TickFlags.Tap : hopo ? TickFlags.Hopo : TickFlags.None) };
            }
        }

        return result.ToList();
    }
}
