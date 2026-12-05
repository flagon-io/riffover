using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Riffover.Charts.Import;

/// <summary>
/// A community song's audio stems, by the reserved file names (GuitarGame_ChartFormats,
/// "Supported-Audio-Files"): <c>song</c> (backing, or the only stream), <c>guitar</c>,
/// <c>bass</c>, <c>rhythm</c> (rhythm guitar, or bass when there's no rhythm part), <c>keys</c>,
/// <c>drums</c> or <c>drums_1</c>..<c>drums_4</c> (numbered ones win), <c>vocals</c> or
/// <c>vocals_1</c>/<c>vocals_2</c>, <c>crowd</c>; as .ogg, .opus, .mp3 or .wav. <c>preview</c> is
/// skipped (it's a clip, not the song). Engine-free: only names are handled here.
/// </summary>
public static class SongStems
{
    public static readonly string[] Extensions = { ".ogg", ".opus", ".mp3", ".wav" };

    /// <summary>Stem name → its files (one, or the numbered drum / vocal files), from the file names of a song.</summary>
    public static Dictionary<string, List<string>> Find(IEnumerable<string> fileNames)
    {
        var byBase = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in fileNames)
        {
            var file = name.Replace('\\', '/');
            if (file.Contains('/'))
            {
                continue; // only the song's top level
            }

            var ext = Path.GetExtension(file);
            var rank = Array.FindIndex(Extensions, e => e.Equals(ext, StringComparison.OrdinalIgnoreCase));
            if (rank < 0)
            {
                continue;
            }

            var stem = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
            // Two files for one stem (song.ogg and song.opus): the first extension listed wins.
            if (!byBase.TryGetValue(stem, out var have)
                || rank < Array.FindIndex(Extensions, e => e.Equals(Path.GetExtension(have), StringComparison.OrdinalIgnoreCase)))
            {
                byBase[stem] = file;
            }
        }

        var stems = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var single in new[] { "song", "guitar", "bass", "rhythm", "keys", "crowd" })
        {
            if (byBase.TryGetValue(single, out var f))
            {
                stems[single] = new List<string> { f };
            }
        }

        foreach (var group in new[] { ("drums", 4), ("vocals", 2) })
        {
            var numbered = Enumerable.Range(1, group.Item2).Select(k => byBase.GetValueOrDefault($"{group.Item1}_{k}")).Where(f => f != null).Select(f => f!).ToList();
            if (numbered.Count > 0)
            {
                stems[group.Item1] = numbered;
            }
            else if (byBase.TryGetValue(group.Item1, out var f))
            {
                stems[group.Item1] = new List<string> { f };
            }
        }

        return stems;
    }

    /// <summary>Which stem each of the chart's parts plays on (instrument key → stem), for the stems the song has.</summary>
    public static Dictionary<string, string> Assign(Chart chart, IReadOnlyDictionary<string, List<string>> stems)
    {
        var result = new Dictionary<string, string>();
        void Map(Instrument instrument, string stem)
        {
            if (chart.Has(instrument) && stems.ContainsKey(stem))
            {
                result[Chart.Key(instrument)] = stem;
            }
        }

        Map(Instrument.Guitar, "guitar");
        if (stems.ContainsKey("bass"))
        {
            Map(Instrument.Bass, "bass");
        }
        else if (!chart.Has(Instrument.Rhythm))
        {
            Map(Instrument.Bass, "rhythm");
        }

        Map(Instrument.Rhythm, "rhythm");
        Map(Instrument.Keys, "keys");
        Map(Instrument.Drums, "drums");
        return result;
    }
}
