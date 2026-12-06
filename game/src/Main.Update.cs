using Godot;
using Riffover.UI;
using Riffover.Update;

namespace Riffover;

/// <summary>
/// Development builds: the build label on the title screen, and the UPDATE entry on the main menu
/// when CI has published a newer build (see <see cref="Updater"/>).
/// </summary>
public partial class Main
{
    private static readonly BuildInfo ThisBuild = BuildInfo.Load();
    private Updater _updater = null!;
    private UpdateState _updateSeen = UpdateState.Idle;

    private void StartUpdater()
    {
        _updater = new Updater(ThisBuild);
        GD.Print($"[update] Riffover {ThisBuild.Label}{(ThisBuild.Commit.Length > 0 ? $" ({ThisBuild.Commit})" : "")}, updates {(_updater.Enabled ? "on" : "off (local build)")}");
    }

    private void TickUpdater()
    {
        _updater.Tick();
        var state = _updater.State;
        if (state == _updateSeen)
        {
            return;
        }

        _updateSeen = state;
        if (state == UpdateState.Available && _updater.Latest is { } m)
        {
            Toast("Update available", $"Pre-alpha build #{m.Build} is out. Choose UPDATE on the main menu.");
        }
    }

    /// <summary>The UPDATE entry, or null when there's nothing to update to.</summary>
    private MenuEntry? UpdateEntry()
    {
        var m = _updater.Latest;
        switch (_updater.State)
        {
            case UpdateState.Available when m != null:
                return Updater.CanInstallInPlace
                    ? new MenuEntry("update", new MenuItem("UPDATE", $"BUILD #{m.Build}",
                        $"Downloads pre-alpha build #{m.Build}, installs it and restarts Riffover. Your songs, scores and settings stay."),
                        () => _updater.Install(() => GetTree().Quit()))
                    : new MenuEntry("update", new MenuItem("UPDATE", $"BUILD #{m.Build}",
                        OS.HasFeature("windows")
                            ? "A newer pre-alpha build is out. This copy wasn't set up with the installer, so it can't update itself: get the new one at riffover.com/download."
                            : "A newer pre-alpha build is out: get it at riffover.com/download. Your songs, scores and settings stay."),
                        () => OS.ShellOpen(Updater.DownloadPage));
            case UpdateState.Downloading:
                return new MenuEntry("update", new MenuItem("UPDATE", $"{_updater.Progress * 100:0}%", "Downloading the new build…", Enabled: false));
            case UpdateState.Installing:
                return new MenuEntry("update", new MenuItem("UPDATE", "INSTALLING", "Installing. Riffover closes now and starts again on the new build.", Enabled: false));
            case UpdateState.Failed:
                return new MenuEntry("update", new MenuItem("UPDATE", "RETRY",
                    $"The update didn't work ({_updater.Error}). Try again, or get the new build at riffover.com/download."),
                    () => _updater.Install(() => GetTree().Quit()));
            default:
                return null;
        }
    }

    /// <summary>"PRE-ALPHA BUILD #42 · UNSTABLE" on dev builds; nothing on local ones.</summary>
    private static string BuildBadge => ThisBuild.IsDev ? $"PRE-ALPHA BUILD #{ThisBuild.Build}  ·  UNSTABLE" : "";
}
