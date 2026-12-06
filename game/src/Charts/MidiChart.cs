using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Riffover.Charts;

/// <summary>
/// Reads a community notes.mid (GuitarGame_ChartFormats, "mid-format") into a <see cref="Chart"/>.
/// Each instrument has its own named track; the same note numbers mean different things in each:
///
/// - Guitar-style parts: <c>PART GUITAR</c> (or the older <c>T1 GEMS</c>; <c>PART GUITAR COOP</c>
///   when there's neither), <c>PART BASS</c>, <c>PART RHYTHM</c>, <c>PART KEYS</c>. Per difficulty
///   (base 60 Easy, 72 Medium, 84 Hard, 96 Expert): base+0..4 green to orange, base+5 force HOPO,
///   base+6 force strum, base-1 an open note when the track has an <c>[ENHANCED_OPENS]</c> text
///   event. For every difficulty: 104 tap, 116 star power, 103 solo (star power instead when the
///   file has no 116, or song.ini's multiplier_note / star_power_note says 103), 126 tremolo and
///   127 trill lanes (Expert, and Hard too at velocity 41-50), 120-124 big rock ending. The
///   "PS" SysEx modifier phrases (<c>F0 08 50 53 00 00 dd mm vv F7</c>; modifier 1 open, 4 tap; difficulty
///   0-3 or FF for all) mark open notes and taps too. Forcing is absolute (unlike notes.chart's
///   flip); taps win over it.
/// - <c>PART DRUMS</c> (or <c>PART DRUM</c>): base+0 kick, +1..+4 pads, +5 the 5-lane green; 95
///   the 2x kick (Expert+); 110-112 yellow, blue, green tom markers (on a pro kit a pad is a cymbal
///   unless marked); 109 flam; 116 star power and 103 solos as above; 120-124 fills (big rock
///   ending after a <c>[coda]</c> on EVENTS); 126 / 127 roll and swell lanes (Expert, and Hard at
///   velocity 41-50); velocity 127 accents and 1 ghosts when the file has
///   <c>[ENABLE_CHART_DYNAMICS]</c>; <c>[mix d drumsNd]</c> text events for disco flip. The kit is
///   song.ini's pro_drums / five_lane_drums, else pro when there are tom markers, five-lane when
///   the fifth pad is used, else four-lane.
/// - <c>EVENTS</c>: <c>[section …]</c> / <c>[prc_…]</c> text events become sections; <c>[coda]</c> starts the ending.
/// - Tempo (FF 51) and time signature (FF 58) meta events, on any track.
///
/// - Sung parts: <c>PART VOCALS</c> (lead) and <c>HARM1</c>-<c>HARM3</c> (harmonies): notes 36-84
///   (pitch) with the lyric on each note's start tick, 105 / 106 phrases, 116 star power, 96 / 97
///   percussion (shown / sound only). Vocals are sung alongside the band: a chart needs an
///   instrument part as well, and one with only vocals is refused.
///
/// Other tracks (venue, beat, pro guitar, the 6-fret tracks, vocal range and lyric shifts…)
/// aren't read: songs folders are read in place and never rewritten, so they stay in the file.
///
/// A file with no PART tracks at all (older single-track packs, like the free catalog's) is read
/// whole, as guitar. HOPOs are settled with the notes.mid rules (threshold a third of a beat plus
/// a tick, or song.ini's hopo_frequency / eighthnote_hopo) and sustains shorter than a third of a
/// beat (or song.ini's sustain_cutoff_threshold) are plain notes. Conversion goes through
/// <see cref="TickChart.Build"/>, shared with the notes.chart reader (<see cref="Import.DotChart"/>).
/// </summary>
public static class MidiChart
{
    private static readonly (Difficulty Difficulty, int Base)[] Bases =
    {
        (Difficulty.Easy, 60), (Difficulty.Medium, 72), (Difficulty.Hard, 84), (Difficulty.Expert, 96),
    };

