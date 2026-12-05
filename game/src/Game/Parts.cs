using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>What one player plays in a song: an instrument at a difficulty.</summary>
public readonly record struct Part(Instrument Instrument, Difficulty Difficulty)
{
    public override string ToString() => $"{Instrument} {Difficulty}";
}

/// <summary>How an instrument shows up in the game.</summary>
/// <param name="Playable">The game can chart and play it today.</param>
/// <param name="Soon">Shown, but locked behind a "coming soon" ribbon with this line.</param>
/// <param name="ChartedSince">
/// The charter version (<see cref="Charts.GeneratorInfo.Version"/>) that first wrote this part.
/// Generated charts from before it can't have it, so the part is offered as a re-learn instead.
/// Null: Riffover's charter doesn't write this part (it comes with imported charts).
/// </param>
/// <param name="Optional">Only offered on songs whose chart has it (part select shows 3 to 6 columns).</param>
public sealed record InstrumentInfo(Instrument Instrument, string Name, string Blurb, bool Playable = true, string? Soon = null, string? ChartedSince = "1.0.0",
    bool Optional = false);

/// <summary>Whether a song's chart can be played on an instrument, and if not, why.</summary>
public enum PartState
{
    /// <summary>The chart has notes for it.</summary>
    Ready,

    /// <summary>The game can't play this instrument yet.</summary>
    ComingSoon,

    /// <summary>The chart was generated before the charter wrote this part: re-learning adds it.</summary>
    ChartTooOld,

    /// <summary>A current chart without it (nothing was heard for it, or a hand-made chart left it out).</summary>
    NotInChart,
}

public static class Instruments
{
    public static readonly IReadOnlyList<InstrumentInfo> All = new[]
    {
        new InstrumentInfo(Instrument.Guitar, "Guitar", "Frets and strum, on a guitar controller or the keyboard."),
        new InstrumentInfo(Instrument.Bass, "Bass", "The bass line on five lanes, played like guitar.", ChartedSince: null, Optional: true),
        new InstrumentInfo(Instrument.Rhythm, "Rhythm", "Rhythm guitar on five lanes, played like guitar.", ChartedSince: null, Optional: true),
        new InstrumentInfo(Instrument.Keys, "Keys", "The keyboard part on five lanes, played like guitar.", ChartedSince: null, Optional: true),
        new InstrumentInfo(Instrument.Drums, "Drums", "Four pads and a kick. On the keyboard: D F J K and Space. Drum kits are coming.", ChartedSince: "1.1.0"),
        new InstrumentInfo(Instrument.Vocals, "Vocals", "Sing along on a microphone, scored on pitch.", Playable: false,
            Soon: "Microphones are coming."),
    };

    public static InstrumentInfo Info(Instrument instrument) => All.First(i => i.Instrument == instrument);

    /// <summary>The instruments part select offers for a song: every main one, plus bass, rhythm and keys when its chart has them.</summary>
    public static List<InstrumentInfo> OfferedFor(Charts.SongEntry? song) =>
        All.Where(i => !i.Optional || (song != null && song.Has(i.Instrument))).ToList();

    /// <summary>Whether an instrument plays on the five-lane guitar highway (everything but drums and vocals).</summary>
    public static bool IsGuitarLike(Instrument instrument) => instrument is Instrument.Guitar or Instrument.Bass or Instrument.Rhythm or Instrument.Keys;

    /// <summary>
    /// Can this song be played on this instrument? The one check every path into a song goes
    /// through (part select, play again, the intro), so a chart missing a part never starts with
    /// an empty highway, whatever version of the game or charter made it.
    /// </summary>
    public static PartState StateOf(Charts.SongEntry song, Instrument instrument)
    {
        var info = Info(instrument);
        if (!info.Playable)
        {
            return PartState.ComingSoon;
        }

        if (song.Has(instrument))
        {
            return PartState.Ready;
        }

        var p = song.Provenance;
        if (p == null)
        {
            return PartState.ChartTooOld; // from before charts recorded their charter: generated, and old
        }

        if (info.ChartedSince != null && p.Origin == Charts.ChartOrigin.Generated && p.Generator is { } g
            && (!System.Version.TryParse(g.Version, out var made) || !System.Version.TryParse(info.ChartedSince, out var since) || made < since))
        {
            return PartState.ChartTooOld;
        }

        return PartState.NotInChart;
    }

    /// <summary>What to tell the player about a part they can't play on this song.</summary>
    public static (string Short, string Long) Explain(PartState state, InstrumentInfo info) => state switch
    {
        PartState.ComingSoon => ("COMING SOON", info.Soon ?? $"{info.Name} is coming."),
        PartState.ChartTooOld => ("AUTO CHART TO ADD", $"This song was charted before Riffover charted {info.Name.ToLowerInvariant()}. Auto chart it again (F5 in the setlist) to add the part; your scores stay."),
        PartState.NotInChart when info.ChartedSince == null => ("NOT IN THIS CHART", $"Riffover's charter doesn't write {info.Name.ToLowerInvariant()}; it comes with imported charts that have it."),
        PartState.NotInChart => ("NOT IN THIS CHART", $"This chart has no {info.Name.ToLowerInvariant()} part."),
        _ => ("", ""),
    };
}

/// <summary>
/// One seat in a session: who's playing which part. A session has one today, but everything
/// per-player (part, judge, input, score) hangs off a slot, so local or online multiplayer can
/// add more without reworking the song flow.
/// </summary>
public sealed class PlayerSlot
{
    public PlayerSlot(int index, Part part)
    {
        Index = index;
        Part = part;
    }

    public int Index { get; }

    public Part Part { get; set; }

    public string Label => $"Player {Index + 1}";
}
