using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Riffover.Charts.Import;

/// <summary>
/// The community notes.chart text format (GuitarGame_ChartFormats, "chart-format"):
/// <c>[Section]</c> headers, each followed by a <c>{ … }</c> block of <c>tick = TYPE values</c> lines.
///
/// - <c>[Song]</c>: <c>Key = value</c> metadata. <c>Resolution</c> is ticks per quarter note
///   (192 when missing); <c>Offset</c> is in seconds (a higher value starts the audio sooner, so
///   notes land later in the recording). Name, Artist, Album and Charter are used when there's
///   no song.ini.
/// - <c>[SyncTrack]</c>: <c>B 120000</c> tempo in thousandths of a BPM, <c>TS 3 2</c> time
///   signatures (numerator, then the denominator as a power of two, 2 = quarter notes when
///   left out). <c>A</c> anchors are editor-only and skipped.
/// - <c>[Events]</c>: <c>E "section Verse 1"</c> (or <c>section_…</c>, <c>prc_…</c>) practice sections.
/// - Instrument tracks <c>[ExpertSingle]</c> … <c>[EasySingle]</c> (lead guitar; co-op
///   <c>DoubleGuitar</c> when there's no lead), <c>DoubleBass</c> (or the old <c>SingleBass</c>),
///   <c>DoubleRhythm</c>, <c>Keyboard</c>, <c>Drums</c>:
///   - <c>N lane length</c>: guitar lanes 0-4 green to orange, 7 open; 5 flips the natural
///     HOPO / strum state of every note on its tick, 6 makes them taps (and wins over 5). Drum
///     lanes 0 kick, 1-4 pads, 5 the 5-lane green, 32 the 2x kick (Expert+); 34-38 accents and
///     40-44 ghosts on lanes 1-5; 66-68 yellow, blue, green cymbals (pads are toms unless marked).
///   - <c>S 2 length</c>: star power, which becomes a Surge phrase. <c>S 64</c>: a drum fill
///     (its end tick included), or the big rock ending after a <c>coda</c> event. <c>S 65</c> /
///     <c>S 66</c>: single and double lane markers (drum rolls and swells, guitar tremolos and trills).
///   - <c>E solo</c> / <c>E soloend</c>: a solo; notes on the soloend tick are in it.
///     <c>E mix_d_drumsNd</c> (or <c>[mix d drumsNd]</c>): a disco flip until the next mix event.
///   The drum kit is song.ini's pro_drums / five_lane_drums, else pro when there are cymbal
///   markers, five-lane when the fifth pad or a sustain is used, else four-lane.
///   6-fret (GHL) tracks aren't read: Riffover has no six-lane guitar. The file stays as it is
///   in the songs folder.
///
/// <see cref="ToTicks"/> settles HOPOs with the notes.chart rules (threshold 65/192 of a beat,
/// or song.ini's hopo_frequency / eighthnote_hopo) and <see cref="TickChart.Build"/> converts, so
/// a .chart and the equivalent .mid give the same chart.
/// </summary>
public sealed class DotChart
{
    private static readonly string[] DifficultyNames = { "Easy", "Medium", "Hard", "Expert" };

    /// <summary>Track names per instrument, first one found wins.</summary>
    private static readonly (Instrument Instrument, string[] Names)[] TrackNames =
    {
        (Instrument.Guitar, new[] { "Single", "DoubleGuitar" }),
        (Instrument.Bass, new[] { "DoubleBass", "SingleBass" }),
        (Instrument.Rhythm, new[] { "DoubleRhythm" }),
        (Instrument.Keys, new[] { "Keyboard" }),
        (Instrument.Drums, new[] { "Drums" }),
    };

    /// <summary>The [Song] section's keys (quotes removed; lookups ignore case).</summary>
    public SongIni Song { get; private init; } = new();

    public int Resolution => Ticks.Resolution;

    /// <summary>The [Song] Offset, in seconds.</summary>
    public double OffsetSec => Song.Number("Offset") ?? 0;

