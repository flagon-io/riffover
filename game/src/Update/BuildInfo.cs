using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Riffover.Update;

/// <summary>
/// Which build this is. CI writes res://build_info.json before exporting a development build;
/// running from the editor or a local export there's no file, and the build counts as local (no
/// update checks, no build number).
/// </summary>
public sealed record BuildInfo
{
    public const string Path = "res://build_info.json";

    /// <summary>"0.1.0", from project.godot.</summary>
    [JsonPropertyName("version")] public string Version { get; init; } = "0.0.0";

    /// <summary>"dev" for CI builds of main; "local" when built by hand.</summary>
    [JsonPropertyName("channel")] public string Channel { get; init; } = "local";

    /// <summary>The CI run number: goes up with every build, so it decides which build is newer.</summary>
    [JsonPropertyName("build")] public int Build { get; init; }

    [JsonPropertyName("commit")] public string Commit { get; init; } = "";

    [JsonPropertyName("date")] public string Date { get; init; } = "";

    public bool IsDev => Channel == "dev" && Build > 0;

    /// <summary>"0.1.0-dev.42", or "0.1.0 (local)".</summary>
    public string Label => IsDev ? $"{Version}-dev.{Build}" : $"{Version} (local)";

    public static BuildInfo Load()
    {
        var version = ProjectSettings.GetSetting("application/config/version", "0.0.0").AsString();
        if (!FileAccess.FileExists(Path))
        {
            return new BuildInfo { Version = version };
        }

        try
        {
            var info = JsonSerializer.Deserialize<BuildInfo>(FileAccess.GetFileAsString(Path)) ?? new BuildInfo();
            return info with { Version = string.IsNullOrEmpty(info.Version) ? version : info.Version };
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[update] unreadable {Path}: {ex.Message}");
            return new BuildInfo { Version = version };
        }
    }
}
