using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Riffover.Charts.Learn;

namespace Riffover.Charts;

/// <summary>
/// Writes a generated chart as a Frets on Fire / Guitar Hero style notes.mid, the layout
/// <see cref="MidiChart"/> reads: notes 60-64 Easy, 72-76 Medium, 84-88 Hard, 96-100 Expert, green
/// to orange; a chord is notes that start together; a sustain is the note's length. The tempo map
/// follows the charter's beat grid (one tempo change per beat), so bar lines and count-ins match
/// the song when it's read back. Used by tools/chartgen to chart catalog songs that have no
/// hand-made chart.
/// </summary>
public static class MidiChartWriter
{
    /// <summary>Ticks per beat. At 960, a tick is about half a millisecond even at 60 BPM.</summary>
    public const int Division = 960;

    private static readonly (string Name, int Base)[] Bases =
    {
        ("easy", 60), ("medium", 72), ("hard", 84), ("expert", 96),
    };

    /// <summary>Length of a plain (not held) note: well under <see cref="MidiChart.SustainCutoffBeats"/>.</summary>
    private const int PlainTicks = Division / 8;

    /// <summary>The shortest a held note is written, so it still reads back as held.</summary>
    private static readonly int MinSustainTicks = (int)Math.Round(Division * MidiChart.SustainCutoffBeats) + 2;

