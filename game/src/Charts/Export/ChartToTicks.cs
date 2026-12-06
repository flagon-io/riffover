using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Game;

namespace Riffover.Charts.Export;

/// <summary>
/// A Riffover <see cref="Chart"/> back into ticks (<see cref="TickChart"/>), for the notes.chart and
/// notes.mid writers:
///
/// - The chart's offset (<see cref="Chart.OffsetSec"/>) comes out of every time; the exporter
///   writes it as song.ini's delay.
/// - The tempo map is fitted to the beat grid: beat k lands on tick k × resolution, and a tempo
///   change is written only when holding the current one would put a beat more than 0.1 ms off.
///   Tempos are quantized the way each format stores them (whole microseconds per beat in
///   notes.mid, thousandths of a BPM in notes.chart) while fitting, so the file reads back to
///   these beat times. Before the first beat, whole beats of the opening tempo run back to 0:00.
/// - HOPOs are settled with the chart's own rule (its flags, or Riffover's natural rule when it
///   has a threshold), so each writer only marks the notes its own format's rule would get wrong.
/// - A part without Surge phrases gets <see cref="SurgePlanner"/>'s, so it has star power in other
///   games too, and a learned song keeps the phrases it was saved with.
/// - Drums keep their kit (pro when the chart says so or has a cymbal), cymbals, accents, ghosts,
///   flams, 2x kicks (Expert+ notes that Expert doesn't have), fills, lanes and disco flips (the
///   notes put back the way the chart file had them).
/// </summary>
public sealed class ChartToTicks
{
    /// <summary>How far (seconds) a beat may drift before a new tempo is written.</summary>
    private const double ToleranceSec = 0.0001;

    private readonly List<(long Tick, double Sec, double UsPerBeat)> _segments = new();
    private readonly int _resolution;

    /// <summary>Whole beats written before the grid's first beat (which lands on tick <c>_pickup × resolution</c>).</summary>
    private int _pickup;

    private ChartToTicks(int resolution)
    {
        _resolution = resolution;
    }

    /// <summary>Tempos are stored as whole microseconds per beat (notes.mid) or thousandths of a BPM read back as rounded microseconds (notes.chart).</summary>
    public enum TempoUnits
    {
        Microseconds,
        MilliBpm,
    }

