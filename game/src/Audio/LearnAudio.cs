using System;
using System.IO;
using Godot;

namespace Riffover.Audio;

/// <summary>
/// The learn pass's audio stays in memory (<see cref="LearnClip"/>): Riffover listens to a song
/// once, keeps only the chart, and writes no audio to disk.
///
/// Dev only: with Settings.KeepRecordings on, each pass's audio is also saved as a WAV under
/// %TEMP%\Riffover\recordings, for debugging the chart generator.
/// </summary>
public static class LearnAudio
{
    /// <summary>Where the KeepRecordings dev flag saves WAVs.</summary>
    public static string DebugDir => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Riffover", "recordings");

    /// <summary>Dev flag: writes the clip to <see cref="DebugDir"/> as a WAV. Never throws.</summary>
    public static void SaveForDebug(LearnClip clip, string name)
    {
        try
        {
            Directory.CreateDirectory(DebugDir);
            var path = System.IO.Path.Combine(DebugDir, name + ".wav");
            Charts.Learn.WavFile.WriteFloat32(path, clip.Samples, clip.SampleRate);
            GD.Print($"[learn] saved learn audio to {path} (keepRecordings is on)");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[learn] couldn't save learn audio: {ex.Message}");
        }
    }

}
