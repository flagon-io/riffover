using System;
using System.IO;
using Godot;

namespace Riffover.Game;

/// <summary>Scores' file: user://scores.json (the logic is in Scores.cs, Godot-free and unit tested).</summary>
public sealed partial class Scores
{
    private static string FilePath => ProjectSettings.GlobalizePath("user://scores.json");

    public static Scores Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return Parse(File.ReadAllText(FilePath));
            }
        }
        catch (Exception ex)
        {
            // Keep the unreadable file instead of overwriting it on the next save.
            var backup = $"{FilePath}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            try
            {
                File.Copy(FilePath, backup, overwrite: false);
            }
            catch
            {
                // best effort
            }

            GD.PrintErr($"Scores unreadable, starting fresh (old file kept as {Path.GetFileName(backup)}): {ex.Message}");
        }

        return new Scores();
    }

    partial void Save()
    {
        try
        {
            if (ReadOnly)
            {
                GD.Print("[scores] scores.json is from a newer Riffover: not saving over it");
                return;
            }

            File.WriteAllText(FilePath, ToJson());
        }
        catch (Exception ex)
        {
            GD.PrintErr($"Couldn't save scores: {ex.Message}");
        }
    }
}
