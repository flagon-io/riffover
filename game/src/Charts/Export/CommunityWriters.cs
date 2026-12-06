using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Riffover.Charts.Export;

/// <summary>
/// Writes a <see cref="TickChart"/> (HOPOs settled) as a community notes.chart, the layout
/// <see cref="Import.DotChart"/> reads (GuitarGame_ChartFormats, "chart-format"). A note gets
/// N 5 only where the notes.chart natural rule (65/192 of a beat) would get its HOPO state
/// wrong, N 6 when it's a tap and N 7 when it's open; star power is S 2, solos E solo / soloend,
/// lanes S 65 / S 66. Drums: N 32 2x kicks (from Expert+) in the Expert track, cymbals N 66-68,
/// accents N 34-38, ghosts N 40-44, fills S 64, disco flips <c>E mix_d_drums0d</c>. A big rock
/// ending is written for drums (S 64 after a <c>coda</c> event); notes.chart has no way to mark
/// one on other parts.
/// </summary>
public static class DotChartWriter
{
    private static readonly (Instrument Instrument, string Name)[] Tracks =
    {
        (Instrument.Guitar, "Single"), (Instrument.Bass, "DoubleBass"), (Instrument.Rhythm, "DoubleRhythm"),
        (Instrument.Keys, "Keyboard"), (Instrument.Drums, "Drums"),
    };

    /// <param name="song">The [Song] values besides Resolution and Offset (Name, Artist, Charter…).</param>
    public static string Write(TickChart chart, IEnumerable<KeyValuePair<string, string>> song)
    {
        var sb = new StringBuilder();
        sb.Append("[Song]\n{\n");
        foreach (var (k, v) in song)
        {
            sb.Append($"  {k} = \"{Quote(v)}\"\n");
        }

        sb.Append("  Offset = 0\n");
        sb.Append(CultureInfo.InvariantCulture, $"  Resolution = {chart.Resolution}\n");
        sb.Append("}\n[SyncTrack]\n{\n");
        var sync = chart.TimeSignatures.Select(s => (s.Tick, 0, Line: $"TS {s.Num}" + (s.Den == 4 ? "" : $" {Log2(s.Den)}")))
            .Concat(chart.NormalizedTempos().Select(t => (t.Tick, 1, Line: $"B {Math.Round(60e9 / t.UsPerBeat)}")))
            .OrderBy(e => e.Tick).ThenBy(e => e.Item2);
        foreach (var (tick, _, line) in sync)
        {
            sb.Append(CultureInfo.InvariantCulture, $"  {tick} = {line}\n");
        }

        sb.Append("}\n[Events]\n{\n");
        var coda = chart.Parts.GetValueOrDefault(Instrument.Drums)?.BigRockEndings.Select(p => (long?)p.On).Min();
        var globals = chart.Sections.Select(s => (s.Tick, 1, $"E \"section {Quote(s.Name)}\""))
            .Concat(coda is { } c ? new[] { (c, 1, "E \"coda\"") } : Array.Empty<(long, int, string)>());
        // notes.chart has no sung pitches, but other games show its lyrics as karaoke: the lead
        // vocal's phrases and syllables (slides carry no syllable of their own).
        if (chart.Vocals.GetValueOrDefault(Chart.LeadVocals) is { Notes.Count: > 0 } lead)
        {
            globals = globals
                .Concat(lead.Phrases.SelectMany(p => new[] { (p.On, 0, "E \"phrase_start\""), (p.Off, -1, "E \"phrase_end\"") }))
                .Concat(lead.Notes.Where(n => n.Lyric.Length > 0 && n.Lyric.TrimEnd('$') != "+").Select(n => (n.On, 2, $"E \"lyric {Quote(n.Lyric)}\"")));
        }

        foreach (var (tick, _, line) in globals.OrderBy(e => e.Item1).ThenBy(e => e.Item2))
        {
            sb.Append(CultureInfo.InvariantCulture, $"  {tick} = {line}\n");
        }

        sb.Append("}\n");
        foreach (var (instrument, name) in Tracks)
        {
            if (!chart.Parts.TryGetValue(instrument, out var part))
            {
                continue;
            }

            var drums = instrument == Instrument.Drums;
            foreach (var difficulty in new[] { Difficulty.Expert, Difficulty.Hard, Difficulty.Medium, Difficulty.Easy })
            {
                if (!part.Notes.TryGetValue(difficulty, out var notes) || notes.Count == 0)
                {
                    continue;
                }

                var events = new List<(long Tick, int Order, string Line)>();
                if (drums)
                {
                    AddDrumEvents(events, part, difficulty, notes);
                }
                var chords = HopoRules.Chords(notes);
                var natural = HopoRules.Natural(chords, HopoRules.DefaultThreshold(chart.Resolution, midi: false), midi: false);
                for (var k = 0; k < chords.Count; k++)
                {
                    var (tick, _, index) = chords[k];
                    var flags = TickFlags.None;
                    foreach (var i in index)
                    {
                        var n = notes[i];
                        flags |= n.Flags;
                        var lane = n.Open && !drums ? 7 : n.Lane;
                        events.Add((tick, lane, $"N {lane} {Math.Max(0, n.Off - n.On)}"));
                    }

                    if (drums)
                    {
                        continue;
                    }

                    if ((flags & TickFlags.Tap) != 0)
                    {
                        events.Add((tick, 6, "N 6 0"));
                    }
                    else if (((flags & TickFlags.Hopo) != 0) != natural[k])
                    {
                        events.Add((tick, 5, "N 5 0"));
                    }
                }

                foreach (var p in part.StarPower?.GetValueOrDefault(difficulty) ?? new List<TickPhrase>())
                {
                    events.Add((p.On, 20, $"S 2 {p.Off - p.On}"));
                }

                foreach (var p in part.Solos.GetValueOrDefault(difficulty) ?? new List<TickPhrase>())
                {
                    events.Add((p.On, 30, "E solo"));
                    events.Add((Math.Max(p.On, p.Off - 1), 31, "E soloend")); // soloend's own tick is in the solo
                }

                foreach (var l in part.Lanes.GetValueOrDefault(difficulty) ?? new List<TickLane>())
                {
                    events.Add((l.On, 21, $"S {(l.Kind == LaneKind.Single ? 65 : 66)} {l.Off - l.On}"));
                }

                sb.Append('[').Append(difficulty).Append(name).Append("]\n{\n");
                foreach (var (tick, _, line) in events.OrderBy(e => e.Tick).ThenBy(e => e.Order))
                {
                    sb.Append(CultureInfo.InvariantCulture, $"  {tick} = {line}\n");
                }

                sb.Append("}\n");
            }
        }

        return sb.ToString();
    }