    public List<TempoChange> Tempos => Ticks.Tempos;

    /// <summary>Everything read, HOPOs not yet settled (N 5 is still <see cref="TickFlags.Flip"/>).</summary>
    public TickChart Ticks { get; } = new();

    /// <summary>The tick of the <c>coda</c> event on [Events], if any: drum fills from there on are the big rock ending.</summary>
    public long? Coda { get; private set; }

    /// <summary>What the drum notes say about the kit: cymbal markers (pro), the fifth pad or a sustain (five-lane).</summary>
    private bool _cymbalMarkers;
    private bool _fifthPad;

    public static DotChart Parse(byte[] bytes) => Parse(SongIni.Decode(bytes));

    public static DotChart Parse(string text)
    {
        var sections = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        List<string>? current = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim().Trim('﻿', '\0');
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            if (line[0] == '[' && line.EndsWith(']'))
            {
                var name = line[1..^1].Trim();
                // A repeated section adds to the first (some tools write them twice).
                if (!sections.TryGetValue(name, out current))
                {
                    current = new List<string>();
                    sections[name] = current;
                }

                continue;
            }

            if (line is "{" or "}")
            {
                continue;
            }

            current?.Add(line);
        }

        if (!sections.ContainsKey("Song") && !sections.ContainsKey("SyncTrack"))
        {
            throw new InvalidDataException("not a .chart file (no [Song] or [SyncTrack] section)");
        }

        var song = SongIni.FromPairs((sections.GetValueOrDefault("Song") ?? new List<string>())
            .Select(l => l.Split('=', 2))
            .Where(p => p.Length == 2)
            .Select(p => new KeyValuePair<string, string>(p[0].Trim(), Unquote(p[1].Trim()))));
        var chart = new DotChart { Song = song };
        var ticks = chart.Ticks;
        ticks.Resolution = song.Number("Resolution") is > 0 and < 1_000_000 and var r ? (int)r : 192;

        foreach (var line in sections.GetValueOrDefault("SyncTrack") ?? new List<string>())
        {
            switch (Event(line))
            {
                case (var tick, "B", var values, _) when values.Length >= 1 && Num(values[0]) is > 0 and var milliBpm:
                    ticks.Tempos.Add(new TempoChange(tick, (int)Math.Round(60e9 / milliBpm)));
                    break;
                case (var tick, "TS", var values, _) when values.Length >= 1 && Num(values[0]) is >= 1 and <= 64 and var num:
                    var exponent = values.Length >= 2 && Num(values[1]) is >= 0 and <= 6 and var e ? (int)e : 2;
                    ticks.TimeSignatures.Add(new TickTimeSignature(tick, (int)num, 1 << exponent));
                    break;
            }
        }

        long? coda = null;
        foreach (var line in sections.GetValueOrDefault("Events") ?? new List<string>())
        {
            if (Event(line) is (var tick, "E", _, var rest))
            {
                if (ChartEvents.SectionName(Unquote(rest)) is { } name)
                {
                    ticks.Sections.Add(new TickSection(tick, name));
                }
                else if (Unquote(rest).Trim('[', ']', ' ').Equals(MidiChart.CodaEvent, StringComparison.OrdinalIgnoreCase))
                {
                    coda = Math.Min(coda ?? tick, tick);
                }
            }
        }

        chart.Coda = coda;
        foreach (var (instrument, names) in TrackNames)
        {
            foreach (var name in names)
            {
                if (chart.ReadTrack(sections, name, instrument == Instrument.Drums, coda) is { } part)
                {
                    ticks.Parts[instrument] = part;
                    break;
                }
            }
        }

