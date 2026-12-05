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
    string ChartPath,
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
/// (<see cref="ChartGenerator"/>, a port of tools/learn) and writes it atomically, so a crash
/// mid-write never leaves a half-written chart in the setlist. Runs on a worker thread; analysis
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
            // The charter writes the version 1 shape (kept identical to tools/learn for testing);
            // the library stores version 2, with guitar parts and where the chart came from.
            var saved = Chart.Parse(ChartGenerator.ToJson(chart))!;
            saved.Generator = null;
            if (chart.Drums.Values.Any(v => v.Count > 0))
            {
                saved.Parts[Chart.Key(Instrument.Drums)] = chart.Drums.ToDictionary(
                    d => d.Key, d => d.Value.Select(n => new Note { T = n.T, Lane = n.Lane, Len = n.Len }).ToList());
            }

            saved.Provenance = new Provenance
            {
                Origin = ChartOrigin.Generated,
                Generator = new GeneratorInfo { Id = ChartGenerator.GeneratorId, Version = ChartGenerator.GeneratorVersion, Game = req.GameVersion },
                Source = req.Source,
                CreatedAt = DateTime.UtcNow,
            };
            WriteAtomically(req.ChartPath, saved.ToJson());
            GD.Print($"[learn] {Path.GetFileName(req.ChartPath)}: {chart.Bpm:0.0} bpm, " +
                     $"{(chart.Difficulties.TryGetValue("expert", out var expert) ? expert.Count : 0)} expert notes, " +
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

    private static void WriteAtomically(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }
}
