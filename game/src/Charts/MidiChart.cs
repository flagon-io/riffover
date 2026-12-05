using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Riffover.Charts;

/// <summary>
/// Turns a hand-made Frets on Fire / Guitar Hero style notes.mid into a <see cref="Chart"/>: notes
/// 60-64 Easy, 72-76 Medium, 84-88 Hard, 96-100 Expert, green to orange; note-on to note-off is the
/// sustain. Times follow the file's tempo map, and the beat grid comes from it too, so count-ins
/// and bar lines match the song. Only what charts use is parsed: notes and tempo. Only difficulties
/// the file has are written. Ported from tools/eval/Midi.cs.
/// </summary>
public static class MidiChart
{
    private static readonly (Difficulty Difficulty, int Base)[] Bases =
    {
        (Difficulty.Easy, 60), (Difficulty.Medium, 72), (Difficulty.Hard, 84), (Difficulty.Expert, 96),
    };

    /// <summary>
    /// Notes held this many beats or less are plain notes, not sustains (charts give every note
    /// some length; the usual cutoff is a third of a beat).
    /// </summary>
    public const double SustainCutoffBeats = 1.0 / 3;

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

        var tempos = new List<(long Tick, int UsPerBeat)>();
        var notes = new List<(long On, long Off, int Key)>();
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
                            tempos.Add((tick, (b[i] << 16) | (b[i + 1] << 8) | b[i + 2]));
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
                        notes.Add((on, tick, key));
                    }
                }

                i = end;
            }
        }
        catch (IndexOutOfRangeException)
        {
            throw new InvalidDataException("MIDI file is truncated");
        }

        if (tempos.Count == 0 || tempos[0].Tick > 0)
        {
            tempos.Insert(0, (0, 500000));
        }

        // Stable sort, then keep the last tempo at each tick (files often repeat them at tick 0).
        tempos = tempos.Select((t, k) => (t, k)).OrderBy(x => x.t.Tick).ThenBy(x => x.k).Select(x => x.t)
            .GroupBy(t => t.Tick).Select(g => g.Last()).Where(t => t.UsPerBeat > 0).ToList();
        if (tempos.Count == 0 || tempos[0].Tick > 0)
        {
            tempos.Insert(0, (0, 500000));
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

                s += (to - from) * tempos[k].UsPerBeat / 1e6 / division;
            }

            return s;
        }

        var cutoff = (long)Math.Round(division * SustainCutoffBeats);
        var guitar = new Dictionary<string, List<Note>>();
        foreach (var (difficulty, baseKey) in Bases)
        {
            var list = notes.Where(n => n.Key >= baseKey && n.Key < baseKey + 5)
                .Select(n => new Note
                {
                    T = Math.Round(Seconds(n.On), 4),
                    Lane = n.Key - baseKey,
                    Len = n.Off - n.On > cutoff ? Math.Round(Seconds(n.Off) - Seconds(n.On), 4) : 0,
                })
                .OrderBy(n => n.T).ThenBy(n => n.Lane).ToList();
            if (list.Count > 0)
            {
                guitar[Chart.Key(difficulty)] = list;
            }
        }

        if (guitar.Count == 0)
        {
            throw new InvalidDataException("the MIDI file has no guitar notes");
        }

        var lastTick = notes.Max(n => n.Off);
        var chart = new Chart
        {
            Version = Chart.CurrentVersion,
            Title = title,
            Artist = artist,
            DurationSec = durationSec,
            Bpm = Math.Round(WeightedBpm(tempos, notes.Max(n => n.On)), 2),
            ChartStartSec = 0,
            Beats = BeatGrid(tempos, division, Math.Max(durationSec, Seconds(lastTick)), Seconds),
        };
        chart.Parts[Chart.Key(Instrument.Guitar)] = guitar;
        return chart;
    }

    /// <summary>Tempo weighted by how long each lasts, up to the last note.</summary>
    private static double WeightedBpm(List<(long Tick, int UsPerBeat)> tempos, long last)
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
    private static List<double> BeatGrid(List<(long Tick, int UsPerBeat)> tempos, int division, double untilSec, Func<long, double> seconds)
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