    /// <summary>
    /// notes.mid for <paramref name="chart"/>'s guitar difficulties and beat grid.
    /// <paramref name="text"/>, when given, is stored as a text event (e.g. which charter made it).
    /// </summary>
    public static byte[] Write(ChartJson chart, string? text = null)
    {
        var map = TempoMap.FromBeats(chart.Beats);

        var tempoTrack = new List<byte>();
        Meta(tempoTrack, 0, 0x03, Encoding.UTF8.GetBytes(chart.Title.Length > 0 ? chart.Title : "Riffover"));
        if (!string.IsNullOrEmpty(text))
        {
            Meta(tempoTrack, 0, 0x01, Encoding.UTF8.GetBytes(text));
        }

        Meta(tempoTrack, 0, 0x58, new byte[] { 4, 2, 24, 8 }); // 4/4
        long last = 0;
        foreach (var (tick, us) in map.Tempos)
        {
            Meta(tempoTrack, tick - last, 0x51, new[] { (byte)(us >> 16), (byte)(us >> 8), (byte)us });
            last = tick;
        }

        Meta(tempoTrack, 0, 0x2F, Array.Empty<byte>());

        // Note events: (tick, isOn, key). Offs sort before ons at the same tick so a note can end
        // exactly where the next one on its key starts.
        var events = new List<(long Tick, bool On, int Key)>();
        foreach (var (name, baseKey) in Bases)
        {
            if (!chart.Difficulties.TryGetValue(name, out var notes))
            {
                continue;
            }

            foreach (var lane in Enumerable.Range(0, 5))
            {
                // A note the charter placed a hair before 0 s (it shifts onsets earlier to
                // land on the attack) starts at 0 s instead.
                var onLane = notes.Where(n => n.Lane == lane)
                    .Select(n => (On: map.TickOf(Math.Max(0, n.T)), Len: n.T < 0 ? Math.Max(0, n.Len + n.T) : n.Len, T: Math.Max(0, n.T)))
                    .OrderBy(n => n.On).ToList();
                for (var i = 0; i < onLane.Count; i++)
                {
                    var (on, len, t) = onLane[i];
                    if (i > 0 && on == onLane[i - 1].On)
                    {
                        continue; // the same gem twice
                    }

                    long off = len > 0 ? Math.Max(map.TickOf(t + len), on + MinSustainTicks) : on + PlainTicks;
                    if (i + 1 < onLane.Count)
                    {
                        off = Math.Min(off, onLane[i + 1].On); // a key can't overlap itself
                    }

                    events.Add((on, true, baseKey + lane));
                    events.Add((Math.Max(off, on + 1), false, baseKey + lane));
                }
            }
        }

        var noteTrack = new List<byte>();
        Meta(noteTrack, 0, 0x03, Encoding.ASCII.GetBytes("PART GUITAR"));
        last = 0;
        foreach (var e in events.OrderBy(e => e.Tick).ThenBy(e => e.On).ThenBy(e => e.Key))
        {
            noteTrack.AddRange(Vlq(e.Tick - last));
            noteTrack.AddRange(new byte[] { e.On ? (byte)0x90 : (byte)0x80, (byte)e.Key, e.On ? (byte)100 : (byte)0 });
            last = e.Tick;
        }

        Meta(noteTrack, 0, 0x2F, Array.Empty<byte>());

        var file = new List<byte> { (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6, 0, 1, 0, 2, Division >> 8, Division & 0xFF };
        foreach (var track in new[] { tempoTrack, noteTrack })
        {
            file.AddRange(new[] { (byte)'M', (byte)'T', (byte)'r', (byte)'k' });
            file.AddRange(new[] { (byte)(track.Count >> 24), (byte)(track.Count >> 16), (byte)(track.Count >> 8), (byte)track.Count });
            file.AddRange(track);
        }

        return file.ToArray();
    }

    private static void Meta(List<byte> track, long delta, byte type, byte[] data)
    {
        track.AddRange(Vlq(delta));
        track.Add(0xFF);
        track.Add(type);
        track.AddRange(Vlq(data.Length));
        track.AddRange(data);
    }

    private static byte[] Vlq(long v)
    {
        var bytes = new List<byte> { (byte)(v & 0x7F) };
        while ((v >>= 7) > 0)
        {
            bytes.Insert(0, (byte)((v & 0x7F) | 0x80));
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// Ticks to seconds and back, from a beat grid: beat k of the grid sits on a multiple of
    /// <see cref="Division"/>. Positions are kept in whole microseconds, as MIDI tempos are, so the
    /// file decodes to exactly these times.
    /// </summary>
    internal sealed class TempoMap
    {
        private readonly List<(long Tick, long Us)> _anchors = new();

        /// <summary>(tick, microseconds per beat) from that tick on.</summary>
        public List<(long Tick, int UsPerBeat)> Tempos { get; } = new();

        public static TempoMap FromBeats(IReadOnlyList<double> beatsSec)
        {
            var beats = beatsSec.Where(b => b >= 0).Distinct().OrderBy(b => b).ToList();
            var map = new TempoMap();
            map._anchors.Add((0, 0));
            if (beats.Count < 2)
            {
                // No usable grid: a steady 120 BPM.
                map.Tempos.Add((0, 500000));
                return map;
            }

            // The file's first beat is at 0 s. Before the grid starts, lay whole beats of the
            // grid's opening tempo back to 0, or fold a fraction of a beat into the first one.
            var period = beats[1] - beats[0];
            var lead = (int)Math.Round(beats[0] / period);
            var start = 0;
            if (lead == 0 && beats[0] > 0)
            {
                start = 1;
                lead = 1;
            }

            long tick = 0;
            if (beats[start] > 0)
            {
                tick = (long)lead * Division;
                map._anchors.Add((tick, Us(beats[start])));
            }

            for (var i = start + 1; i < beats.Count; i++)
            {
                tick += Division;
                map._anchors.Add((tick, Us(beats[i])));
            }

            for (var k = 0; k + 1 < map._anchors.Count; k++)
            {
                var (t0, u0) = map._anchors[k];
                var (t1, u1) = map._anchors[k + 1];
                var perBeat = (u1 - u0) * Division / (t1 - t0);
                map.Tempos.Add((t0, (int)Math.Clamp(perBeat, 1, 0xFFFFFF)));
            }

            // Re-derive anchor times from the integer tempos, exactly as a reader will.
            long us = 0;
            for (var k = 0; k < map._anchors.Count; k++)
            {
                if (k > 0)
                {
                    us += (map._anchors[k].Tick - map._anchors[k - 1].Tick) * map.Tempos[k - 1].UsPerBeat / Division;
                }

                map._anchors[k] = (map._anchors[k].Tick, us);
            }

            return map;
        }

        private static long Us(double sec) => (long)Math.Round(sec * 1e6);

        public long TickOf(double sec)
        {
            var us = sec * 1e6;
            var k = _anchors.Count - 1;
            while (k > 0 && _anchors[k].Us > us)
            {
                k--;
            }

            var tempo = Tempos[Math.Min(k, Tempos.Count - 1)].UsPerBeat;
            return _anchors[k].Tick + (long)Math.Round((us - _anchors[k].Us) * Division / tempo);
        }
    }
}
