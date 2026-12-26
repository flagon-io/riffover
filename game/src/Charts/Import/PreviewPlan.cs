using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Riffover.Audio;

namespace Riffover.Charts.Import;

/// <summary>
/// What plays when the setlist rests on a song with its own audio: the folder's <c>preview</c> clip if it has one, else
/// its stems from where song.ini says the preview starts (<c>preview_start_time</c>), else from a third of the way in,
/// where most songs are past the intro. Engine-free; <c>Audio/SongPreview.cs</c> plays it.
/// </summary>
/// <param name="Stems">The files to play together.</param>
/// <param name="StartSec">Where in them to start; null when nothing says, until the length is known (<see cref="StartIn"/>).</param>
public sealed record PreviewPlan(IReadOnlyList<StemSource> Stems, double? StartSec)
{
    /// <summary>How long a preview plays.</summary>
    public const double Seconds = 28;

    /// <summary>A stem bigger than this is left out: it'd all be read to play half a minute.</summary>
    private const long MaxBytes = 96L * 1024 * 1024;

    public static PreviewPlan? For(string importedFrom, IReadOnlyList<StemSource> stems)
    {
        try
        {
            var sng = importedFrom.EndsWith(".sng", StringComparison.OrdinalIgnoreCase);
            var package = sng ? SngPackage.Open(importedFrom) : null;
            var names = package != null ? package.Files.Select(f => f.Name) : ChartImporter.ListFiles(importedFrom);
            var clip = names.Where(n => Path.GetFileNameWithoutExtension(n).Equals("preview", StringComparison.OrdinalIgnoreCase))
                .Select(n => (Name: n, Rank: Array.IndexOf(SongStems.Extensions, Path.GetExtension(n).ToLowerInvariant())))
                .Where(n => n.Rank >= 0).OrderBy(n => n.Rank).Select(n => n.Name).FirstOrDefault();
            if (clip != null)
            {
                return new PreviewPlan(new[] { new StemSource("preview", clip, importedFrom) }, 0);
            }

            var ini = package != null
                ? package.Ini
                : ChartImporter.FindFile(importedFrom, ChartImporter.IniFile) is { } path ? SongIni.Parse(File.ReadAllBytes(path)) : null;
            return Of(stems, ini?.PreviewStartSec);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Of(stems, null);
        }
    }

    /// <summary>The song's stems, without a recorded audience (the game has its own).</summary>
    private static PreviewPlan? Of(IReadOnlyList<StemSource> stems, double? start)
    {
        var play = stems.Where(s => s.Stem != "crowd").ToList();
        return play.Count > 0 ? new PreviewPlan(play, start) : null;
    }

    /// <summary>Where to start in a song this long. A start that leaves almost nothing to hear is ignored.</summary>
    public double StartIn(double lengthSec) =>
        StartSec is { } s && s <= Math.Max(0, lengthSec - 8) ? s : Math.Max(0, Math.Min(lengthSec * 0.35, lengthSec - Seconds));

    /// <summary>Read the files; Opus is decoded only for the stretch that plays. Returns where in each stem to start (0 for the decoded ones).</summary>
    public List<(StemAudio Audio, bool FromStart)> Read(double lengthSec, double seconds = Seconds)
    {
        var read = new (StemAudio, bool)?[Stems.Count];
        System.Threading.Tasks.Parallel.For(0, Stems.Count, i =>
        {
            try
            {
                var bytes = SongAudio.Read(Stems[i], MaxBytes);
                read[i] = Stems[i].Extension == ".opus"
                    ? (new StemAudio { Source = Stems[i], Pcm = OpusCut.Decode(bytes, StartIn(lengthSec > 0 ? lengthSec : OpusCut.LengthSec(bytes)), seconds + 1) }, true)
                    : (new StemAudio { Source = Stems[i], Encoded = bytes }, false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A stem that can't be read is left out: a preview without the bass is still a preview.
            }
        });
        return read.Where(r => r != null).Select(r => r!.Value).ToList();
    }
}
