using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>Where a song on this PC came from, which decides what deleting it removes.</summary>
public enum SongOrigin
{
    /// <summary>A song you charted (AUTO CHART, RECORD, EDIT): its folder in Riffover's charts folder.</summary>
    Charted,

    /// <summary>A free song downloaded from EXPLORE's catalog: its chart folder and its music.</summary>
    FreeSong,

    /// <summary>A chart or song package got from a source in EXPLORE.</summary>
    FromSource,

    /// <summary>Imported from one of the player's own songs folders: those files are theirs, never deleted by Riffover.</summary>
    SongsFolder,
}

/// <summary>The things a song is made of on this PC, and what else is tied to it.</summary>
[Flags]
public enum SongParts
{
    None = 0,

    /// <summary>The song's folder in Riffover's charts folder (the chart in use, and its audio when it came with any).</summary>
    ChartFolder = 1,

    /// <summary>Every kept version of the chart (versions/ inside the song's folder).</summary>
    Versions = 2,

    /// <summary>A free song's music (the catalog's audio folder).</summary>
    Music = 4,

    /// <summary>A source's song package (its folder under Riffover's explore packages).</summary>
    Package = 8,

    /// <summary>The note of where it was got from (so EXPLORE no longer says it's installed).</summary>
    InstallRecord = 16,

    /// <summary>Your scores on the song (kept, for if you get it again).</summary>
    Scores = 32,

    /// <summary>Files in your own songs folder.</summary>
    PlayerFiles = 64,

    /// <summary>A chart you published on Explore (deleting here doesn't take it down).</summary>
    ExploreListing = 128,

    /// <summary>The song's place in your lists and favorites (it shows as not on this PC).</summary>
    ListEntries = 256,
}

/// <summary>What Riffover knows about a song before deleting it.</summary>
/// <param name="Versions">Kept versions of its chart (0 or 1 means just the chart it has).</param>
/// <param name="Bytes">What it takes on disk in all: its folder, every version, and a free song's music.</param>
/// <param name="SourceName">Where it was got from (a source's name), for <see cref="SongOrigin.FromSource"/>.</param>
/// <param name="Package">From a source as a song package (a folder the importer reads), not a chart in Riffover's folder.</param>
/// <param name="PublishedVersion">The version of it on Explore under your name, or null.</param>
/// <param name="PublishPending">That version is still waiting for review.</param>
public sealed record SongDeleteFacts(
    string Title,
    SongOrigin Origin,
    int Versions,
    long Bytes,
    string SourceName = "",
    bool Package = false,
    int? PublishedVersion = null,
    bool PublishPending = false);

/// <summary>What deleting removes and keeps, and the confirmation's words.</summary>
/// <param name="Allowed">False for songs in your own songs folder: Riffover doesn't delete them (Body says what to do).</param>
public sealed record SongDeletePlan(bool Allowed, SongParts Removes, SongParts Keeps, string Title, string Body, string Note, string Action)
{
    public ConfirmQuestion Question(string eyebrow = "Are you sure?") => new(Title, Body, Action, Note, eyebrow);
}

/// <summary>
/// Deleting a song from this PC in one go (STUDIO's DELETE SONG, the setlist's Forget, EXPLORE → ON THIS PC) and one
/// version of it (a version's DELETE): what goes, what stays, and the words the confirmation uses. Everything goes
/// through here, so the dialog says exactly what Main's RemoveLocal does. Scores always stay, for if you get the song
/// again; so do your lists (the song shows as not on this PC). Files in your own songs folder are never deleted. A chart
/// published on Explore stays up: taking it down is PUBLISH's TAKE IT DOWN. No Godot here: unit tested.
/// </summary>
public static class SongDelete
{
    public const string CantUndo = "This can't be undone.";

