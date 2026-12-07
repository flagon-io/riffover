using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>
/// A practice run: one section of the song (from <see cref="SectionBreakdown.SectionsOf"/>), looped or played on to the
/// end, at full speed or slowed down (slowing needs the song's own audio). Practice is never saved or uploaded. No
/// Godot here: unit tested.
/// </summary>
public sealed class Practice
{
    /// <summary>The speeds SPEED steps through, fastest first.</summary>
    public static readonly double[] Speeds = { 1.0, 0.9, 0.8, 0.7, 0.6, 0.5 };

    /// <summary>How much of the song plays before the section, so its first notes don't come straight out of the count-in.</summary>
    public const double RunUpSec = 2;

    /// <summary>How long after the section ends the loop goes round: past the last note's late window.</summary>
    public const double LoopAfterSec = 0.35;

    public Practice(IReadOnlyList<Section> sections, double durationSec, int index)
    {
        if (sections.Count == 0)
        {
            throw new ArgumentException("A song to practice has at least one section.", nameof(sections));
        }

        Sections = sections;
        DurationSec = durationSec;
        Index = Math.Clamp(index, 0, sections.Count - 1);
    }

    /// <summary>Practice the section a song time falls in.</summary>
    public static Practice At(IReadOnlyList<Section> sections, double durationSec, double songTime) =>
        new(sections, durationSec, SectionBreakdown.IndexAt(sections, songTime));

    public IReadOnlyList<Section> Sections { get; }

    public double DurationSec { get; }

    public int Index { get; private set; }

    /// <summary>Go round the section again when it ends; off plays on to the end of the song.</summary>
    public bool Loop { get; set; } = true;

    public double Speed { get; private set; } = 1;

    /// <summary>The section, loop or speed changed while paused: start the section again on RESUME.</summary>
    public bool Pending { get; set; }

    /// <summary>Times round the section so far, and how the last one went.</summary>
    public int Loops { get; private set; }

    public int? LastPct { get; private set; }

    public Section Current => Sections[Index];

    public string Name => string.IsNullOrWhiteSpace(Current.Name) ? SectionBreakdown.Clock(Start) : Current.Name;

    public double Start => Current.T;

    public double End => Index + 1 < Sections.Count ? Sections[Index + 1].T : Math.Max(DurationSec, Start);

    /// <summary>Where the music starts: a run-up before the section.</summary>
    public double From => Math.Max(0, Start - RunUpSec);

    /// <summary>"SOLO · 1:36", or "1:36" for a stretch named by its time.</summary>
    public string Label => Name == SectionBreakdown.Clock(Start) ? Name : $"{Name.ToUpperInvariant()} · {SectionBreakdown.Clock(Start)}";

    public string SpeedLabel => $"{(int)Math.Round(Speed * 100)}%";

    /// <summary>The next section (dir 1) or the one before (-1); false at either end.</summary>
    public bool Move(int dir)
    {
        var next = Math.Clamp(Index + Math.Sign(dir), 0, Sections.Count - 1);
        if (next == Index)
        {
            return false;
        }

        Index = next;
        Loops = 0;
        LastPct = null;
        Pending = true;
        return true;
    }

    /// <summary>Faster (dir 1) or slower (-1), through <see cref="Speeds"/>.</summary>
    public bool ChangeSpeed(int dir)
    {
        var i = Array.IndexOf(Speeds, Speed);
        var next = Math.Clamp(i - Math.Sign(dir), 0, Speeds.Length - 1);
        if (next == i)
        {
            return false;
        }

        Speed = Speeds[next];
        return true;
    }

    /// <summary>Full speed again (the song is on a music app, which can't slow down).</summary>
    public void FullSpeed() => Speed = 1;

    /// <summary>Whether the loop goes round at this song time.</summary>
    public bool PastEnd(double songTime) => Loop && songTime >= End + LoopAfterSec;

    /// <summary>Whether a note is left out of this run: before the section, or after it when looping.</summary>
    public bool Skips(double noteTime) => noteTime < Start - 0.05 || (Loop && noteTime >= End - 0.05);

    /// <summary>Count one time round: the section's accuracy from its notes. Null when it had none.</summary>
    public int? Lap(IReadOnlyList<NoteState> notes)
    {
        var inSection = notes.Where(n => !n.Skipped && n.Resolved && n.T >= Start - 0.05 && n.T < End - 0.05).ToList();
        Loops++;
        LastPct = inSection.Count == 0 ? null : (int)Math.Round(100.0 * inSection.Count(n => n.Hit) / inSection.Count);
        return LastPct;
    }
}
