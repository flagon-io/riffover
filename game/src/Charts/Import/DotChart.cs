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
///     lanes 0 kick, 1-4 pads, 5 the 5-lane green (played as blue); 32 (expert+ double kick) and
///     the accent, ghost and cymbal markers are skipped.
///   - <c>S 2 length</c>: star power, which becomes a Surge phrase. Other phrases are skipped.
///   - <c>E solo</c> / <c>E soloend</c>: a solo; notes on the soloend tick are in it.
///   6-fret (GHL) tracks are skipped: Riffover has no six-lane guitar.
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

        foreach (var line in sections.GetValueOrDefault("Events") ?? new List<string>())
        {
            if (Event(line) is (var tick, "E", _, var rest) && ChartEvents.SectionName(Unquote(rest)) is { } name)
            {
                ticks.Sections.Add(new TickSection(tick, name));
            }
        }

        foreach (var (instrument, names) in TrackNames)
        {
            foreach (var name in names)
            {
                if (ReadTrack(sections, name, instrument == Instrument.Drums) is { } part)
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
        var threshold = HopoRules.Threshold(Ticks.Resolution, midi: false, ini);
        foreach (var (instrument, part) in Ticks.Parts)
        {
            var copy = resolved.Part(instrument);
            foreach (var (difficulty, notes) in part.Notes)
            {
                copy.Notes[difficulty] = instrument == Instrument.Drums ? notes.ToList() : HopoRules.Resolve(notes, threshold, midi: false);
            }

            copy.StarPower = part.StarPower;
            foreach (var (d, solos) in part.Solos)
            {
                copy.Solos[d] = solos;
            }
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

    private static TickPart? ReadTrack(Dictionary<string, List<string>> sections, string instrument, bool drums)
    {
        var part = new TickPart();
        var anyStarPower = false;
        for (var d = 0; d < DifficultyNames.Length; d++)
        {
            if (!sections.TryGetValue(DifficultyNames[d] + instrument, out var lines))
            {
                continue;
            }

            var notes = new List<TickNote>();
            var modifiers = new Dictionary<long, TickFlags>();
            var starPower = new List<TickPhrase>();
            var solos = new List<TickPhrase>();
            long? soloStart = null;
            foreach (var line in lines)
            {
                switch (Event(line))
                {
                    case (var tick, "N", var values, _) when values.Length >= 1 && int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var lane):
                        var length = values.Length >= 2 && long.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) && l > 0 ? l : 0;
                        if (lane is >= 0 and <= 4 || (drums && lane == 5))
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
                    case (var tick, "S", var values, _) when values.Length >= 2 && values[0] == "2" && long.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var len):
                        // A phrase covers notes up to (not on) its end tick; a zero-length one covers its own tick.
                        starPower.Add(new TickPhrase(tick, tick + Math.Max(1, len)));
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

                        break;
                }
            }

            if (modifiers.Count > 0)
            {
                notes = notes.Select(n => modifiers.TryGetValue(n.On, out var f) ? n with { Flags = n.Flags | f } : n).ToList();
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
