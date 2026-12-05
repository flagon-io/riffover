using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Riffover.Charts.Import;

/// <summary>
/// The community notes.chart text format: <c>[Section]</c> headers, each followed by a
/// <c>{ … }</c> block of lines.
///
/// - <c>[Song]</c>: <c>Key = value</c> metadata. <c>Resolution</c> is ticks per quarter note
///   (192 when missing); <c>Offset</c> is in seconds (a higher value starts the audio sooner, so
///   notes land later in the recording). Name, Artist, Album and Charter are used when there's
///   no song.ini.
/// - <c>[SyncTrack]</c>: <c>tick = B 120000</c> tempo in thousandths of a BPM; <c>TS</c> time
///   signatures and <c>A</c> anchors are read past (bar lines are drawn every 4 beats).
/// - <c>[ExpertSingle]</c> … <c>[EasySingle]</c> (lead guitar; <c>DoubleGuitar</c>, co-op guitar,
///   when there's no lead) and <c>[ExpertDrums]</c> …: <c>tick = N lane length</c>. Guitar lanes
///   0-4 are green to orange; 5 (forced) and 6 (tap) are modifiers and 7 is an open note, all
///   dropped: Riffover works out HOPOs itself and has no open lane. Drum lanes 0 kick, 1-4 pads,
///   5 the 5-lane green (played as blue); 32 (expert+ double kick) and the accent, ghost and
///   cymbal markers are dropped. <c>S</c> (star power and other phrases) and <c>E</c> events
///   are ignored. Bass, rhythm, keys and 6-fret sections have no instrument in Riffover yet.
///
/// Conversion goes through <see cref="MidiChart.Build"/>, so a .chart and the equivalent .mid
/// give the same notes, sustain cutoff included.
/// </summary>
public sealed class DotChart
{
    private static readonly string[] DifficultyNames = { "Easy", "Medium", "Hard", "Expert" };

    /// <summary>The [Song] section's keys (quotes removed; lookups ignore case).</summary>
    public SongIni Song { get; private init; } = new();

    public int Resolution { get; private init; } = 192;

    /// <summary>The [Song] Offset, in seconds.</summary>
    public double OffsetSec => Song.Number("Offset") ?? 0;

    public List<TempoChange> Tempos { get; } = new();

    public Dictionary<Instrument, Dictionary<Difficulty, List<TickNote>>> Parts { get; } = new();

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
        var resolution = song.Number("Resolution") is > 0 and < 1_000_000 and var r ? (int)r : 192;
        var chart = new DotChart { Song = song, Resolution = resolution };

        foreach (var line in sections.GetValueOrDefault("SyncTrack") ?? new List<string>())
        {
            if (Event(line) is (var tick, "B", var values) && values.Length >= 1
                && double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var milliBpm) && milliBpm > 0)
            {
                chart.Tempos.Add(new TempoChange(tick, (int)Math.Round(60e9 / milliBpm)));
            }
        }

        var guitar = Track(sections, "Single");
        if (guitar.Count == 0)
        {
            guitar = Track(sections, "DoubleGuitar");
        }

        if (guitar.Count > 0)
        {
            chart.Parts[Instrument.Guitar] = guitar;
        }

        var drums = Track(sections, "Drums");
        if (drums.Count > 0)
        {
            chart.Parts[Instrument.Drums] = drums;
        }

        return chart;
    }

    /// <summary>The playable chart, times in seconds from the chart's tick 0 (no offset applied).</summary>
    public Chart ToChart(string title, string artist, double durationSec)
    {
        if (Parts.Count == 0)
        {
            throw new InvalidDataException("the .chart file has no guitar or drum notes");
        }

        return MidiChart.Build(Tempos, Resolution, Parts, title, artist, durationSec);
    }

    private static Dictionary<Difficulty, List<TickNote>> Track(Dictionary<string, List<string>> sections, string instrument)
    {
        var drums = instrument == "Drums";
        var result = new Dictionary<Difficulty, List<TickNote>>();
        for (var d = 0; d < DifficultyNames.Length; d++)
        {
            if (!sections.TryGetValue(DifficultyNames[d] + instrument, out var lines))
            {
                continue;
            }

            var notes = new List<TickNote>();
            foreach (var line in lines)
            {
                if (Event(line) is not (var tick, "N", var values) || values.Length < 1
                    || !int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var lane))
                {
                    continue;
                }

                var length = values.Length >= 2 && long.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) && l > 0 ? l : 0;
                if (lane is >= 0 and <= 4 || (drums && lane == 5))
                {
                    notes.Add(new TickNote(tick, tick + length, lane));
                }
            }

            if (notes.Count > 0)
            {
                result[(Difficulty)d] = notes;
            }
        }

        return result;
    }

    /// <summary>"768 = N 2 192" → (768, "N", ["2", "192"]); null for anything else.</summary>
    private static (long Tick, string Type, string[] Values)? Event(string line)
    {
        var eq = line.IndexOf('=');
        if (eq <= 0 || !long.TryParse(line[..eq].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tick) || tick < 0)
        {
            return null;
        }

        var parts = line[(eq + 1)..].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? null : (tick, parts[0].ToUpperInvariant(), parts[1..]);
    }

    private static string Unquote(string s) => s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s;
}