    /// <summary>Drum modifiers, 2x kicks, fills, big rock endings and disco flips for one difficulty's track.</summary>
    private static void AddDrumEvents(List<(long Tick, int Order, string Line)> events, TickPart part, Difficulty difficulty, List<TickNote> notes)
    {
        foreach (var n in notes.Where(n => n.Lane > 0))
        {
            if ((n.Flags & TickFlags.Cymbal) != 0 && n.Lane >= 2)
            {
                events.Add((n.On, 64 + n.Lane, $"N {64 + n.Lane} 0"));
            }

            if ((n.Flags & TickFlags.Accent) != 0)
            {
                events.Add((n.On, 33 + n.Lane, $"N {33 + n.Lane} 0"));
            }
            else if ((n.Flags & TickFlags.Ghost) != 0)
            {
                events.Add((n.On, 39 + n.Lane, $"N {39 + n.Lane} 0"));
            }
        }

        if (difficulty == Difficulty.Expert && part.Notes.TryGetValue(Difficulty.ExpertPlus, out var plus))
        {
            foreach (var n in plus.Where(n => (n.Flags & TickFlags.DoubleKick) != 0))
            {
                events.Add((n.On, 32, "N 32 0"));
            }
        }

        // Fills and big rock endings include their end tick.
        foreach (var p in (part.Fills.GetValueOrDefault(difficulty) ?? new List<TickPhrase>()).Concat(part.BigRockEndings))
        {
            events.Add((p.On, 22, $"S 64 {Math.Max(0, p.Off - p.On - 1)}"));
        }

        foreach (var p in part.DiscoFlips.GetValueOrDefault(difficulty) ?? new List<TickPhrase>())
        {
            var d = (int)difficulty;
            events.Add((p.On, 32, $"E mix_{d}_drums0d"));
            if (p.Off < long.MaxValue / 8)
            {
                events.Add((p.Off, 33, $"E mix_{d}_drums0"));
            }
        }
    }