    public static SongDeletePlan Plan(SongDeleteFacts f, string verb = "DELETE")
    {
        var title = $"{verb} {ConfirmQuestion.Quote(f.Title)}?";
        var keeps = SongParts.Scores | SongParts.ListEntries | (f.PublishedVersion != null ? SongParts.ExploreListing : SongParts.None);
        if (f.Origin == SongOrigin.SongsFolder)
        {
            return new SongDeletePlan(false, SongParts.None, keeps | SongParts.PlayerFiles, $"{ConfirmQuestion.Quote(f.Title)} IS IN YOUR SONGS FOLDER",
                "Riffover never deletes your own files. Delete it from that folder, then rescan in Settings → SONGS & MUSIC → SONGS FOLDER.", "", "OK");
        }

        var versions = f.Versions > 1 ? SongParts.Versions : SongParts.None;
        var size = ChartVersions.FormatBytes(f.Bytes);
        var chart = f.Versions > 1 ? $"all {f.Versions} versions of its chart" : "its chart";
        var (removes, body) = f.Origin switch
        {
            SongOrigin.FreeSong => (SongParts.ChartFolder | SongParts.Music | versions,
                $"Its music and {chart} go from this PC ({size}). Your scores stay; download it again any time from EXPLORE."),
            SongOrigin.FromSource when f.Package => (SongParts.Package | SongParts.InstallRecord | versions,
                $"It{(f.Versions > 1 ? $" and all {f.Versions} versions of its chart go" : " goes")} from this PC ({size}). Your scores stay; get it again any time from {Source(f)}."),
            SongOrigin.FromSource => (SongParts.ChartFolder | SongParts.InstallRecord | versions,
                $"{Capital(chart)} {(f.Versions > 1 ? "go" : "goes")} from this PC ({size}). Your scores stay; get it again any time from {Source(f)}."),
            _ => (SongParts.ChartFolder | versions,
                $"{Capital(chart)} {(f.Versions > 1 ? "go" : "goes")} from this PC ({size}). Your scores stay."),
        };
        return new SongDeletePlan(true, removes, keeps, title, body, PublishedNote(f.PublishedVersion, f.PublishPending, song: true), verb);
    }

    /// <summary>
    /// Deleting one version: the version in use can go (PLAY switches to the newest other one first); deleting the only
    /// version deletes the song (<paramref name="song"/>'s plan). The version's scores go with it; the song's best stays.
    /// </summary>
    /// <param name="versions">The song's versions, newest first.</param>
    /// <param name="song">The facts for deleting the whole song, used when this is its only version.</param>
    public static SongDeletePlan Version(IReadOnlyList<int> versions, int number, int? inUse, long bytes, SongDeleteFacts song)
    {
        var next = NextInUse(versions, number);
        if (next == null)
        {
            var whole = Plan(song);
            return whole with { Body = $"It's the only version, so the song goes too. {whole.Body}" };
        }

        var size = ChartVersions.FormatBytes(bytes);
        var body = number == inUse
            ? $"PLAY switches to version {next}, then version {number} and its scores go ({size}). Your best on the song stays."
            : $"Version {number} and its scores go ({size}). Your best on the song stays.";
        var keeps = SongParts.Scores | SongParts.ListEntries | (song.PublishedVersion != null ? SongParts.ExploreListing : SongParts.None);
        var note = song.PublishedVersion == number ? PublishedNote(number, song.PublishPending, song: false) : CantUndo;
        return new SongDeletePlan(true, SongParts.Versions, keeps, $"DELETE VERSION {number}?", body, note, "DELETE");
    }

    /// <summary>The version PLAY moves to when <paramref name="number"/> goes: the newest other one, or null when it's the only one.</summary>
    public static int? NextInUse(IReadOnlyList<int> versions, int number) =>
        versions.Where(v => v != number).Select(v => (int?)v).FirstOrDefault();

    private static string PublishedNote(int? published, bool pending, bool song)
    {
        if (published is not { } v)
        {
            return CantUndo;
        }

        var where = pending ? $"Version {v} is waiting for review on Explore" : $"Version {v} is on Explore";
        return $"{where} and stays there: deleting {(song ? "the song" : "it")} here doesn't take the listing down. Use TAKE IT DOWN on PUBLISH for that.";
    }

    private static string Source(SongDeleteFacts f) => f.SourceName.Length > 0 ? f.SourceName : "its source";

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
