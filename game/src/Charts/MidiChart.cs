using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Riffover.Charts;

/// <summary>A note in ticks, before the tempo map turns it into seconds. <see cref="Lane"/> as in <see cref="Note"/>.</summary>
public readonly record struct TickNote(long On, long Off, int Lane);

/// <summary>A tempo change: from <see cref="Tick"/>, a beat lasts <see cref="UsPerBeat"/> microseconds.</summary>
public readonly record struct TempoChange(long Tick, int UsPerBeat);

/// <summary>
/// Turns a hand-made Frets on Fire / Guitar Hero style notes.mid into a <see cref="Chart"/>: notes
/// 60-64 Easy, 72-76 Medium, 84-88 Hard, 96-100 Expert, green to orange; note-on to note-off is the
/// sustain. Times follow the file's tempo map, and the beat grid comes from it too, so count-ins
/// and bar lines match the song. Only what charts use is parsed: notes, tempo and track names. Only
/// difficulties the file has are written. Ported from tools/eval/Midi.cs.
///
/// Community files hold every instrument in its own named track (PART GUITAR, PART BASS, PART
/// DRUMS, PART VOCALS, EVENTS, BEAT…), and those reuse the same note numbers, so guitar is read
/// from PART GUITAR (or the older name T1 GEMS) only and drums from PART DRUMS (96 kick, 97 red,
/// 98 yellow, 99 blue, 100 green; the same per-difficulty bases). A file with no PART tracks at
/// all (older single-track packs) is read whole, as guitar. Other parts (bass, rhythm, keys, pro
/// guitar, vocals) have no instrument in Riffover yet and are skipped. Open notes, forced HOPO and
/// tap markers, star power and solos aren't read: Riffover works out HOPOs itself.
///
/// <see cref="Build"/> is shared with the .chart reader (<see cref="Import.DotChart"/>), so the two
/// formats convert the same way.
/// </summary>
public static class MidiChart
{
    private static readonly (Difficulty Difficulty, int Base)[] Bases =
    {
        (Difficulty.Easy, 60), (Difficulty.Medium, 72), (Difficulty.Hard, 84), (Difficulty.Expert, 96),
    };

    private static readonly string[] GuitarTracks = { "PART GUITAR", "T1 GEMS" };
    private const string DrumTrack = "PART DRUMS";

    /// <summary>
    /// Notes held this many beats or less are plain notes, not sustains (charts give every note
    /// some length; the usual cutoff is a third of a beat).
    /// </summary>
    public const double SustainCutoffBeats = 1.0 / 3;

    private sealed class Track
    {
        public string Name = "";
        public readonly List<(long On, long Off, int Key)> Notes = new();
    }

