using System;
using System.Collections.Generic;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Settings → GAMEPLAY → HIT FEEL (<see cref="Game.HitFeel"/>): a preset or the player's own numbers, shared by code. A
/// page of its own under GAMEPLAY. For everyone on this PC; rooms always play the standard feel (<see cref="Mods"/>).
/// </summary>
public partial class Main
{
    private const string FeelSection = "feel";

    private void SetFeel(HitFeel feel)
    {
        _settings.Feel = feel.IsStandard ? null : feel;
        _settings.Save();
    }

    private List<MenuEntry> FeelEntries()
    {
        var f = _settings.HitFeel;
        var standard = (int)Math.Round(Judge.Windows(_settings.Leniency, Difficulty.Expert, drums: false).Hit * 1000);
        void StepPreset(int d)
        {
            var n = HitFeel.Presets.Length;
            var at = f.Preset;
            SetFeel(HitFeel.Presets[at < 0 ? d > 0 ? 0 : n - 1 : (at + Math.Sign(d) + n) % n].Feel);
        }

        return new List<MenuEntry>
        {
            new("feel", new MenuItem("HIT FEEL", f.Name, "How strums, frets and sustains are treated. Pick one for your guitar, make your own, or use a friend's."),
                () => OpenSettingsSection(FeelSection)),
            new("feelpreset", new MenuItem("FEEL", f.Name, (f.Preset is >= 0 and var i ? HitFeel.Presets[i].Hint : "Your own numbers.")
                    + (f.IsStandard ? "" : " Scores stay on this PC, apart from your others."), Adjustable: true),
                () => StepPreset(1), StepPreset),
            new("feelhit", new MenuItem("HIT WINDOW", f.HitMs == 0 ? "BY DIFFICULTY" : $"±{f.HitMs} MS",
                    f.HitMs == 0 ? "How early or late a hit can be. TIMING WINDOW sets it now; change it here for the same on every difficulty."
                        : "How early or late a hit can be, on every difficulty. Counts on drums too.", Adjustable: true),
                Adjust: d => SetFeel(f.StepHit(d, standard))),
            new("feelstrum", new MenuItem("LATE FRETS", $"{f.StrumMs} MS", "How long after a strum your fingers can land and still make the hit.", Adjustable: true),
                Adjust: d => SetFeel(f.StepStrum(d))),
            new("feelrelease", new MenuItem("SUSTAIN GRIP", $"{f.ReleaseMs} MS", "How long a held fret can slip before the sustain ends. Raise it if a worn fret button cuts out.", Adjustable: true),
                Adjust: d => SetFeel(f.StepRelease(d))),
            new("feelbounce", new MenuItem("DOUBLE STRUMS", $"{f.BounceMs} MS", "A second strum this soon after a hit is ignored. Raise it if your strum bar bounces.", Adjustable: true),
                Adjust: d => SetFeel(f.StepBounce(d))),
            new("feelcopy", new MenuItem("COPY CODE", f.Code, "Copies this feel as a code. Send it to a friend, and they paste it here."), () =>
            {
                _crowd.MenuConfirm();
                DisplayServer.ClipboardSet(f.Code);
                Toast($"Copied {f.Code}", "Friends paste it in Settings → GAMEPLAY → HIT FEEL.");
            }),
            new("feelpaste", new MenuItem("PASTE CODE", "", "Uses the feel a friend sent you. Copy their message first. The code is just the four numbers above, so you can set them by hand too."), () =>
            {
                if (HitFeel.Parse(DisplayServer.ClipboardGet()) is not { } theirs)
                {
                    Toast("No feel code copied", $"Copy a friend's message with one first. They look like {HitFeel.Presets[1].Feel.Code}.");
                    return;
                }

                _crowd.MenuConfirm();
                SetFeel(theirs);
                Toast($"Playing with {theirs.Code}", "Pick STANDARD to go back.");
            }),
        };
    }
}