    private static int Log2(int den)
    {
        var e = 0;
        while ((1 << e) < den && e < 6)
        {
            e++;
        }

        return e;
    }

    private static string Quote(string s) => s.Replace('"', '\'').Replace('\n', ' ').Replace('\r', ' ');
}

/// <summary>
/// Writes a <see cref="TickChart"/> (HOPOs settled) as a community notes.mid, the layout
/// <see cref="MidiChart"/> reads (GuitarGame_ChartFormats, "mid-format"): a tempo track (tempos,
/// time signatures), EVENTS ([section …]), then one PART track per instrument. Force HOPO
/// (base+5) and force strum (base+6) markers go only where the notes.mid natural rule (a third of
/// a beat plus a tick) would get a note wrong. Open notes and taps use the "PS" SysEx phrases
/// (the most widely read way, per the format docs) on a green note, or, when a track has an open
/// and a green on the same tick, <c>[ENHANCED_OPENS]</c> notes (base-1) for that track. Star power
/// is note 116, solos 103, lanes 126 / 127 (velocity 45 when Hard has the same lane), big rock
/// endings 120-124: one set per track, from Expert (the hardest standard difficulty). Drums: 95
/// 2x kicks (from Expert+), 110-112 tom markers on a pro kit, 109 flams, 120-124 fills (a
/// <c>[coda]</c> on EVENTS before a big rock ending), accents and ghosts as velocity 127 / 1 with
/// <c>[ENABLE_CHART_DYNAMICS]</c>, disco flips as <c>[mix d drums0d]</c>. Plain notes are written
/// an eighth of a beat long; sustains at least a third of a beat (the format's cutoff). Sung parts
/// go to <c>PART VOCALS</c> and <c>HARM1</c>-<c>HARM3</c>: pitched notes 36-84 with each lyric as a
/// lyric event on its note, phrases 105 (106 for the second and third harmony), star power 116,
/// percussion 96 / 97.
/// </summary>
public static class MidiFileWriter
{
    private static readonly (Instrument Instrument, string Name)[] Tracks =
    {
        (Instrument.Guitar, "PART GUITAR"), (Instrument.Bass, "PART BASS"), (Instrument.Rhythm, "PART RHYTHM"),
        (Instrument.Keys, "PART KEYS"), (Instrument.Drums, "PART DRUMS"),
    };

    /// <summary>Sung tracks per <see cref="Chart.Vocals"/> key.</summary>
    private static readonly (string Key, string Name)[] VocalTracks =
    {
        (Chart.LeadVocals, "PART VOCALS"), ("harm1", "HARM1"), ("harm2", "HARM2"), ("harm3", "HARM3"),
    };

    private static readonly int[] Bases = { 60, 72, 84, 96 };