    public static TickChart Convert(Chart source, int resolution, TempoUnits units)
    {
        var shift = source.OffsetSec;
        var beats = source.Beats.Select(b => b - shift).Where(b => b >= -0.0005).Select(b => Math.Max(0, b)).Distinct().OrderBy(b => b).ToList();
        var map = new ChartToTicks(resolution);
        map.Fit(beats, units);

        var ticks = new TickChart { Resolution = resolution, SustainCutoff = 0 };
        foreach (var (tick, _, us) in map._segments)
        {
            ticks.Tempos.Add(new TempoChange(tick, (int)Math.Round(us)));
        }

        long T(double songTime) => map.TickOf(songTime - shift);

        foreach (var sig in source.TimeSignatures ?? new List<TimeSignature>())
        {
            ticks.TimeSignatures.Add(new TickTimeSignature(Math.Max(0, T(sig.T)), sig.Num, sig.Den));
        }

        // Bars count from the grid's first beat. When beats were written before it to reach 0:00,
        // a pickup bar of just those beats keeps every bar line where it was.
        var firstBeat = (long)map._pickup * resolution;
        var opening = ticks.TimeSignatures.Where(s => s.Tick <= firstBeat).OrderBy(s => s.Tick).Select(s => (TickTimeSignature?)s).LastOrDefault()
            ?? new TickTimeSignature(0, 4, 4);
        var barBeats = opening.Num * 4.0 / Math.Max(1, opening.Den);
        if (map._pickup > 0 && Math.Abs(map._pickup % barBeats) > 1e-9 && ticks.TimeSignatures.All(s => s.Tick == 0 || s.Tick >= firstBeat))
        {
            ticks.TimeSignatures.RemoveAll(s => s.Tick == 0);
            ticks.TimeSignatures.Insert(0, new TickTimeSignature(0, map._pickup, 4));
            if (!ticks.TimeSignatures.Any(s => s.Tick == firstBeat))
            {
                ticks.TimeSignatures.Add(opening with { Tick = firstBeat });
            }
        }

        if (ticks.TimeSignatures.Count == 0 || ticks.TimeSignatures.Min(s => s.Tick) > 0)
        {
            ticks.TimeSignatures.Insert(0, new TickTimeSignature(0, 4, 4));
        }

        ticks.TimeSignatures.Sort((a, b) => a.Tick.CompareTo(b.Tick));

        foreach (var section in source.Sections ?? new List<Section>())
        {
            ticks.Sections.Add(new TickSection(Math.Max(0, T(section.T)), section.Name));
        }

        var planned = source.Instruments.ToDictionary(i => i, i => SurgePlanner.Plan(source, i));
        var kit = source.Drums == DrumKit.Pro || source.NotesFor(Instrument.Drums, Difficulty.Expert).Any(n => n.Cymbal) ? TickDrumKit.Pro : TickDrumKit.FourLane;
        ticks.Drums = kit;
        foreach (var instrument in source.Instruments.Where(i => i != Instrument.Vocals))
        {
            var drums = instrument == Instrument.Drums;
            var part = ticks.Part(instrument);
            foreach (var p in source.BigRockEndingsFor(instrument) ?? new List<Phrase>())
            {
                part.BigRockEndings.Add(new TickPhrase(T(p.T), Math.Max(T(p.T) + 1, T(p.T + p.Len))));
            }

            foreach (var difficulty in Enum.GetValues<Difficulty>())
            {
                if (!source.Parts[Chart.Key(instrument)].TryGetValue(Chart.Key(difficulty), out var notes) || notes.Count == 0)
                {
                    continue;
                }

                var hopo = drums ? null : SettledHopos(source, notes);
                var list = new List<TickNote>();
                foreach (var n in notes.Where(n => n.T - shift >= -0.0005))
                {
                    var on = T(n.T);
                    var off = n.Len > 0 && !drums ? Math.Max(on + 1, T(n.T + n.Len)) : on;
                    var flags = drums
                        ? (n.Cymbal && n.Lane >= 2 ? TickFlags.Cymbal : TickFlags.None)
                        | (n.Accent ? TickFlags.Accent : n.Ghost ? TickFlags.Ghost : TickFlags.None)
                        | (n.Flam ? TickFlags.Flam : TickFlags.None)
                        : (n.Open ? TickFlags.Open : TickFlags.None)
                        | (n.Tap ? TickFlags.Tap : hopo!.Contains(n) ? TickFlags.Hopo : TickFlags.None);
                    list.Add(new TickNote(on, off, n.Open && !drums ? 0 : n.Lane, flags));
                }

                if (drums && difficulty == Difficulty.ExpertPlus)
                {
                    // The 2x kicks: Expert+ kicks that Expert doesn't have.
                    var expertKicks = (source.Parts[Chart.Key(instrument)].GetValueOrDefault(Chart.Key(Difficulty.Expert)) ?? new List<Note>())
                        .Where(n => n.Lane == 0).Select(n => T(n.T)).ToHashSet();
                    list = list.Select(n => n.Lane == 0 && !expertKicks.Contains(n.On) ? n with { Flags = n.Flags | TickFlags.DoubleKick } : n).ToList();
                }

                TickPhrase Span(double t, double len) => new(T(t), Math.Max(T(t) + 1, T(t + len)));
                if (drums && kit == TickDrumKit.Pro && source.DiscoFlipsFor(difficulty) is { Count: > 0 } flips)
                {
                    part.DiscoFlips[difficulty] = flips.Select(p => Span(p.T, p.Len)).ToList();
                    list = DrumKits.Unflip(list, part.DiscoFlips[difficulty]);
                }

                if (source.LanesFor(instrument, difficulty) is { Count: > 0 } lanes)
                {
                    part.Lanes[difficulty] = lanes.Select(l => { var p = Span(l.T, l.Len); return new TickLane(p.On, p.Off, l.Kind); }).ToList();
                }

                if (source.FillsFor(instrument, difficulty) is { Count: > 0 } fills)
                {
                    part.Fills[difficulty] = fills.Select(p => Span(p.T, p.Len)).ToList();
                }

                // A tap on any note of a chord makes the chord a tap (the formats mark ticks, not notes).
                var tapTicks = list.Where(n => (n.Flags & TickFlags.Tap) != 0).Select(n => n.On).ToHashSet();
                list = list.Select(n => tapTicks.Contains(n.On) ? n with { Flags = (n.Flags & TickFlags.Open) | TickFlags.Tap } : n).ToList();
                part.Notes[difficulty] = list;

                var surge = source.SurgeFor(instrument, difficulty) ?? planned[instrument];
                (part.StarPower ??= new())[difficulty] = surge.Select(p => new TickPhrase(T(p.T), Math.Max(T(p.T) + 1, T(p.T + p.Len)))).ToList();
                part.Solos[difficulty] = (source.SolosFor(instrument, difficulty) ?? new List<Phrase>())
                    .Select(p => new TickPhrase(T(p.T), Math.Max(T(p.T) + 1, T(p.T + p.Len)))).ToList();
            }
        }

        foreach (var (key, vocals) in source.Vocals ?? new Dictionary<string, VocalPart>())
        {
            if (vocals.Notes.Count == 0)
            {
                continue;
            }

            TickPhrase Span(Phrase p) => new(T(p.T), Math.Max(T(p.T) + 1, T(p.T + p.Len)));
            var sung = new TickVocals();
            sung.Notes.AddRange(vocals.Notes.Where(n => n.T - shift >= -0.0005).OrderBy(n => n.T)
                .Select(n => new TickVocalNote(T(n.T), Math.Max(T(n.T) + 1, T(n.T + n.Len)), n.Pitch, n.Lyric)));
            sung.Phrases.AddRange(vocals.Phrases.Select(Span));
            sung.StarPower.AddRange(vocals.Surge.Select(Span));
            sung.Percussion.AddRange(vocals.Percussion.Select(T));
            sung.HiddenPercussion.AddRange(vocals.HiddenPercussion.Select(T));
            ticks.Vocals[key] = sung;
        }

        return ticks;
    }

