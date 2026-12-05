using System.Text;

namespace Riffover.Tests.Import;

/// <summary>Small synthetic chart files, built in code (no real charts live in the repo).</summary>
internal static class Fixtures
{
    /// <summary>
    /// A type 1 MIDI file: a tempo track (named like community files' first track), then one
    /// track per entry, each named and holding notes in absolute ticks.
    /// </summary>
    public static byte[] Midi(int division, (long Tick, int UsPerBeat)[] tempos, params (string Name, (long On, long Off, int Key)[] Notes)[] tracks)
    {
        var all = new List<List<byte>>();
        var tempoTrack = new List<byte>();
        tempoTrack.AddRange(Name("riffover-test"));
        long last = 0;
        foreach (var (tick, us) in tempos)
        {
            tempoTrack.AddRange(Vlq(tick - last));
            tempoTrack.AddRange(new byte[] { 0xFF, 0x51, 3, (byte)(us >> 16), (byte)(us >> 8), (byte)us });
            last = tick;
        }

        tempoTrack.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 });
        all.Add(tempoTrack);

        foreach (var (name, notes) in tracks)
        {
            var track = new List<byte>();
            track.AddRange(Name(name));
            var events = notes.SelectMany(n => new[] { (Tick: n.On, On: true, n.Key), (Tick: n.Off, On: false, n.Key) })
                .OrderBy(e => e.Tick).ThenBy(e => e.On).ToList();
            last = 0;
            foreach (var e in events)
            {
                track.AddRange(Vlq(e.Tick - last));
                track.AddRange(e.On ? new byte[] { 0x90, (byte)e.Key, 100 } : new byte[] { 0x80, (byte)e.Key, 64 });
                last = e.Tick;
            }

            track.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 });
            all.Add(track);
        }

        var file = new List<byte> { (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6, 0, 1, (byte)(all.Count >> 8), (byte)all.Count, (byte)(division >> 8), (byte)(division & 0xFF) };
        foreach (var track in all)
        {
            file.AddRange("MTrk"u8.ToArray());
            file.AddRange(new[] { (byte)(track.Count >> 24), (byte)(track.Count >> 16), (byte)(track.Count >> 8), (byte)track.Count });
            file.AddRange(track);
        }

        return file.ToArray();
    }

    private static IEnumerable<byte> Name(string name)
    {
        var bytes = Encoding.ASCII.GetBytes(name);
        return new byte[] { 0, 0xFF, 0x03 }.Concat(Vlq(bytes.Length)).Concat(bytes);
    }

    public static byte[] Vlq(long v)
    {
        var bytes = new List<byte> { (byte)(v & 0x7F) };
        while ((v >>= 7) > 0)
        {
            bytes.Insert(0, (byte)((v & 0x7F) | 0x80));
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// A notes.chart at resolution 192: 120 BPM, then 60 BPM from tick 768 (2.0 s). Guitar notes
    /// with sustains, a forced flag and open notes; a drum part; a bass part Riffover can't play.
    /// </summary>
    public const string DotChartText = """
        [Song]
        {
          Name = "Feelings"
          Artist = "Sectoid"
          Charter = "Chart Person"
          Offset = 0
          Resolution = 192
          Player2 = bass
          MusicStream = "song.ogg"
        }
        [SyncTrack]
        {
          0 = TS 4
          0 = B 120000
          768 = TS 3 2
          768 = A 2000000
          768 = B 60000
        }
        [Events]
        {
          0 = E "section Intro"
        }
        [ExpertSingle]
        {
          0 = N 0 0
          384 = N 4 384
          384 = S 2 768
          768 = N 2 960
          960 = N 1 32
          960 = N 5 0
          1152 = N 7 0
          1344 = N 0 64
          1536 = N 3 65
          1536 = E solo
        }
        [EasySingle]
        {
          768 = N 2 0
          960 = N 4 192
        }
        [ExpertDoubleBass]
        {
          0 = N 3 0
        }
        [ExpertDrums]
        {
          0 = N 0 0
          0 = N 2 0
          0 = N 66 0
          192 = N 1 0
          192 = N 32 0
          384 = N 4 0
        }
        """;

    /// <summary>The same song as <see cref="DotChartText"/>, as a community notes.mid.</summary>
    public static byte[] EquivalentMidi() => Midi(
        192,
        new[] { (0L, 500_000), (768L, 1_000_000) },
        ("PART GUITAR", new (long, long, int)[]
        {
            (0, 1, 96), (384, 768, 100), (768, 1728, 98), (960, 992, 97), (1344, 1408, 96), (1536, 1601, 99),
            (768, 769, 62), (960, 1152, 64),
            (960, 961, 101), // forced HOPO marker: not a note
            (384, 1152, 116), // star power: not a note
        }),
        ("PART BASS", new (long, long, int)[] { (0, 10, 99) }),
        ("PART DRUMS", new (long, long, int)[] { (0, 1, 96), (0, 1, 98), (192, 193, 97), (192, 193, 95), (384, 385, 100), (0, 1, 110) }),
        ("EVENTS", new (long, long, int)[] { (0, 10, 96) }),
        ("BEAT", new (long, long, int)[] { (0, 10, 12), (192, 202, 13) }));
}
