using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Riffover.Update;

/// <summary>One part of a build's notes ("PLAYING"), with what changed in it. Null-tolerant: a manifest may be edited by hand.</summary>
public sealed record PatchArea
{
    [JsonPropertyName("area")] public string Area { get; init; } = "";
    [JsonPropertyName("items")] public IReadOnlyList<string> Items { get; init; } = Array.Empty<string>();
}

/// <summary>What changed in one build.</summary>
public sealed record PatchNote
{
    /// <summary>The build, or 0 for the newest one in the repository: it gets its number when it's published.</summary>
    [JsonPropertyName("build")] public int Build { get; init; }

    /// <summary>"2026-12-25", or "" before it's published.</summary>
    [JsonPropertyName("date")] public string Date { get; init; } = "";

    [JsonPropertyName("title")] public string Title { get; init; } = "";
    [JsonPropertyName("summary")] public string Summary { get; init; } = "";
    [JsonPropertyName("groups")] public IReadOnlyList<PatchArea> Groups { get; init; } = Array.Empty<PatchArea>();

    /// <summary>"DEC 25", or "".</summary>
    [JsonIgnore]
    public string ShortDate => DateTime.TryParse(Date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)
        ? d.ToString("MMM d", CultureInfo.InvariantCulture).ToUpperInvariant() : "";
}

/// <summary>
/// The patch notes, newest build first. They're written once, in game/patch_notes.json: the game carries the file, the dev-build
/// workflow puts it into latest.json (so a game that's about to update can show what's coming) and riffover.com/changelog
/// renders it. The entry on top has no build number until it's published; in a published build it's that build's.
/// </summary>
public static class PatchNotes
{
    /// <summary>The most changes an area lists: with <see cref="MaxChars"/>, what fits beside the menu without scrolling.</summary>
    public const int MaxItems = 6;

    /// <summary>The most text in an area, all its changes together.</summary>
    public const int MaxChars = 620;

    /// <summary>The file's notes for a game that is <paramref name="build"/> (0 when built by hand, which leaves the top entry unnumbered).</summary>
    public static IReadOnlyList<PatchNote> Read(string json, int build, string date) =>
        Clean(JsonSerializer.Deserialize<List<PatchNote?>>(json))
            .Select((n, i) => i == 0 && n.Build == 0 && build > 0 ? n with { Build = build, Date = date } : n).ToList();

    /// <summary>
    /// The notes of a newer build's manifest that this game doesn't have yet, newest first. A manifest without any still
    /// gives one entry, made of its one-line notes.
    /// </summary>
    public static IReadOnlyList<PatchNote> Coming(UpdateManifest manifest, int thisBuild)
    {
        var list = Clean(manifest.WhatsNew).Where(n => n.Build > thisBuild && n.Build <= manifest.Build).OrderByDescending(n => n.Build).ToList();
        if (list.Count == 0 || list[0].Build != manifest.Build)
        {
            list.Insert(0, new PatchNote
            {
                Build = manifest.Build, Date = manifest.Date, Title = $"Build #{manifest.Build}", Summary = manifest.Notes ?? "",
                Groups = string.IsNullOrWhiteSpace(manifest.Notes) ? Array.Empty<PatchArea>() : new[] { new PatchArea { Area = "What's new", Items = new[] { manifest.Notes } } },
            });
        }

        return list;
    }

    private static IEnumerable<PatchNote> Clean(IEnumerable<PatchNote?>? notes) =>
        (notes ?? Array.Empty<PatchNote>()).OfType<PatchNote>().Select(n => n with
        {
            Date = n.Date ?? "",
            Title = n.Title ?? "",
            Summary = n.Summary ?? "",
            Groups = (n.Groups ?? Array.Empty<PatchArea>()).OfType<PatchArea>()
                .Select(g => new PatchArea { Area = g.Area ?? "", Items = (g.Items ?? Array.Empty<string>()).Where(i => !string.IsNullOrWhiteSpace(i)).ToList() })
                .Where(g => g.Items.Count > 0).ToList(),
        });
}