    /// <param name="name">Name of the first (tempo) track: the song title.</param>
    /// <param name="text">A text event on the tempo track (e.g. which program wrote the file), or null.</param>
    public static byte[] Write(TickChart chart, string name, string? text = null)
    {
        var res = chart.Resolution;
        var tempo = new List<(long Tick, int Order, byte[] Bytes)>
        {
            (0, 0, Meta(0x03, Encoding.UTF8.GetBytes(name.Length > 0 ? name : "Riffover"))),
        };
        if (!string.IsNullOrEmpty(text))
        {
            tempo.Add((0, 1, Meta(0x01, Encoding.UTF8.GetBytes(text))));
        }

        foreach (var s in chart.TimeSignatures)
        {
            var e = 0;
            while ((1 << e) < s.Den && e < 6)
            {
                e++;
            }

            tempo.Add((s.Tick, 2, Meta(0x58, new byte[] { (byte)s.Num, (byte)e, 24, 8 })));
        }

        foreach (var t in chart.NormalizedTempos())
        {
            var us = Math.Clamp(t.UsPerBeat, 1, 0xFFFFFF);
            tempo.Add((t.Tick, 3, Meta(0x51, new[] { (byte)(us >> 16), (byte)(us >> 8), (byte)us })));
        }

        var tracks = new List<List<(long Tick, int Order, byte[] Bytes)>> { tempo };
        var coda = chart.Parts.GetValueOrDefault(Instrument.Drums)?.BigRockEndings.Select(p => (long?)p.On).Min();
        if (chart.Sections.Count > 0 || coda != null)
        {
            var events = new List<(long, int, byte[])> { (0, 0, Meta(0x03, "EVENTS"u8.ToArray())) };
            events.AddRange(chart.Sections.Select(s => (s.Tick, 1, Meta(0x01, Encoding.UTF8.GetBytes($"[section {s.Name}]")))));
            if (coda is { } c)
            {
                events.Add((c, 1, Meta(0x01, "[coda]"u8.ToArray())));
            }

            tracks.Add(events);
        }

        var plain = Math.Max(1, res / 8);
        var minSustain = (long)Math.Ceiling(res * TickChart.MidiSustainCutoffBeats);
        foreach (var (instrument, trackName) in Tracks)
        {
            if (!chart.Parts.TryGetValue(instrument, out var part) || part.Notes.Count == 0)
            {
                continue;
            }

            var drums = instrument == Instrument.Drums;
            var track = new List<(long Tick, int Order, byte[] Bytes)> { (0, 0, Meta(0x03, Encoding.ASCII.GetBytes(trackName))) };
            var spans = new List<(long On, long Off, int Key, int Vel)>();
            var standard = part.Notes.Where(kv => kv.Key != Difficulty.ExpertPlus).ToList();
            var enhancedOpens = !drums && standard.Any(kv => kv.Value.Any(n => n.Open && kv.Value.Any(g => !g.Open && g.Lane == 0 && g.On == n.On)));
            if (enhancedOpens)
            {
                track.Add((0, 1, Meta(0x01, "[ENHANCED_OPENS]"u8.ToArray())));
            }

            var dynamics = drums && standard.Any(kv => kv.Value.Any(n => (n.Flags & (TickFlags.Accent | TickFlags.Ghost)) != 0));
            if (dynamics)
            {
                track.Add((0, 1, Meta(0x01, "[ENABLE_CHART_DYNAMICS]"u8.ToArray())));
            }

            foreach (var (difficulty, notes) in standard)
            {
                var baseKey = Bases[(int)difficulty];
                var d = (byte)(int)difficulty;
                var chords = HopoRules.Chords(notes);
                var natural = HopoRules.Natural(chords, HopoRules.DefaultThreshold(res, midi: true), midi: true);
                var greens = notes.Where(n => !n.Open && n.Lane == 0).Select(n => n.On).ToHashSet();
                for (var k = 0; k < chords.Count; k++)
                {
                    var (tick, _, index) = chords[k];
                    var flags = TickFlags.None;
                    foreach (var i in index)
                    {
                        var n = notes[i];
                        flags |= n.Flags;
                        if (n.Open && (drums || (!enhancedOpens && greens.Contains(n.On))))
                        {
                            continue;
                        }

                        var len = n.Off - n.On;
                        var off = drums || len <= 0 ? n.On + plain : n.On + Math.Max(len, minSustain);
                        var vel = (n.Flags & TickFlags.Accent) != 0 ? 127 : (n.Flags & TickFlags.Ghost) != 0 ? 1 : 100;
                        spans.Add((n.On, off, n.Open && enhancedOpens ? baseKey - 1 : baseKey + (n.Open ? 0 : n.Lane), drums ? vel : 100));
                        if (n.Open && !enhancedOpens)
                        {
                            AddSysEx(track, n.On, n.On + 1, d, 0x01);
                        }

                        if (drums && chart.Drums == TickDrumKit.Pro && n.Lane >= 2 && (n.Flags & TickFlags.Cymbal) == 0)
                        {
                            spans.Add((n.On, n.On + plain, MidiChart.TomYellowNote + n.Lane - 2, 100));
                        }

                        if (drums && (n.Flags & TickFlags.Flam) != 0)
                        {
                            spans.Add((n.On, n.On + plain, MidiChart.FlamNote, 100));
                        }
                    }

                    if (drums)
                    {
                        continue;
                    }

                    if ((flags & TickFlags.Tap) != 0)
                    {
                        AddSysEx(track, tick, tick + 1, d, 0x04);
                    }
                    else if (((flags & TickFlags.Hopo) != 0) != natural[k])
                    {
                        spans.Add((tick, tick + 1, baseKey + ((flags & TickFlags.Hopo) != 0 ? 5 : 6), 100));
                    }
                }

                if (drums)
                {
                    foreach (var p in part.DiscoFlips.GetValueOrDefault(difficulty) ?? new List<TickPhrase>())
                    {
                        track.Add((p.On, 1, Meta(0x01, Encoding.ASCII.GetBytes($"[mix {d} drums0d]"))));
                        if (p.Off < long.MaxValue / 8)
                        {
                            track.Add((p.Off, 1, Meta(0x01, Encoding.ASCII.GetBytes($"[mix {d} drums0]"))));
                        }
                    }
                }
            }

            if (drums && part.Notes.TryGetValue(Difficulty.ExpertPlus, out var plus))
            {
                spans.AddRange(plus.Where(n => (n.Flags & TickFlags.DoubleKick) != 0).Select(n => (n.On, n.On + plain, MidiChart.DoubleKickNote, 100)));
            }

            // One set of phrases per track: Expert's (else the hardest there is).
            var top = standard.Count > 0 ? standard.Max(kv => kv.Key) : part.Notes.Keys.Max();
            foreach (var p in part.StarPower?.GetValueOrDefault(top) ?? new List<TickPhrase>())
            {
                spans.Add((p.On, p.Off, MidiChart.StarPowerNote, 100));
            }

            foreach (var p in part.Solos.GetValueOrDefault(top) ?? new List<TickPhrase>())
            {
                spans.Add((p.On, p.Off, MidiChart.SoloNote, 100));
            }

            var hardLanes = part.Lanes.GetValueOrDefault(Difficulty.Hard)?.ToHashSet() ?? new HashSet<TickLane>();
            foreach (var l in part.Lanes.GetValueOrDefault(top) ?? new List<TickLane>())
            {
                spans.Add((l.On, l.Off, l.Kind == LaneKind.Single ? MidiChart.SingleLaneNote : MidiChart.DoubleLaneNote, hardLanes.Contains(l) ? 45 : 100));
            }

            // Fills and big rock endings: all five markers. A fill includes its end tick, a note's off doesn't.
            foreach (var p in (drums ? part.Fills.GetValueOrDefault(top) ?? new List<TickPhrase>() : new List<TickPhrase>()).Concat(part.BigRockEndings))
            {
                for (var key = MidiChart.FillFirstNote; key <= MidiChart.FillLastNote; key++)
                {
                    spans.Add((p.On, Math.Max(p.On + 1, p.Off), key, 100));
                }
            }

            AddSpans(track, spans);
            tracks.Add(track);
        }

        foreach (var (key, trackName) in VocalTracks)
        {
            if (chart.Vocals.GetValueOrDefault(key) is not { Notes.Count: > 0 } vocals)
            {
                continue;
            }

            var track = new List<(long Tick, int Order, byte[] Bytes)> { (0, 0, Meta(0x03, Encoding.ASCII.GetBytes(trackName))) };
            var spans = new List<(long On, long Off, int Key, int Vel)>();
            foreach (var n in vocals.Notes)
            {
                spans.Add((n.On, Math.Max(n.On + 1, n.Off), Math.Clamp(n.Pitch, MidiChart.VocalLowestPitch, MidiChart.VocalHighestPitch), 100));
                if (n.Lyric.Length > 0)
                {
                    track.Add((n.On, 1, Meta(0x05, Encoding.UTF8.GetBytes(n.Lyric))));
                }
            }

            // Lead and the first harmony mark phrases with 105; the other harmonies with 106 (their own lengths).
            var phraseKey = key is "harm2" or "harm3" ? MidiChart.VocalAltPhraseNote : MidiChart.VocalPhraseNote;
            spans.AddRange(vocals.Phrases.Select(p => (p.On, p.Off, phraseKey, 100)));
            spans.AddRange(vocals.StarPower.Select(p => (p.On, p.Off, MidiChart.StarPowerNote, 100)));
            spans.AddRange(vocals.Percussion.Select(t => (t, t + plain, MidiChart.VocalPercussionNote, 100)));
            spans.AddRange(vocals.HiddenPercussion.Select(t => (t, t + plain, MidiChart.VocalHiddenPercussionNote, 100)));
            AddSpans(track, spans);
            tracks.Add(track);
        }

        var file = new List<byte> { (byte)'M', (byte)'T', (byte)'h', (byte)'d', 0, 0, 0, 6, 0, 1, (byte)(tracks.Count >> 8), (byte)tracks.Count, (byte)(res >> 8), (byte)(res & 0xFF) };
        foreach (var events in tracks)
        {
            var body = new List<byte>();
            long last = 0;
            foreach (var (tick, _, bytes) in events.OrderBy(e => e.Tick).ThenBy(e => e.Order))
            {
                body.AddRange(Vlq(tick - last));
                body.AddRange(bytes);
                last = tick;
            }

            body.AddRange(new byte[] { 0, 0xFF, 0x2F, 0 });
            file.AddRange("MTrk"u8.ToArray());
            file.AddRange(new[] { (byte)(body.Count >> 24), (byte)(body.Count >> 16), (byte)(body.Count >> 8), (byte)body.Count });
            file.AddRange(body);
        }

        return file.ToArray();
    }