    /// <summary>The notes that are HOPOs (or taps) by the chart's own rules, exactly as the judge plays them.</summary>
    private static HashSet<Note> SettledHopos(Chart chart, List<Note> notes)
    {
        var judge = new Judge();
        judge.Load(notes, double.NegativeInfinity, chart.BeatLengthAt, hopos: true, chart.HopoThreshold, new List<Phrase>());
        return judge.Notes.Where(s => s.Hopo).Select(s => s.Note).ToHashSet(); // by reference: Note has no value equality
    }

    private void Fit(List<double> beats, TempoUnits units)
    {
        double Quantize(double us) => units == TempoUnits.Microseconds
            ? Math.Clamp(Math.Round(us), 1, 0xFFFFFF)
            : Math.Round(60e9 / Math.Max(1, Math.Round(60e9 / us)));

        if (beats.Count < 2)
        {
            _segments.Add((0, 0, 500000)); // no usable grid: a steady 120 BPM
            return;
        }

        // Anchors: beat k of the grid on a multiple of the resolution, tick 0 at 0:00.
        var anchors = new List<(long Tick, double Sec)> { (0, 0) };
        var period = beats[1] - beats[0];
        var lead = (int)Math.Round(beats[0] / period);
        var start = 0;
        if (lead == 0 && beats[0] > 0)
        {
            // Less than half a beat before the grid: fold it into the first beat.
            start = 1;
            lead = 1;
        }

        long tick = 0;
        if (beats[start] > 0)
        {
            _pickup = start == 0 ? lead : 0;
            tick = (long)lead * _resolution;
            anchors.Add((tick, beats[start]));
        }

        for (var i = start + 1; i < beats.Count; i++)
        {
            tick += _resolution;
            anchors.Add((tick, beats[i]));
        }

        // Walk the anchors, holding a tempo while every beat stays within the tolerance.
        var segTick = anchors[0].Tick;
        var segSec = anchors[0].Sec;
        var tempo = Quantize((anchors[1].Sec - anchors[0].Sec) * 1e6 * _resolution / (anchors[1].Tick - anchors[0].Tick));
        _segments.Add((segTick, segSec, tempo));
        for (var k = 1; k < anchors.Count; k++)
        {
            var predicted = segSec + (anchors[k].Tick - segTick) * tempo / 1e6 / _resolution;
            if (Math.Abs(predicted - anchors[k].Sec) <= ToleranceSec)
            {
                continue;
            }

            // Start a new tempo at the previous anchor (where the old one was still on time) that lands on this one.
            var (prevTick, _) = anchors[k - 1];
            var prevSec = segSec + (prevTick - segTick) * tempo / 1e6 / _resolution;
            tempo = Quantize((anchors[k].Sec - prevSec) * 1e6 * _resolution / (anchors[k].Tick - prevTick));
            segTick = prevTick;
            segSec = prevSec;
            if (_segments[^1].Tick == segTick)
            {
                _segments[^1] = (segTick, segSec, tempo);
            }
            else
            {
                _segments.Add((segTick, segSec, tempo));
            }
        }
    }

    /// <summary>The nearest tick to a time (seconds from tick 0).</summary>
    private long TickOf(double sec)
    {
        var k = _segments.Count - 1;
        while (k > 0 && _segments[k].Sec > sec + 1e-9)
        {
            k--;
        }

        var (tick, s0, us) = _segments[k];
        return Math.Max(0, tick + (long)Math.Round((sec - s0) * 1e6 * _resolution / us));
    }
}
