using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts.Learn;

namespace Riffover.Charts;

public sealed record LearnRequest(
    Audio.LearnClip Audio,
    string ChartPath,       // the song folder to write
    string Title,
    string Artist,
    double DurationSec,
    double StartOffsetSec,
    SourceMedia Source,     // what played, recorded as the chart's provenance
    string GameVersion,
    string? DebugName = null); // dev flag (KeepRecordings): also save the audio as a WAV under this name

public sealed record LearnResult(bool Ok, string Message);

/// <summary>
/// Turns the learn pass's in-memory audio into a chart with the C# generator
/// (<see cref="ChartGenerator"/>) and saves it as a song folder (song.ini + notes.mid), each file
/// written whole then moved into place, so a crash mid-write never leaves a half-written chart. Runs on a worker thread; analysis
/// happens after the song finishes and takes a second or two.
/// </summary>
public static class LearnRunner
{
    public static Task<LearnResult> RunAsync(LearnRequest req) => Task.Run(() =>
    {
        if (req.DebugName != null)
        {
            Audio.LearnAudio.SaveForDebug(req.Audio, req.DebugName);
        }

        try
        {
            var watch = Stopwatch.StartNew();
            var chart = ChartGenerator.Generate(
                req.Audio.Samples, req.Audio.SampleRate, req.Title, req.Artist, req.DurationSec, req.StartOffsetSec);
            var saved = Export.SongFolder.FromGenerated(chart);
            saved.Provenance = new Provenance
            {
                Origin = ChartOrigin.Generated,
                Generator = new GeneratorInfo { Id = ChartGenerator.GeneratorId, Version = ChartGenerator.GeneratorVersion, Game = req.GameVersion },
                Source = req.Source,
                CreatedAt = DateTime.UtcNow,
            };
            ChartLibrary.Save(saved, req.ChartPath);
            GD.Print($"[learn] {Path.GetFileName(req.ChartPath)}: {chart.Bpm:0.0} bpm, " +
                     $"{(chart.Difficulties.TryGetValue("expert", out var expert) ? expert.Count : 0)} expert notes, " +
                     $"{(chart.Bass.TryGetValue("expert", out var bass) ? bass.Count : 0)} expert bass notes, " +
                     $"{(chart.Drums.TryGetValue("expert", out var drums) ? drums.Count : 0)} expert drum notes, {watch.Elapsed.TotalSeconds:0.0}s");
            return new LearnResult(true, "Chart ready.");
        }
        catch (InvalidOperationException ex)
        {
            return new LearnResult(false, ex.Message); // e.g. too little audio to chart
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[learn] {ex}");
            return new LearnResult(false, $"Learn pass failed: {ex.Message}");
        }
    });
}
