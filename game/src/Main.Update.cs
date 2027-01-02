using System;
using System.Globalization;
using System.Linq;
using Godot;
using Riffover.Game;
using Riffover.Online;
using Riffover.UI;
using Riffover.Update;

namespace Riffover;

/// <summary>
/// Development builds: the build label on the title screen, and the UPDATE entry on the main menu
/// when CI has published a newer build (see <see cref="Updater"/>). On the main menu the game shows once per
/// build what's in it, with UPDATE NOW under it, and pressing UPDATE says there how it's going (Main.PatchNotes.cs). When riffover.com says this build is too old (Deprecation / Sunset headers, read by
/// <see cref="ServerSupport"/>) or the manifest's minimumBuild is past it, the game says which build to get to, more
/// firmly once the sunset date has passed. It never stops anyone playing.
/// </summary>
public partial class Main
{
    private static readonly BuildInfo ThisBuild = BuildInfo.Load();
    private Updater _updater = null!;
    private UpdateState _updateSeen = UpdateState.Idle;
    private int _updateAsked;
    private SupportNotice? _supportSeen;
    private bool _minimumSeen;

    private void StartUpdater()
    {
        _updater = new Updater(ThisBuild, SteamUpdates);
        GD.Print($"[update] Riffover {ThisBuild.Label}{(ThisBuild.Commit.Length > 0 ? $" ({ThisBuild.Commit})" : "")}, updates {(_updater.Enabled ? "on" : SteamUpdates ? "from Steam" : "off (local build)")}");
    }

    private void TickUpdater()
    {
        _updater.Tick();
        TickSupport();
        var state = _updater.State;
        if (state != _updateSeen)
        {
            _updateSeen = state;
            if (state == UpdateState.Available && _updater.Latest is { } m && !Needed && _phase != Phase.Menu) // there, the notes say it
            {
                Toast("Update available", $"Pre-alpha build #{m.Build} is out. Choose UPDATE on the main menu.");
            }
        }

        // Once per build, on the main menu with nothing else asked: what's in it, and UPDATE (Main.PatchNotes.cs).
        if (state == UpdateState.Available && NewerBuild is { } latest && latest.Build != _updateAsked && _phase == Phase.Menu && Asking == null && _notes == null && !ShotRequested)
        {
            _updateAsked = latest.Build;
            OpenNotes(latest.Build);
        }
    }

    // --- Old builds ----------------------------------------------------------------------------------------------

    /// <summary>The build riffover.com or the manifest says to get to, when this one is older; else null.</summary>
    private static int? NeededBuildFor(int thisBuild, int fromServer, int fromManifest)
    {
        var need = Math.Max(fromServer, fromManifest);
        return thisBuild > 0 && need > thisBuild ? need : null;
    }

    private int? NeededBuild => ThisBuild.IsDev ? NeededBuildFor(ThisBuild.Build, ServerSupport.Notice?.MinimumBuild ?? 0, _updater.MinimumBuild) : null;

    private bool Needed => NeededBuild != null;

    private bool PastSunset => ServerSupport.Notice?.PastSunset(DateTimeOffset.UtcNow) == true;

    /// <summary>" (from 1 March)", " (this build's online features may stop working)" or "".</summary>
    private static string SunsetPhrase => ServerSupport.Notice?.Sunset is not { } s ? ""
        : s <= DateTimeOffset.UtcNow ? " (online features on this build may stop working)"
        : $" (this build may stop working online after {s.ToString("d MMMM", CultureInfo.InvariantCulture)})";

    /// <summary>Says once per launch, and again when the notice changes, that this build is too old for the servers.</summary>
    private void TickSupport()
    {
        var notice = ServerSupport.Notice; // set on HTTP threads; only read here, on the main thread
        var fromManifest = _updater.MinimumBuild > ThisBuild.Build && ThisBuild.IsDev;
        // Deprecation's date can differ between responses (riffover.com sends "now" when it has none set, and cached
        // answers are older); only a new build to get to, or a new sunset, is worth saying again.
        if ((notice == null ? _supportSeen == null : notice.SaysTheSameAs(_supportSeen)) && (_minimumSeen || !fromManifest))
        {
            return;
        }

        _supportSeen = notice;
        _minimumSeen |= fromManifest;
        if (NeededBuild is not { } need)
        {
            return;
        }

        GD.Print($"[update] this build is older than the servers want (need #{need}; sunset {notice?.Sunset?.ToString("u") ?? "none"})");
        Toast(PastSunset ? "Update needed" : "Update soon",
            $"Riffover's servers need build #{need} or newer{SunsetPhrase}. {(SteamUpdates ? "Close the game and update it in Steam." : "Choose UPDATE on the main menu.")} Your songs play either way.");
    }

    /// <summary>The UPDATE entry, or null when there's nothing to update to.</summary>
    private MenuEntry? UpdateEntry()
    {
        var m = _updater.Latest;
        switch (_updater.State)
        {
            case UpdateState.Available when m != null:
                return Updater.CanInstallInPlace
                    ? new MenuEntry("update", new MenuItem("UPDATE", Needed ? $"#{m.Build} · NEEDED" : $"BUILD #{m.Build}",
                        $"Downloads pre-alpha build #{m.Build}, installs it and restarts Riffover. Your songs, scores and settings stay."),
                        StartUpdate)
                    : new MenuEntry("update", new MenuItem("UPDATE", Needed ? $"#{m.Build} · NEEDED" : $"BUILD #{m.Build}",
                        OS.HasFeature("windows")
                            ? "A newer pre-alpha build is out. This copy wasn't set up with the installer, so it can't update itself: get the new one at riffover.com/download."
                            : "A newer pre-alpha build is out: get it at riffover.com/download. Your songs, scores and settings stay."),
                        StartUpdate);
            case UpdateState.Downloading or UpdateState.Verifying:
                return new MenuEntry("update", new MenuItem("UPDATE", $"{_updater.Progress * 100:0}%", "Downloading the new build…", Enabled: false));
            case UpdateState.Installing:
                return new MenuEntry("update", new MenuItem("UPDATE", "INSTALLING", "Installing. Riffover closes now and starts again on the new build.", Enabled: false));
            case UpdateState.Failed:
                return new MenuEntry("update", new MenuItem("UPDATE", "RETRY",
                    $"The update didn't work ({_updater.Error}). Try again, or get the new build at riffover.com/download."),
                    StartUpdate);
            default:
                // No newer build in the manifest yet, but the servers want one: say so, and where to look.
                return SteamUpdates
                    ? NeededBuild is { } wanted
                        ? new MenuEntry("update", new MenuItem("UPDATE", "NEEDED",
                            $"Riffover's servers need build #{wanted} or newer{SunsetPhrase}. Close the game and update it in Steam. Your songs play either way.", Enabled: false))
                        : null
                    : NeededBuild is { } need
                    ? new MenuEntry("update", new MenuItem("UPDATE", "NEEDED",
                        $"Riffover's servers need build #{need} or newer{SunsetPhrase}. Get it at riffover.com/download. Your songs play either way."),
                        () => OS.ShellOpen(ServerSupport.Notice?.Successor is { Length: > 0 } s && s.StartsWith("https://www.riffover.com/", StringComparison.Ordinal) ? s : Updater.DownloadPage))
                    : null;
        }
    }

    /// <summary>"PRE-ALPHA BUILD #42 · UNSTABLE" on dev builds; nothing on local ones.</summary>
    private static string BuildBadge => ThisBuild.IsDev ? $"PRE-ALPHA BUILD #{ThisBuild.Build}  ·  UNSTABLE" : "";
}