    /// <summary>Guitar-style tracks per instrument, first one found wins.</summary>
    private static readonly (Instrument Instrument, string[] Names)[] GuitarTracks =
    {
        (Instrument.Guitar, new[] { "PART GUITAR", "T1 GEMS", "PART GUITAR COOP" }),
        (Instrument.Bass, new[] { "PART BASS" }),
        (Instrument.Rhythm, new[] { "PART RHYTHM" }),
        (Instrument.Keys, new[] { "PART KEYS" }),
    };

    private static readonly string[] DrumTracks = { "PART DRUMS", "PART DRUM" };

    /// <summary>Sung tracks per <see cref="Chart.Vocals"/> key, first one found wins.</summary>
    private static readonly (string Key, string[] Names)[] VocalTracks =
    {
        (Chart.LeadVocals, new[] { "PART VOCALS" }),
        ("harm1", new[] { "HARM1", "PART HARM1" }),
        ("harm2", new[] { "HARM2", "PART HARM2" }),
        ("harm3", new[] { "HARM3", "PART HARM3" }),
    };

    public const int VocalLowestPitch = 36;
    public const int VocalHighestPitch = 84;
    public const int VocalPercussionNote = 96;
    public const int VocalHiddenPercussionNote = 97;
    public const int VocalPhraseNote = 105;
    public const int VocalAltPhraseNote = 106;

    public const int TapNote = 104;
    public const int StarPowerNote = 116;
    public const int SoloNote = 103;
    public const int DoubleKickNote = 95;
    public const int FlamNote = 109;
    public const int TomYellowNote = 110;
    public const int FillFirstNote = 120;
    public const int FillLastNote = 124;
    public const int SingleLaneNote = 126;
    public const int DoubleLaneNote = 127;
    public const string DynamicsEvent = "ENABLE_CHART_DYNAMICS";
    public const string CodaEvent = "coda";

    /// <summary>Kept for callers that used it; see <see cref="TickChart.MidiSustainCutoffBeats"/>.</summary>
    public const double SustainCutoffBeats = TickChart.MidiSustainCutoffBeats;

    private sealed class Track
    {
        public string Name = "";
        public readonly List<(long On, long Off, int Key, int Vel)> Notes = new();
        public readonly List<(long Tick, string Text)> Texts = new();
        public readonly List<(long Tick, byte[] Data)> SysEx = new();
    }

    public static Chart Read(byte[] b, string title, string artist, double durationSec, Import.SongIni? ini = null) =>
        ReadTicks(b, ini).Build(title, artist, durationSec);

    /// <summary>The file in ticks, HOPOs settled.</summary>
    public static TickChart ReadTicks(byte[] b, Import.SongIni? ini = null)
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

        var chart = new TickChart { Resolution = division };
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
                var open = new Dictionary<int, (long Tick, int Vel)>();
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
                        if (l < 0 || i + l > b.Length)
                        {
                            throw new IndexOutOfRangeException();
                        }

                        if (type == 0x51 && l == 3)
                        {
                            chart.Tempos.Add(new TempoChange(tick, (b[i] << 16) | (b[i + 1] << 8) | b[i + 2]));
                        }
                        else if (type == 0x58 && l >= 2 && b[i] > 0 && b[i + 1] <= 6)
                        {
                            chart.TimeSignatures.Add(new TickTimeSignature(tick, b[i], 1 << b[i + 1]));
                        }
                        else if (type == 0x03 && track.Name.Length == 0)
                        {
                            track.Name = Encoding.Latin1.GetString(b, i, l).Trim();
                        }
                        else if (type is >= 0x01 and <= 0x0F)
                        {
                            track.Texts.Add((tick, Encoding.UTF8.GetString(b, i, l).Trim()));
                        }

