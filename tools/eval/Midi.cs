namespace Riffover.Eval;

/// <summary>One note of a hand-made chart: time and length in seconds, lane 0 (green) to 4 (orange).</summary>
public readonly record struct RefNote(double T, int Lane, double Len);

/// <summary>
/// Reads Frets on Fire / Guitar Hero style notes.mid charts: notes 60-64 Easy, 72-76 Medium, 84-88
/// Hard, 96-100 Expert, green to orange (for drums: kick, red, yellow, blue, green). Times follow the
/// file's tempo map. The guitar part is the <c>PART GUITAR</c> track (or <c>T1 GEMS</c>, or every
/// track when none is named, as in the Frets on Fire packs); drums are <c>PART DRUMS</c>. Only what
/// charts use is parsed: notes, tempo and track names.
/// </summary>
public static class Midi
{
    public static readonly (string Name, int Base)[] Difficulties =
    {
        ("easy", 60), ("medium", 72), ("hard", 84), ("expert", 96),
    };

    /// <param name="Difficulties">The guitar part by difficulty.</param>
    /// <param name="Bass">The bass part by difficulty; empty when the chart has none.</param>
    /// <param name="Drums">The drum part by difficulty, lanes 0 kick to 4 green; empty when the chart has none.</param>
    public sealed record Chart(Dictionary<string, List<RefNote>> Difficulties, double Bpm, Dictionary<string, List<RefNote>> Drums, Dictionary<string, List<RefNote>> Bass);

    public static Chart Read(string path)
    {
        var b = File.ReadAllBytes(path);
        if (b.Length < 14 || b[0] != 'M' || b[1] != 'T' || b[2] != 'h' || b[3] != 'd')
        {
            throw new InvalidDataException($"{path}: not a MIDI file");
        }

        int ntracks = (b[10] << 8) | b[11];
        int division = (b[12] << 8) | b[13];
        if ((division & 0x8000) != 0)
        {
            throw new InvalidDataException($"{path}: SMPTE time division isn't supported");
        }

        var tempos = new List<(long Tick, int UsPerBeat)>();
        var notes = new List<(long On, long Off, int Key, int Track)>();
        var names = new Dictionary<int, string>();
        int i = 14;
        for (int tr = 0; tr < ntracks && i + 8 <= b.Length; tr++)
        {
            int len = (b[i + 4] << 24) | (b[i + 5] << 16) | (b[i + 6] << 8) | b[i + 7];
            i += 8;
            int end = i + len;
            long tick = 0;
            byte status = 0;
            var open = new Dictionary<int, long>();
            while (i < end)
            {
                tick += Vlq(b, ref i);
                byte st = b[i];
                if (st == 0xFF)
                {
                    byte type = b[i + 1];
                    i += 2;
                    int l = (int)Vlq(b, ref i);
                    if (type == 0x51 && l == 3)
                    {
                        tempos.Add((tick, (b[i] << 16) | (b[i + 1] << 8) | b[i + 2]));
                    }
                    else if (type == 0x03 && !names.ContainsKey(tr))
                    {
                        names[tr] = System.Text.Encoding.ASCII.GetString(b, i, l).Trim();
                    }

                    i += l;
                    continue;
                }

                if (st is 0xF0 or 0xF7)
                {
                    i++;
                    int l = (int)Vlq(b, ref i); // on its own line: "i += Vlq(b, ref i)" would start from the i before the length
                    i += l;
                    continue;
                }

                if ((st & 0x80) != 0)
                {
                    status = st;
                    i++;
                }

                int hi = status & 0xF0;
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
                else if (hi == 0x80 || hi == 0x90)
                {
                    if (open.Remove(key, out var on))
                    {
                        notes.Add((on, tick, key, tr));
                    }
                }
            }

            i = end;
        }

        if (tempos.Count == 0 || tempos[0].Tick > 0)
        {
            tempos.Insert(0, (0, 500000));
        }

        // Stable sort, then keep the last tempo at each tick (files often repeat them at tick 0).
        tempos = tempos.Select((t, k) => (t, k)).OrderBy(x => x.t.Tick).ThenBy(x => x.k).Select(x => x.t)
            .GroupBy(t => t.Tick).Select(g => g.Last()).ToList();
        double Seconds(long tick)
        {
            double s = 0;
            for (int k = 0; k < tempos.Count; k++)
            {
                long from = tempos[k].Tick;
                long to = k + 1 < tempos.Count ? Math.Min(tick, tempos[k + 1].Tick) : tick;
                if (to <= from)
                {
                    break; // tempos are distinct and sorted, so nothing later applies
                }

                s += (to - from) * tempos[k].UsPerBeat / 1e6 / division;
            }

            return s;
        }

        int? TrackNamed(params string[] wanted) =>
            names.Where(kv => wanted.Any(w => string.Equals(kv.Value, w, StringComparison.OrdinalIgnoreCase))).Select(kv => (int?)kv.Key).FirstOrDefault();

        Dictionary<string, List<RefNote>> Part(Func<int, bool> inTrack)
        {
            var part = new Dictionary<string, List<RefNote>>();
            foreach (var (name, baseKey) in Difficulties)
            {
                var list = notes.Where(n => inTrack(n.Track) && n.Key >= baseKey && n.Key < baseKey + 5)
                    .Select(n => new RefNote(Seconds(n.On), n.Key - baseKey, Seconds(n.Off) - Seconds(n.On)))
                    .OrderBy(n => n.T).ThenBy(n => n.Lane).ToList();
                if (list.Count > 0)
                {
                    part[name] = list;
                }
            }

            return part;
        }

        // The guitar part: its own track when the file names one; the Frets on Fire packs have just the one track.
        var guitarTrack = TrackNamed("PART GUITAR", "T1 GEMS");
        var anyPartTrack = names.Values.Any(n => n.StartsWith("PART ", StringComparison.OrdinalIgnoreCase));
        var result = Part(t => guitarTrack is { } g ? t == g : !anyPartTrack);
        var drumTrack = TrackNamed("PART DRUMS");
        var drums = drumTrack is { } d ? Part(t => t == d) : new Dictionary<string, List<RefNote>>();

        // Weighted by how long each tempo lasts up to the last note.
        double last = notes.Count > 0 ? notes.Max(n => (double)n.On) : 0;
        double sum = 0, weight = 0;
        for (int k = 0; k < tempos.Count; k++)
        {
            double from = tempos[k].Tick, to = k + 1 < tempos.Count ? tempos[k + 1].Tick : Math.Max(last, from + 1);
            sum += (to - from) * (60e6 / tempos[k].UsPerBeat);
            weight += to - from;
        }

        return new Chart(result, weight > 0 ? sum / weight : 120, drums, TrackNamed("PART BASS") is { } bassTrack ? Part(t => t == bassTrack) : new Dictionary<string, List<RefNote>>());
    }

    private static long Vlq(byte[] b, ref int i)
    {
        long v = 0;
        while (true)
        {
            byte c = b[i++];
            v = (v << 7) | (uint)(c & 0x7F);
            if (c < 0x80)
            {
                return v;
            }
        }
    }
}