    public static Chart Read(byte[] b, string title, string artist, double durationSec)
    {
        if (b.Length < 14 || b[0] != 'M' || b[1] != 'T' || b[2] != 'h' || b[3] != 'd')
        {
            throw new InvalidDataException("not a MIDI file");
        }

        var ntracks = (b[10] << 8) | b[11];
        var division = (b[12] << 8) | b[13];
        if ((division & 0x8000) != 0 || division == 0)
        {
            throw new InvalidDataException("SMPTE time division isn't supported");
        }

        var tempos = new List<TempoChange>();
        var tracks = new List<Track>();
        var i = 14;
        try
        {
            for (var tr = 0; tr < ntracks && i + 8 <= b.Length; tr++)
            {
                var len = (b[i + 4] << 24) | (b[i + 5] << 16) | (b[i + 6] << 8) | b[i + 7];
                i += 8;
                var end = Math.Min(b.Length, i + len);
                long tick = 0;
                byte status = 0;
                var open = new Dictionary<int, long>();
                var track = new Track();
                tracks.Add(track);
                while (i < end)
                {
                    tick += Vlq(b, ref i);
                    var st = b[i];
                    if (st == 0xFF)
                    {
                        var type = b[i + 1];
                        i += 2;
                        var l = (int)Vlq(b, ref i);
                        if (type == 0x51 && l == 3)
                        {
                            tempos.Add(new TempoChange(tick, (b[i] << 16) | (b[i + 1] << 8) | b[i + 2]));
                        }
                        else if (type == 0x03 && track.Name.Length == 0 && l >= 0 && i + l <= b.Length)
                        {
                            track.Name = Encoding.Latin1.GetString(b, i, l).Trim();
                        }

                        i += l;
                        continue;
                    }

                    if (st is 0xF0 or 0xF7)
                    {
                        i++;
                        i += (int)Vlq(b, ref i);
                        continue;
                    }

                    if ((st & 0x80) != 0)
                    {
                        status = st;
                        i++;
                    }

                    var hi = status & 0xF0;
                    if (hi is 0xC0 or 0xD0)
                    {
                        i++;
                        continue;
                    }

                    int key = b[i], vel = b[i + 1];
                    i += 2;
                    if (hi == 0x90 && vel > 0)
                    {
                        open[key] = tick;
                    }
                    else if (hi is 0x80 or 0x90 && open.Remove(key, out var on))
                    {
                        track.Notes.Add((on, tick, key));
                    }
                }

                i = end;
            }
        }
        catch (IndexOutOfRangeException)
        {
            throw new InvalidDataException("MIDI file is truncated");
        }

        static bool Named(Track t, params string[] names) => names.Any(n => t.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
        var hasParts = tracks.Any(t => Named(t, GuitarTracks) || t.Name.StartsWith("PART ", StringComparison.OrdinalIgnoreCase));
        var guitarNotes = (hasParts ? tracks.Where(t => Named(t, GuitarTracks)) : tracks).SelectMany(t => t.Notes).ToList();
        var drumNotes = tracks.Where(t => Named(t, DrumTrack)).SelectMany(t => t.Notes).ToList();

        var parts = new Dictionary<Instrument, Dictionary<Difficulty, List<TickNote>>>
        {
            [Instrument.Guitar] = ByDifficulty(guitarNotes, 5),
            [Instrument.Drums] = ByDifficulty(drumNotes, 6), // 5 lanes, plus 5-lane kits' green
        };
        if (parts[Instrument.Guitar].Count == 0 && parts[Instrument.Drums].Count == 0)
        {
            throw new InvalidDataException(hasParts ? "the MIDI file has no guitar or drum part" : "the MIDI file has no guitar notes");
        }

        return Build(tempos, division, parts, title, artist, durationSec);
    }

    private static Dictionary<Difficulty, List<TickNote>> ByDifficulty(List<(long On, long Off, int Key)> notes, int lanes)
    {
        var result = new Dictionary<Difficulty, List<TickNote>>();
        foreach (var (difficulty, baseKey) in Bases)
        {
            var list = notes.Where(n => n.Key >= baseKey && n.Key < baseKey + lanes)
                .Select(n => new TickNote(n.On, n.Off, n.Key - baseKey)).ToList();
            if (list.Count > 0)
            {
                result[difficulty] = list;
            }
        }

        return result;
    }

    /// <summary>
    /// A chart from notes in ticks: times through the tempo map, sustains longer than
    /// <see cref="SustainCutoffBeats"/> kept (guitar only; drum notes have no length), a beat grid
    /// every <paramref name="division"/> ticks. Drum lane 5 (5-lane kits' green tom) becomes blue.
    /// Throws if there are no notes at all.
    /// </summary>
    public static Chart Build(
        IEnumerable<TempoChange> tempoChanges, int division,
        IReadOnlyDictionary<Instrument, Dictionary<Difficulty, List<TickNote>>> parts,
        string title, string artist, double durationSec)
    {
        if (division <= 0)
        {
            throw new InvalidDataException("the chart's resolution isn't valid");
        }

        // Stable sort, then keep the last tempo at each tick (files often repeat them at tick 0).
        var tempos = tempoChanges.Select((t, k) => (t, k)).OrderBy(x => x.t.Tick).ThenBy(x => x.k).Select(x => x.t)
            .GroupBy(t => t.Tick).Select(g => g.Last()).Where(t => t.UsPerBeat > 0 && t.Tick >= 0).ToList();
        if (tempos.Count == 0 || tempos[0].Tick > 0)
        {
            tempos.Insert(0, new TempoChange(0, 500000));
        }

        double Seconds(long tick)
        {
            double s = 0;
            for (var k = 0; k < tempos.Count; k++)
            {
                var from = tempos[k].Tick;
                var to = k + 1 < tempos.Count ? Math.Min(tick, tempos[k + 1].Tick) : tick;
                if (to <= from)
                {
                    break;
                }

                s += (to - from) * (double)tempos[k].UsPerBeat / 1e6 / division;
            }

            return s;
        }

        var cutoff = (long)Math.Round(division * SustainCutoffBeats);
        var chart = new Chart
        {
            Version = Chart.CurrentVersion,
            Title = title,
            Artist = artist,
            DurationSec = durationSec,
            ChartStartSec = 0,
        };

        long lastOn = 0, lastOff = 0;
        foreach (var (instrument, byDifficulty) in parts.OrderBy(kv => kv.Key))
        {
            var drums = instrument == Instrument.Drums;
            var written = new Dictionary<string, List<Note>>();
            foreach (var (difficulty, notes) in byDifficulty.OrderBy(kv => kv.Key))
            {
                var kept = notes
                    .Select(n => n with { Lane = drums && n.Lane == 5 ? 3 : n.Lane })
                    .Where(n => n.Lane is >= 0 and <= 4 && n.On >= 0)
                    .GroupBy(n => (n.On, n.Lane)).Select(g => g.OrderByDescending(n => n.Off).First())
                    .ToList();
                if (kept.Count == 0)
                {
                    continue;
                }

                written[Chart.Key(difficulty)] = kept
                    .Select(n => new Note
                    {
                        T = Math.Round(Seconds(n.On), 4),
                        Lane = n.Lane,
                        Len = !drums && n.Off - n.On > cutoff ? Math.Round(Seconds(n.Off) - Seconds(n.On), 4) : 0,
                    })
                    .OrderBy(n => n.T).ThenBy(n => n.Lane).ToList();
                lastOn = Math.Max(lastOn, kept.Max(n => n.On));
                lastOff = Math.Max(lastOff, kept.Max(n => Math.Max(n.On, n.Off)));
            }

            if (written.Count > 0)
            {
                chart.Parts[Chart.Key(instrument)] = written;
            }
        }

        if (chart.Parts.Count == 0)
        {
            throw new InvalidDataException("the chart has no notes Riffover can play");
        }

        chart.Bpm = Math.Round(WeightedBpm(tempos, lastOn), 2);
        chart.Beats = BeatGrid(division, Math.Max(durationSec, Seconds(lastOff)), Seconds);
        return chart;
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

    /// <summary>A beat every <paramref name="division"/> ticks from tick 0, until <paramref name="untilSec"/>.</summary>
    private static List<double> BeatGrid(int division, double untilSec, Func<long, double> seconds)
    {
        var beats = new List<double>();
        for (long tick = 0; beats.Count < 20000; tick += division)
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

    private static long Vlq(byte[] b, ref int i)
    {
        long v = 0;
        for (var n = 0; n < 4; n++)
        {
            var c = b[i++];
            v = (v << 7) | (uint)(c & 0x7F);
            if (c < 0x80)
            {
                return v;
            }
        }

        return v;
    }
}
