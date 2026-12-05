using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Riffover.Audio;

namespace Riffover.Charts.Import;

/// <summary>One audio file of an imported song, where it lives: a file in the song folder, or an entry in the .sng.</summary>
/// <param name="Stem">Which stem it belongs to ("song", "guitar", "drums"…; see <see cref="SongStems"/>).</param>
/// <param name="FileName">Its name in the folder or package.</param>
/// <param name="Source">The song folder or .sng file (<see cref="Provenance.ImportedFrom"/>).</param>
public sealed record StemSource(string Stem, string FileName, string Source)
{
    public bool InPackage => Source.EndsWith(".sng", StringComparison.OrdinalIgnoreCase) && File.Exists(Source);

    public string Extension => Path.GetExtension(FileName).ToLowerInvariant();
}

/// <summary>A stem read into memory: the file's bytes (.ogg, .mp3, .wav), or decoded PCM for .opus.</summary>
public sealed class StemAudio
{
    public required StemSource Source { get; init; }

    /// <summary>The file as it is (Ogg Vorbis, MP3, WAV); null for Opus, which is decoded.</summary>
    public byte[]? Encoded { get; init; }

    /// <summary>Interleaved 16-bit stereo at 48 kHz, for Opus stems.</summary>
    public short[]? Pcm { get; init; }

    public string Stem => Source.Stem;
}

/// <summary>
/// An imported song's own audio stems, read in place from the player's songs folder or .sng:
/// never copied to disk, never uploaded, only held in memory while the song plays. Engine-free;
/// the game turns <see cref="StemAudio"/> into audio streams (Bridge/LocalAudioBridge).
/// </summary>
public static class SongAudio
{
    /// <summary>Largest audio file read (a long song's lossless stem is well under this).</summary>
    public const long MaxStemBytes = 512L * 1024 * 1024;

    /// <summary>The stems an imported song has (folder or .sng), every file of each; empty if it has none or can't be read.</summary>
    public static List<StemSource> Locate(string importedFrom)
    {
        try
        {
            IEnumerable<string> names;
            if (importedFrom.EndsWith(".sng", StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(importedFrom))
                {
                    return new List<StemSource>();
                }

                names = SngPackage.Open(importedFrom).Files.Select(f => f.Name);
            }
            else
            {
                names = ChartImporter.ListFiles(importedFrom);
            }

            return SongStems.Find(names)
                .SelectMany(kv => kv.Value.Select(f => new StemSource(kv.Key, f, importedFrom)))
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new List<StemSource>();
        }
    }

    /// <summary>A stem file's bytes, read in place (unmasked from a .sng). Throws if it's missing or over <see cref="MaxStemBytes"/>.</summary>
    public static byte[] Read(StemSource stem, long maxBytes = MaxStemBytes)
    {
        if (stem.InPackage)
        {
            var package = SngPackage.Open(stem.Source);
            var entry = package.Find(stem.FileName) ?? throw new FileNotFoundException($"{stem.FileName} isn't in the package anymore");
            return package.Read(entry, maxBytes);
        }

        var path = ChartImporter.FindFile(stem.Source, stem.FileName) ?? throw new FileNotFoundException($"{stem.FileName} isn't in the song folder anymore");
        if (new FileInfo(path).Length > maxBytes)
        {
            throw new InvalidDataException($"{stem.FileName} is too big to play");
        }

        return File.ReadAllBytes(path);
    }

    /// <summary>Read one stem, decoding Opus.</summary>
    public static StemAudio Load(StemSource stem)
    {
        var bytes = Read(stem);
        return stem.Extension == ".opus"
            ? new StemAudio { Source = stem, Pcm = OpusFile.Decode(bytes) }
            : new StemAudio { Source = stem, Encoded = bytes };
    }

    /// <summary>
    /// Read (and decode) every stem in parallel. A stem that fails is left out and its reason
    /// returned; the song still plays from the rest.
    /// </summary>
    public static (List<StemAudio> Stems, List<string> Problems) LoadAll(IReadOnlyList<StemSource> stems)
    {
        var loaded = new ConcurrentDictionary<int, StemAudio>();
        var problems = new ConcurrentBag<string>();
        Parallel.For(0, stems.Count, i =>
        {
            try
            {
                loaded[i] = Load(stems[i]);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                problems.Add($"{stems[i].FileName}: {ex.Message}");
            }
        });
        return (loaded.OrderBy(kv => kv.Key).Select(kv => kv.Value).ToList(), problems.ToList());
    }
}
