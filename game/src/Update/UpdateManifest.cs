using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Riffover.Update;

/// <summary>What CI publishes next to each development build (latest.json on the "dev" release).</summary>
public sealed record UpdateManifest
{
    [JsonPropertyName("channel")] public string Channel { get; init; } = "";
    [JsonPropertyName("version")] public string Version { get; init; } = "";
    [JsonPropertyName("build")] public int Build { get; init; }
    [JsonPropertyName("commit")] public string Commit { get; init; } = "";
    [JsonPropertyName("date")] public string Date { get; init; } = "";
    [JsonPropertyName("installer")] public UpdateAsset? Installer { get; init; }

    /// <summary>What's in this build, in a sentence or two (the dev build's notes), or "".</summary>
    [JsonPropertyName("notes")] public string Notes { get; init; } = "";

    /// <summary>The latest builds' patch notes, newest first (<see cref="PatchNotes.Coming"/>).</summary>
    [JsonPropertyName("whatsNew")] public IReadOnlyList<PatchNote?>? WhatsNew { get; init; }

    /// <summary>Builds older than this are no longer supported: they keep working, but are told to update. 0: all are.</summary>
    [JsonPropertyName("minimumBuild")] public int MinimumBuild { get; init; }
}

public sealed record UpdateAsset
{
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("url")] public string Url { get; init; } = "";
    [JsonPropertyName("sha256")] public string Sha256 { get; init; } = "";
    [JsonPropertyName("size")] public long Size { get; init; }

    /// <summary>Who signed it ("Flagon, Inc."), once builds are signed: the updater then also checks the signature. "" for unsigned builds.</summary>
    [JsonPropertyName("signer")] public string Signer { get; init; } = "";
}