        return chart;
    }

    /// <summary>
    /// The chart in ticks with HOPOs settled and the sustain cutoff set: none by default (a
    /// notes.chart sustain is as long as written), or song.ini's sustain_cutoff_threshold.
    /// </summary>
    public TickChart ToTicks(SongIni? ini = null)
    {
        var resolved = new TickChart
        {
            Resolution = Ticks.Resolution,
            SustainCutoff = ini?.Number("sustain_cutoff_threshold") is > 0 and var cut ? (long)cut : 0,
        };
        resolved.Tempos.AddRange(Ticks.Tempos);
        resolved.TimeSignatures.AddRange(Ticks.TimeSignatures);
        resolved.Sections.AddRange(Ticks.Sections);
        resolved.Drums = MidiChart.DrumKitOf(ini, _cymbalMarkers, _fifthPad);
        var threshold = HopoRules.Threshold(Ticks.Resolution, midi: false, ini);
        foreach (var (instrument, part) in Ticks.Parts)
        {
            var copy = resolved.Part(instrument);
            var drums = instrument == Instrument.Drums;
            foreach (var (difficulty, notes) in part.Notes)
            {
                // A .chart pad is a tom unless marked; cymbal marks mean nothing on a four-lane kit.
                copy.Notes[difficulty] = drums
                    ? notes.Select(n => resolved.Drums == TickDrumKit.FourLane ? n with { Flags = n.Flags & ~TickFlags.Cymbal } : n).ToList()
                    : HopoRules.Resolve(notes, threshold, midi: false);
            }

            copy.StarPower = part.StarPower;
            foreach (var (d, solos) in part.Solos)
            {
                copy.Solos[d] = solos;
            }

            foreach (var (d, lanes) in part.Lanes)
            {
                copy.Lanes[d] = lanes;
            }

            foreach (var (d, fills) in part.Fills)
            {
                copy.Fills[d] = fills;
            }

            foreach (var (d, flips) in part.DiscoFlips)
            {
                copy.DiscoFlips[d] = flips;
            }

            copy.BigRockEndings.AddRange(part.BigRockEndings);
        }

        return resolved;
    }

    /// <summary>The playable chart, times in seconds from the chart's tick 0 (no offset applied).</summary>
    public Chart ToChart(string title, string artist, double durationSec, SongIni? ini = null)
    {
        if (Ticks.Parts.Count == 0)
        {
            throw new InvalidDataException("the .chart file has no notes Riffover can play");
        }

        return ToTicks(ini).Build(title, artist, durationSec);
    }

    private TickPart? ReadTrack(Dictionary<string, List<string>> sections, string instrument, bool drums, long? coda)
    {
        var part = new TickPart();
        var anyStarPower = false;
        var doubleKicks = new List<TickNote>();
        for (var d = 0; d < DifficultyNames.Length; d++)
        {
            if (!sections.TryGetValue(DifficultyNames[d] + instrument, out var lines))
            {
                continue;
            }

            var notes = new List<TickNote>();
            var modifiers = new Dictionary<long, TickFlags>();
            var padModifiers = new Dictionary<(long Tick, int Lane), TickFlags>();
            var starPower = new List<TickPhrase>();
            var solos = new List<TickPhrase>();
            var lanes = new List<TickLane>();
            var fills = new List<TickPhrase>();
            var flips = new List<TickPhrase>();
            long? soloStart = null, flipStart = null;
            foreach (var line in lines)
            {
                switch (Event(line))
                {
                    case (var tick, "N", var values, _) when values.Length >= 1 && int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var lane):
                        var length = values.Length >= 2 && long.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) && l > 0 ? l : 0;
                        if (drums && lane is >= 0 and <= 5)
                        {
                            notes.Add(new TickNote(tick, tick + length, lane));
                            _fifthPad |= lane == 5 || length > 0;
                        }
                        else if (drums && lane == 32)
                        {
                            if (d == 3)
                            {
                                doubleKicks.Add(new TickNote(tick, tick, 0, TickFlags.DoubleKick));
                            }
                        }
                        else if (drums && lane is >= 34 and <= 38 or >= 40 and <= 44 or >= 66 and <= 68)
                        {
                            var (pad, flag) = lane switch
                            {
                                <= 38 => (lane - 33, TickFlags.Accent),
                                <= 44 => (lane - 39, TickFlags.Ghost),
                                _ => (lane - 64, TickFlags.Cymbal),
                            };
                            _cymbalMarkers |= flag == TickFlags.Cymbal;
                            padModifiers[(tick, pad)] = padModifiers.GetValueOrDefault((tick, pad)) | flag;
                        }
                        else if (drums)
                        {
                            break;
                        }
                        else if (lane is >= 0 and <= 4)
                        {
                            notes.Add(new TickNote(tick, tick + length, lane));
                        }
                        else if (!drums && lane == 7)
                        {
                            notes.Add(new TickNote(tick, tick + length, 0, TickFlags.Open));
                        }
                        else if (!drums && lane is 5 or 6)
                        {
                            modifiers[tick] = modifiers.GetValueOrDefault(tick) | (lane == 5 ? TickFlags.Flip : TickFlags.Tap);
                        }

                        break;
                    case (var tick, "S", var values, _) when values.Length >= 2 && long.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var len):
                        // A phrase covers notes up to (not on) its end tick; a zero-length one covers its own tick.
                        switch (values[0])
                        {
                            case "2":
                                starPower.Add(new TickPhrase(tick, tick + Math.Max(1, len)));
                                break;
                            case "64":
                                // Fills include their end tick.
                                if (coda is { } c && tick >= c)
                                {
                                    part.BigRockEndings.Add(new TickPhrase(tick, tick + Math.Max(0, len) + 1));
                                }
                                else
                                {
                                    fills.Add(new TickPhrase(tick, tick + Math.Max(0, len) + 1));
                                }

                                break;
                            case "65" or "66":
                                lanes.Add(new TickLane(tick, tick + Math.Max(1, len), values[0] == "65" ? LaneKind.Single : LaneKind.Double));
                                break;
                        }

                        break;
                    case (var tick, "E", _, var text):
                        var word = Unquote(text).Trim();
                        if (word.Equals("solo", StringComparison.OrdinalIgnoreCase))
                        {
                            soloStart ??= tick;
                        }
                        else if (word.Equals("soloend", StringComparison.OrdinalIgnoreCase) && soloStart is { } start)
                        {
                            solos.Add(new TickPhrase(start, tick + 1)); // notes on the soloend tick are in the solo
                            soloStart = null;
                        }
                        else if (drums && ChartEvents.Mix(word) is var (_, flip))
                        {
                            if (flipStart is { } from)
                            {
                                flips.Add(new TickPhrase(from, Math.Max(from + 1, tick)));
                            }

                            flipStart = flip ? tick : null;
                        }

                        break;
                }
            }

            if (modifiers.Count > 0)
            {
                notes = notes.Select(n => modifiers.TryGetValue(n.On, out var f) ? n with { Flags = n.Flags | f } : n).ToList();
            }

            if (padModifiers.Count > 0)
            {
                // Red is never a cymbal; accents and ghosts mean nothing on the kick.
                notes = notes.Select(n => n.Lane > 0 && padModifiers.TryGetValue((n.On, n.Lane), out var f)
                    ? n with { Flags = n.Flags | (n.Lane == 1 ? f & ~TickFlags.Cymbal : f) }
                    : n).ToList();
            }

            if (flipStart is { } flipFrom)
            {
                flips.Add(new TickPhrase(flipFrom, long.MaxValue / 4));
            }

            if (notes.Count == 0)
            {
                continue;
            }

            if (soloStart is { } open)
            {
                solos.Add(new TickPhrase(open, notes.Max(n => Math.Max(n.On, n.Off)) + 1)); // a solo that never ends runs to the last note
            }

            var difficulty = (Difficulty)d;
            part.Notes[difficulty] = notes;
            part.Solos[difficulty] = solos;
            if (lanes.Count > 0)
            {
                part.Lanes[difficulty] = lanes;
            }

            if (fills.Count > 0)
            {
                part.Fills[difficulty] = fills;
            }

            if (flips.Count > 0)
            {
                part.DiscoFlips[difficulty] = flips;
            }

            (part.StarPower ??= new())[difficulty] = starPower;
            anyStarPower |= starPower.Count > 0;
        }

        if (part.Notes.Count == 0)
        {
            return null;
        }

        if (!anyStarPower)
        {
            part.StarPower = null; // none marked: Riffover makes its own
        }

        // Expert+: Expert with the 2x kicks.
        if (doubleKicks.Count > 0 && part.Notes.TryGetValue(Difficulty.Expert, out var expert))
        {
            var kicks = expert.Where(n => n.Lane == 0).Select(n => n.On).ToHashSet();
            part.Notes[Difficulty.ExpertPlus] = expert.Concat(doubleKicks.Where(n => !kicks.Contains(n.On)).DistinctBy(n => n.On))
                .OrderBy(n => n.On).ThenBy(n => n.Lane).ToList();
            part.SharePhrases(Difficulty.Expert, Difficulty.ExpertPlus);
        }

        // Big rock endings are read once per difficulty: keep one set.
        var endings = part.BigRockEndings.Distinct().OrderBy(p => p.On).ToList();
        part.BigRockEndings.Clear();
        part.BigRockEndings.AddRange(endings);
        return part;
    }

    /// <summary>"768 = N 2 192" → (768, "N", ["2", "192"], "2 192"); null for anything else.</summary>
    private static (long Tick, string Type, string[] Values, string Text)? Event(string line)
    {
        var eq = line.IndexOf('=');
        if (eq <= 0 || !long.TryParse(line[..eq].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tick) || tick < 0)
        {
            return null;
        }

        var body = line[(eq + 1)..].Trim();
        var space = body.IndexOfAny(new[] { ' ', '\t' });
        var type = (space < 0 ? body : body[..space]).ToUpperInvariant();
        var rest = space < 0 ? "" : body[(space + 1)..].Trim();
        return type.Length == 0 ? null : (tick, type, rest.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries), rest);
    }

    private static double? Num(string s) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    private static string Unquote(string s) => s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;
}