    /// <summary>Note on / off events for spans. A key can't overlap itself: each note is cut at the next one on its key.</summary>
    private static void AddSpans(List<(long Tick, int Order, byte[] Bytes)> track, List<(long On, long Off, int Key, int Vel)> spans)
    {
        foreach (var group in spans.GroupBy(s => s.Key))
        {
            var list = group.OrderBy(s => s.On).ToList();
            for (var i = 0; i < list.Count; i++)
            {
                if (i > 0 && list[i].On == list[i - 1].On)
                {
                    continue;
                }

                var off = list[i].Off;
                var next = list.Skip(i + 1).FirstOrDefault(s => s.On > list[i].On);
                if (next != default)
                {
                    off = Math.Min(off, next.On);
                }

                off = Math.Max(off, list[i].On + 1);
                track.Add((list[i].On, 3, new byte[] { 0x90, (byte)group.Key, (byte)list[i].Vel }));
                track.Add((off, 0, new byte[] { 0x80, (byte)group.Key, 0 }));
            }
        }
    }

    /// <summary>A "PS" modifier phrase: on at <paramref name="on"/> (before the notes there), off at <paramref name="off"/>.</summary>
    private static void AddSysEx(List<(long Tick, int Order, byte[] Bytes)> track, long on, long off, byte difficulty, byte modifier)
    {
        track.Add((on, 2, new byte[] { 0xF0, 0x08, 0x50, 0x53, 0x00, 0x00, difficulty, modifier, 0x01, 0xF7 }));
        track.Add((off, 1, new byte[] { 0xF0, 0x08, 0x50, 0x53, 0x00, 0x00, difficulty, modifier, 0x00, 0xF7 }));
    }

    private static byte[] Meta(byte type, byte[] data) => new byte[] { 0xFF, type }.Concat(Vlq(data.Length)).Concat(data).ToArray();

    private static byte[] Vlq(long v)
    {
        var bytes = new List<byte> { (byte)(v & 0x7F) };
        while ((v >>= 7) > 0)
        {
            bytes.Insert(0, (byte)((v & 0x7F) | 0x80));
        }

        return bytes.ToArray();
    }
}