                        i += l;
                        continue;
                    }

                    if (st is 0xF0 or 0xF7)
                    {
                        i++;
                        var l = (int)Vlq(b, ref i);
                        if (l < 0 || i + l > b.Length)
                        {
                            throw new IndexOutOfRangeException();
                        }

                        track.SysEx.Add((tick, b[i..(i + l)]));
                        i += l;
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
                        if (open.Remove(key, out var still))
                        {
                            track.Notes.Add((still.Tick, tick, key, still.Vel)); // a note-on with no note-off before it ends the earlier one
                        }

                        open[key] = (tick, vel);
                    }
                    else if (hi is 0x80 or 0x90 && open.Remove(key, out var on))
                    {
                        track.Notes.Add((on.Tick, tick, key, on.Vel));
                    }
                }

                i = end;
            }
        }
        catch (IndexOutOfRangeException)
        {
            throw new InvalidDataException("MIDI file is truncated");
        }

        static bool Named(Track t, string name) => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        var hasParts = tracks.Any(t => t.Name.StartsWith("PART ", StringComparison.OrdinalIgnoreCase) || Named(t, "T1 GEMS"));

        // Star power: note 116, or 103 when the file has no 116 (older files) or song.ini says so.
        var spSetting = ini?.Number("multiplier_note") ?? ini?.Number("star_power_note");
        var soloIsStarPower = spSetting switch
        {
            103 => true,
            116 => false,
            _ => !tracks.Any(t => t.Notes.Any(n => n.Key == StarPowerNote)),
        };

        // [coda] on EVENTS: fills (drums) after it are the big rock ending.
        var coda = tracks.Where(t => Named(t, "EVENTS")).SelectMany(t => t.Texts)
            .Where(t => t.Text.Trim('[', ']', ' ').Equals(CodaEvent, StringComparison.OrdinalIgnoreCase))
            .Select(t => (long?)t.Tick).Min();
        var dynamics = tracks.SelectMany(t => t.Texts).Any(t => t.Text.Trim('[', ']', ' ').Equals(DynamicsEvent, StringComparison.OrdinalIgnoreCase));

        var threshold = HopoRules.Threshold(division, midi: true, ini);
        chart.SustainCutoff = ini?.Number("sustain_cutoff_threshold") is > 0 and var cut ? (long)cut : (long)(division * TickChart.MidiSustainCutoffBeats);
        if (!hasParts)
        {
            var whole = new Track();
            foreach (var t in tracks)
            {
                whole.Notes.AddRange(t.Notes);
            }

            if (GuitarPart(whole, threshold, soloIsStarPower) is { } part)
            {
                chart.Parts[Instrument.Guitar] = part;
            }
        }
        else
        {
            foreach (var (instrument, names) in GuitarTracks)
            {
                foreach (var name in names)
                {
                    if (tracks.FirstOrDefault(t => Named(t, name)) is { } track && GuitarPart(track, threshold, soloIsStarPower) is { } part)
                    {
                        chart.Parts[instrument] = part;
                        break;
                    }
                }
            }

            foreach (var name in DrumTracks)
            {
                if (tracks.FirstOrDefault(t => Named(t, name)) is { } track && DrumPart(track, soloIsStarPower, ini, coda, dynamics, out var kit) is { } part)
                {
                    chart.Parts[Instrument.Drums] = part;
                    chart.Drums = kit;
                    break;
                }
            }

            foreach (var (key, names) in VocalTracks)
            {
                if (names.Select(n => tracks.FirstOrDefault(t => Named(t, n))).OfType<Track>().FirstOrDefault() is { } track && VocalPart(track) is { } vocals)
                {
                    chart.Vocals[key] = vocals;
                }
            }
        }

        foreach (var track in tracks.Where(t => Named(t, "EVENTS")))
        {
            foreach (var (tick, text) in track.Texts)
            {
                if (Import.ChartEvents.SectionName(text) is { } name)
                {
                    chart.Sections.Add(new TickSection(tick, name));
                }
            }
        }

        if (chart.Parts.Count == 0)
        {
            throw new InvalidDataException(hasParts ? "the MIDI file has no instrument part Riffover can play (vocals alone aren't a song yet)" : "the MIDI file has no guitar notes");
        }

        return chart;
    }

    /// <summary>Notes in [on, off) of a marker; a zero-length marker covers its own tick.</summary>
    private static bool In(long tick, long on, long off) => tick >= on && tick < Math.Max(off, on + 1);

    private static TickPart? GuitarPart(Track track, long threshold, bool soloIsStarPower)
    {
        var enhancedOpens = track.Texts.Any(t => t.Text.Trim('[', ']', ' ').Equals("ENHANCED_OPENS", StringComparison.OrdinalIgnoreCase));
        var taps = track.Notes.Where(n => n.Key == TapNote).ToList();
        var sysex = SysExPhrases(track);
        var part = new TickPart();
        foreach (var (difficulty, baseKey) in Bases)
        {
            var notes = new List<TickNote>();
            foreach (var (on, off, key, _) in track.Notes)
            {
                if (key >= baseKey && key < baseKey + 5)
                {
                    notes.Add(new TickNote(on, off, key - baseKey));
                }
                else if (enhancedOpens && key == baseKey - 1)
                {
                    notes.Add(new TickNote(on, off, 0, TickFlags.Open));
                }
            }

            if (notes.Count == 0)
            {
                continue;
            }

            var forceHopo = track.Notes.Where(n => n.Key == baseKey + 5).ToList();
            var forceStrum = track.Notes.Where(n => n.Key == baseKey + 6).ToList();
            var d = (int)difficulty;
            var opens = sysex.Where(p => p.Modifier == 1 && (p.Difficulty == d || p.Difficulty == 0xFF)).ToList();
            var sysTaps = sysex.Where(p => p.Modifier == 4 && (p.Difficulty == d || p.Difficulty == 0xFF)).ToList();
            notes = notes.Select(n =>
            {
                var f = n.Flags;
                if (opens.Any(p => In(n.On, p.On, p.Off)))
                {
                    f |= TickFlags.Open;
                    n = n with { Lane = 0 };
                }

                if (taps.Any(p => In(n.On, p.On, p.Off)) || sysTaps.Any(p => In(n.On, p.On, p.Off)))
                {
                    f |= TickFlags.Tap;
                }

                if (forceHopo.Any(p => In(n.On, p.On, p.Off)))
                {
                    f |= TickFlags.Hopo;
                }

                if (forceStrum.Any(p => In(n.On, p.On, p.Off)))
                {
                    f |= TickFlags.Strum;
                }

                return n with { Flags = f };
            }).ToList();
            part.Notes[difficulty] = HopoRules.Resolve(notes, threshold, midi: true);
        }

        if (part.Notes.Count == 0)
        {
            return null;
        }

        AddPhrases(track, part, soloIsStarPower);
        AddLanes(track, part);
        // Guitar-style parts: 120-124 are always the big rock ending.
        part.BigRockEndings.AddRange(FillPhrases(track));
        return part;
    }

    private static TickPart? DrumPart(Track track, bool soloIsStarPower, Import.SongIni? ini, long? coda, bool dynamics, out TickDrumKit kit)
    {
        kit = DrumKitOf(ini, track.Notes.Any(n => n.Key is >= TomYellowNote and <= TomYellowNote + 2), Bases.Any(b => track.Notes.Any(n => n.Key == b.Base + 5)));
        var toms = Enumerable.Range(0, 3).Select(k => track.Notes.Where(n => n.Key == TomYellowNote + k).ToList()).ToArray();
        var flams = track.Notes.Where(n => n.Key == FlamNote).ToList();
        var part = new TickPart();
        foreach (var (difficulty, baseKey) in Bases)
        {
            var notes = new List<TickNote>();
            foreach (var (on, off, key, vel) in track.Notes)
            {
                if (key < baseKey || key >= baseKey + 6)
                {
                    continue;
                }

                var lane = key - baseKey;
                var f = TickFlags.None;
                if (kit == TickDrumKit.Pro && lane is >= 2 and <= 4 && !toms[lane - 2].Any(p => In(on, p.On, p.Off)))
                {
                    f |= TickFlags.Cymbal;
                }

                if (dynamics && lane > 0)
                {
                    f |= vel == 127 ? TickFlags.Accent : vel == 1 ? TickFlags.Ghost : TickFlags.None;
                }

                if (lane > 0 && flams.Any(p => In(on, p.On, p.Off)))
                {
                    f |= TickFlags.Flam;
                }

                notes.Add(new TickNote(on, off, lane, f));
            }

            if (notes.Count > 0)
            {
                part.Notes[difficulty] = notes;
            }
        }

        if (part.Notes.Count == 0)
        {
            return null;
        }

        // Expert+: Expert with the 2x kicks.
        var doubles = track.Notes.Where(n => n.Key == DoubleKickNote).Select(n => new TickNote(n.On, n.Off, 0, TickFlags.DoubleKick)).ToList();
        if (doubles.Count > 0)
        {
            var expert = part.Notes.GetValueOrDefault(Difficulty.Expert) ?? new List<TickNote>();
            var kicks = expert.Where(n => n.Lane == 0).Select(n => n.On).ToHashSet();
            part.Notes[Difficulty.ExpertPlus] = expert.Concat(doubles.Where(n => !kicks.Contains(n.On))).OrderBy(n => n.On).ThenBy(n => n.Lane).ToList();
        }

        AddPhrases(track, part, soloIsStarPower);
        AddLanes(track, part);
        foreach (var p in FillPhrases(track))
        {
            if (coda is { } c && p.On >= c)
            {
                part.BigRockEndings.Add(p);
            }
            else
            {
                foreach (var d in part.Notes.Keys)
                {
                    (part.Fills.TryGetValue(d, out var l) ? l : part.Fills[d] = new List<TickPhrase>()).Add(p);
                }
            }
        }

        foreach (var (d, flips) in DiscoFlips(track))
        {
            part.DiscoFlips[d] = flips;
        }

        part.SharePhrases(Difficulty.Expert, Difficulty.ExpertPlus);
        return part;
    }

    /// <summary>
    /// A sung track: notes 36-84 with the lyric on each note's start tick (a text or lyric event;
    /// <c>[…]</c> events aren't lyrics), phrases from 105 and 106, star power 116, and percussion
    /// 96 (shown) and 97 (sound only). Null when it has no sung notes.
    /// </summary>
    private static TickVocals? VocalPart(Track track)
    {
        var lyrics = track.Texts.Where(t => t.Text.Length > 0 && !t.Text.StartsWith('['))
            .GroupBy(t => t.Tick).ToDictionary(g => g.Key, g => g.First().Text);
        var vocals = new TickVocals();
        foreach (var (on, off, key, _) in track.Notes.OrderBy(n => n.On))
        {
            if (key is >= VocalLowestPitch and <= VocalHighestPitch)
            {
                vocals.Notes.Add(new TickVocalNote(on, Math.Max(on, off), key, lyrics.GetValueOrDefault(on, "")));
            }
            else if (key is VocalPhraseNote or VocalAltPhraseNote)
            {
                vocals.Phrases.Add(new TickPhrase(on, Math.Max(off, on + 1)));
            }
            else if (key == StarPowerNote)
            {
                vocals.StarPower.Add(new TickPhrase(on, Math.Max(off, on + 1)));
            }
            else if (key == VocalPercussionNote)
            {
                vocals.Percussion.Add(on);
            }
            else if (key == VocalHiddenPercussionNote)
            {
                vocals.HiddenPercussion.Add(on);
            }
        }

        if (vocals.Notes.Count == 0)
        {
            return null;
        }

        // 105 and 106 often mark the same phrases (one per singer in older files): keep each once.
        var phrases = vocals.Phrases.Distinct().OrderBy(p => p.On).ToList();
        vocals.Phrases.Clear();
        vocals.Phrases.AddRange(phrases);
        return vocals;
    }

    /// <summary>The drum kit: song.ini's pro_drums / five_lane_drums when one is true, else pro with tom markers, five-lane with the fifth pad, else four-lane.</summary>
    public static TickDrumKit DrumKitOf(Import.SongIni? ini, bool proMarkers, bool fifthPad)
    {
        if (ini != null && HopoRules.IsTrue(ini.Raw("pro_drums")))
        {
            return TickDrumKit.Pro;
        }

        if (ini != null && HopoRules.IsTrue(ini.Raw("five_lane_drums")))
        {
            return TickDrumKit.FiveLane;
        }

        return proMarkers ? TickDrumKit.Pro : fifthPad ? TickDrumKit.FiveLane : TickDrumKit.FourLane;
    }

    /// <summary>Lane markers: 126 single, 127 double. Expert only, and Hard too when the marker's velocity is 41-50.</summary>
    private static void AddLanes(Track track, TickPart part)
    {
        foreach (var (on, off, key, vel) in track.Notes.Where(n => n.Key is SingleLaneNote or DoubleLaneNote))
        {
            var lane = new TickLane(on, Math.Max(off, on + 1), key == SingleLaneNote ? LaneKind.Single : LaneKind.Double);
            foreach (var d in vel is >= 41 and <= 50 ? new[] { Difficulty.Expert, Difficulty.Hard } : new[] { Difficulty.Expert })
            {
                if (part.Notes.ContainsKey(d))
                {
                    (part.Lanes.TryGetValue(d, out var l) ? l : part.Lanes[d] = new List<TickLane>()).Add(lane);
                }
            }
        }

        part.SharePhrases(Difficulty.Expert, Difficulty.ExpertPlus);
    }

    /// <summary>Fill / big rock ending markers (120-124), one phrase per start tick.</summary>
    private static List<TickPhrase> FillPhrases(Track track) =>
        track.Notes.Where(n => n.Key is >= FillFirstNote and <= FillLastNote)
            .GroupBy(n => n.On).Select(g => new TickPhrase(g.Key, Math.Max(g.Max(n => n.Off), g.Key + 1))).OrderBy(p => p.On).ToList();

    /// <summary>Disco flips from <c>[mix d drumsNd]</c> text events, each running to the next mix event for its difficulty.</summary>
    private static Dictionary<Difficulty, List<TickPhrase>> DiscoFlips(Track track)
    {
        var result = new Dictionary<Difficulty, List<TickPhrase>>();
        var open = new Dictionary<Difficulty, long>();
        foreach (var (tick, text) in track.Texts.OrderBy(t => t.Tick))
        {
            if (Import.ChartEvents.Mix(text) is not var (d, flip))
            {
                continue;
            }

            if (open.Remove(d, out var on))
            {
                (result.TryGetValue(d, out var l) ? l : result[d] = new List<TickPhrase>()).Add(new TickPhrase(on, Math.Max(on + 1, tick)));
            }

            if (flip)
            {
                open[d] = tick;
            }
        }

        foreach (var (d, on) in open)
        {
            (result.TryGetValue(d, out var l) ? l : result[d] = new List<TickPhrase>()).Add(new TickPhrase(on, long.MaxValue / 4));
        }

        return result;
    }

    /// <summary>Star power and solos: one set for the whole track, copied to each difficulty.</summary>
    private static void AddPhrases(Track track, TickPart part, bool soloIsStarPower)
    {
        var sp = track.Notes.Where(n => n.Key == (soloIsStarPower ? SoloNote : StarPowerNote)).Select(n => new TickPhrase(n.On, Math.Max(n.Off, n.On + 1))).ToList();

        var solos = soloIsStarPower ? new List<TickPhrase>() : track.Notes.Where(n => n.Key == SoloNote).Select(n => new TickPhrase(n.On, Math.Max(n.Off, n.On + 1))).ToList();
        if (sp.Count > 0)
        {
            part.StarPower = part.Notes.Keys.ToDictionary(d => d, _ => sp.ToList());
        }

        foreach (var d in part.Notes.Keys)
        {
            part.Solos[d] = solos.ToList();
        }
    }

    /// <summary>The "PS" SysEx modifier phrases in a track: (difficulty, modifier, start, end), each start paired with the next end.</summary>
    private static List<(int Difficulty, int Modifier, long On, long Off)> SysExPhrases(Track track)
    {
        var result = new List<(int, int, long, long)>();
        var open = new Dictionary<(int, int), long>();
        foreach (var (tick, data) in track.SysEx)
        {
            // 'P' 'S' 0 type difficulty modifier value [F7]
            if (data.Length < 7 || data[0] != 0x50 || data[1] != 0x53 || data[2] != 0 || data[3] != 0)
            {
                continue;
            }

            var key = (data[4], data[5]);
            if (data[6] != 0)
            {
                open.TryAdd(key, tick);
            }
            else if (open.Remove(key, out var on))
            {
                result.Add((data[4], data[5], on, tick));
            }
        }

        foreach (var ((d, m), on) in open)
        {
            result.Add((d, m, on, long.MaxValue / 4));
        }

        return result;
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