/// <summary>Text events shared by notes.chart and notes.mid.</summary>
public static class ChartEvents
{
    /// <summary>
    /// A drum mix event — <c>[mix 3 drums0d]</c>, <c>mix_3_drums0d</c>, <c>mix 3 drums2dnoflip</c> —
    /// as (difficulty, whether it starts a disco flip), or null for any other text. Only the <c>d</c>
    /// flag flips notes; <c>dnoflip</c>, <c>easy</c> and <c>easynokick</c> are mixing hints.
    /// </summary>
    public static (Difficulty Difficulty, bool Flip)? Mix(string text)
    {
        var t = text.Trim().Trim('[', ']').Trim().Replace('_', ' ');
        var parts = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3 || !parts[0].Equals("mix", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var d) || d is < 0 or > 3
            || !parts[2].StartsWith("drums", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var flags = parts[2][5..].TrimStart('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return ((Difficulty)d, flags.Equals("d", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The section name in a practice-section event, or null: "[section Verse 1]",
    /// "section_verse_1" and "[prc_verse_1]" are all "Verse 1" (brackets optional).
    /// </summary>
    public static string? SectionName(string text)
    {
        var t = text.Trim();
        if (t.StartsWith('[') && t.EndsWith(']'))
        {
            t = t[1..^1].Trim();
        }

        string name;
        if (t.StartsWith("section ", StringComparison.OrdinalIgnoreCase))
        {
            name = t[8..].Trim();
        }
        else if (t.StartsWith("section_", StringComparison.OrdinalIgnoreCase) || t.StartsWith("prc_", StringComparison.OrdinalIgnoreCase))
        {
            name = t[(t.IndexOf('_') + 1)..].Replace('_', ' ').Trim();
            name = name.Length > 0 ? char.ToUpperInvariant(name[0]) + name[1..] : name;
        }
        else
        {
            return null;
        }

        name = SongIni.StripTags(name);
        return name.Length > 0 ? name : null;
    }
}
