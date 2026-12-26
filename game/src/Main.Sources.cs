using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Riffover.Explore;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Settings → EXPLORE SOURCES: the sources Explore asks (docs/search-protocol.md). Riffover's own is preinstalled;
/// it can be turned off and back on, never removed. Others are added by typing or pasting their address
/// (a local address here counts as explicitly local), or from a riffover://add-source link, which can't add
/// local ones. Either way the source's manifest is read first and a confirm shows its name, description and
/// policies; nothing is added without Enter on that confirm. Saved in settings.json ("sources").
/// </summary>
public partial class Main
{
    private enum SettingsPage
    {
        Main,
        Sources,
        Account,
        Graphics,
        Friends,
        Report, // Main.Report.cs
        PatchNotes, // Main.PatchNotes.cs
    }

    private SettingsPage _settingsPage = SettingsPage.Main;
    private bool _sourceTyping;
    private string _sourceInput = "";

    /// <summary>The source whose own page is open (its URL), or null for the list.</summary>
    private string? _sourceOpen;

    /// <summary>A source being checked before the confirm (its manifest on the way).</summary>
    private (SourceConfig Config, Task<SourceManifest> Probe, bool FromLink)? _addProbe;

    /// <summary>A checked source waiting for the player's Enter.</summary>
    private (SourceConfig Config, SourceManifest Manifest, bool FromLink)? _addConfirm;

    private void EnterSettings()
    {
        _phase = Phase.Settings;
        _settingsPage = SettingsPage.Main;
        _settingsSection = null;
    }

    /// <summary>The sources page was opened from EXPLORE (F4), so BACK returns there.</summary>
    private bool _sourcesFromExplore;

    /// <summary>EXPLORE → F4: add or manage sources without a trip through Settings.</summary>
    private void OpenSourcesFromExplore()
    {
        _crowd.MenuConfirm();
        EnterSourcesPage();
        _sourcesFromExplore = true;
    }

    private void EnterSourcesPage()
    {
        _sourcesFromExplore = false;
        _phase = Phase.Settings;
        _settingsPage = SettingsPage.Sources;
        _menuSel.Remove(Phase.Settings);
        _sourceTyping = false;
        _sourceOpen = null;
        _hub.RefreshBrowse();
    }

    /// <summary>The SOURCES row on the main settings page.</summary>
    private MenuEntry SourcesEntry()
    {
        var on = _settings.Sources.Count(s => s.Enabled);
        return new MenuEntry("sources", new MenuItem("EXPLORE SOURCES", $"{on} ON",
            "Where EXPLORE finds songs and charts. Riffover's own source comes with the game; add others by their address here, or press F4 in EXPLORE."), EnterSourcesPage);
    }

    private List<MenuEntry> SourcesMenu()
    {
        var list = new List<MenuEntry>();
        if (_addConfirm is { } c)
        {
            var m = c.Manifest;
            var policies = string.Join(" · ", new[] { m.Terms.Length > 0 ? $"Terms: {m.Terms}" : "", m.ContentPolicy.Length > 0 ? $"Content policy: {m.ContentPolicy}" : "" }.Where(x => x.Length > 0));
            list.Add(new MenuEntry("confirm", new MenuItem($"ADD {m.Name.ToUpperInvariant()}?", c.Config.Local ? "LOCAL · ENTER TO ADD" : "ENTER TO ADD",
                $"{c.Config.Url}. {(m.Description.Length > 0 ? m.Description + " " : "")}{(policies.Length > 0 ? policies + ". " : "")}Riffover doesn't check or vouch for other sources: what they offer is theirs, under their terms."),
                ConfirmAddSource));
            list.Add(new MenuEntry("cancel", new MenuItem("DON'T ADD IT", "", "Nothing is added."), CancelAddSource));
        }
        else if (_sourceOpen != null && _settings.Sources.FirstOrDefault(x => x.Url == _sourceOpen) is { } open)
        {
            return SourcePage(open);
        }

        foreach (var s in _settings.Sources)
        {
            var status = _hub.StatusOf(s.Official && _officialOverride != null ? _officialOverride : s.Url);
            var name = (status?.Name ?? s.Name).ToUpperInvariant();
            var url = s.Url;
            list.Add(new MenuEntry("src:" + s.Key, new MenuItem(s.Official ? $"{name} (OFFICIAL)" : name, SourceState(s, status),
                SourceAbout(s, status) + (s.Official ? " Enter to turn it off or on." : " Enter to turn it off or on, or remove it.")),
                () => OpenSource(url)));
        }

        list.AddRange(FollowingEntries());

        if (_settings.Sources.FirstOrDefault(s => s.Official) is { Enabled: false })
        {
            list.Add(new MenuEntry("restore", new MenuItem("RESTORE RIFFOVER'S SOURCE", "", "Turns Riffover's own listings back on."), () => ToggleSource(SourceList.OfficialUrl)));
        }

        var typing = _sourceTyping ? $"{_sourceInput}{((int)(Now * 2) % 2 == 0 ? "_" : " ")}" : _addProbe != null ? "CHECKING…" : "TYPE OR PASTE…";
        list.Add(new MenuEntry("add", new MenuItem("ADD A SOURCE", SourceProtocol.Clip(typing, 44),
            _sourceTyping
                ? "Type or paste (Ctrl+V) the source's address or a friend's share code (like 3DCH-MPMW), then Enter. Esc cancels."
                : "Enter, then type or paste a source's address (https) or a friend's share code. With a guitar, open the source's riffover://add-source link instead; the game asks before adding it."),
            StartOrSubmitSourceInput));
        list.Add(new MenuEntry("proxy", new MenuItem("LOCAL PROXY", _settings.AllowLocalProxy ? "ALLOWED" : "BLOCKED",
            _settings.AllowLocalProxy
                ? "EXPLORE may go through your system proxy even though it's on this PC or your network. Sources' own links still can't point at local addresses."
                : "Office networks and VPN tools often send web traffic through a proxy on your own network. EXPLORE never connects to local addresses, so a source can't reach devices on your network; if EXPLORE can't reach anything at work or behind a VPN tool, allow your proxy here.",
            Adjustable: true), ToggleLocalProxy, _ => ToggleLocalProxy()));
        list.Add(new MenuEntry("back", new MenuItem("BACK"), () => SourcesBack()));
        return list;
    }

    private static string SourceState(SourceConfig s, SourceStatus? status) =>
        (!s.Enabled ? "OFF"
            : status is { Health: SourceHealth.Unreachable, Offline: true } ? $"ON · OFFLINE · {SongShare.Seen(status.LastSeen, DateTime.UtcNow)}"
            : status?.Health == SourceHealth.Unreachable ? "ON · UNREACHABLE"
            : status?.Health == SourceHealth.Ok ? "ON · OK" : "ON") + (s.Local ? " · LOCAL" : "");

    private static string SourceAbout(SourceConfig s, SourceStatus? status) =>
        (s.Official ? "Riffover's own listings: the free song catalog and reviewed community charts." : $"{s.Url}.")
        + (status?.Health == SourceHealth.Unreachable && status.Error.Length > 0 ? $" Last error: {status.Error}." : "");

    private void OpenSource(string url)
    {
        _sourceOpen = url;
        _menuSel.Remove(Phase.Settings);
    }

    /// <summary>One source's page: turn it on or off, remove it (it asks first; never Riffover's own), back to the list.</summary>
    private List<MenuEntry> SourcePage(SourceConfig s)
    {
        var status = _hub.StatusOf(s.Official && _officialOverride != null ? _officialOverride : s.Url);
        var name = (status?.Name ?? s.Name).ToUpperInvariant();
        var url = s.Url;
        var list = new List<MenuEntry>
        {
            new("toggle", new MenuItem(s.Enabled ? $"TURN OFF {name}" : $"TURN ON {name}", SourceState(s, status),
                SourceAbout(s, status) + (s.Enabled ? " EXPLORE asks it while it's on." : " EXPLORE won't ask it until you turn it back on.")),
                () => ToggleSource(url)),
        };
        if (!s.Official)
        {
            list.Add(new MenuEntry("remove", new MenuItem("REMOVE", "",
                "Takes it off your list. Songs and charts you got from it stay in your setlist; add it again any time by its address. Riffover asks first."),
                () => AskFirst(new ConfirmQuestion($"REMOVE {ConfirmQuestion.Quote(status?.Name ?? s.Name)}?",
                        "It comes off your sources, and EXPLORE stops asking it. Songs and charts you got from it stay in your setlist, with your scores.",
                        "REMOVE", "Add it again any time by its address.", "Explore sources"),
                    () => RemoveSource(url))));
        }

        list.Add(new MenuEntry("back", new MenuItem("BACK"), () => SourcesBack()));
        return list;
    }

    private void ToggleLocalProxy()
    {
        _settings.AllowLocalProxy = !_settings.AllowLocalProxy;
        _settings.Save();
        _hub.RefreshBrowse();
        Toast(_settings.AllowLocalProxy ? "Local proxy allowed" : "Local proxy blocked", _settings.AllowLocalProxy
            ? "EXPLORE can now go through your system proxy."
            : "EXPLORE won't connect to a proxy on your network.");
    }

    private void ToggleSource(string url)
    {
        var s = _settings.Sources.FirstOrDefault(x => x.Url == url);
        if (s == null)
        {
            return;
        }

        s.Enabled = !s.Enabled;
        SourcesChanged();
        Toast(s.Enabled ? $"{s.Name} is on" : $"{s.Name} is off", s.Official && !s.Enabled
            ? "EXPLORE won't ask Riffover's listings. Turn them back on here any time."
            : s.Enabled ? "EXPLORE asks it again." : "EXPLORE won't ask it until you turn it back on.");
    }

    private void RemoveSource(string url)
    {
        var s = _settings.Sources.FirstOrDefault(x => x.Url == url);
        if (s == null || s.Official)
        {
            return;
        }

        SourceList.Remove(_settings.Sources, url);
        SourcesChanged();
        _sourceOpen = null;
        _menuSel.Remove(Phase.Settings);
        Toast($"Removed {s.Name}", "Songs and charts you got from it stay in your setlist.");
    }

    private void StartOrSubmitSourceInput()
    {
        if (_addProbe != null)
        {
            return;
        }

        if (!_sourceTyping)
        {
            _sourceTyping = true;
            _sourceInput = "";
            return;
        }

        // A friend's share code: their share on Riffover's relay.
        if (ShareUrlFromCode(_sourceInput, out var code) is { } shareUrl)
        {
            _sourceTyping = false;
            if (code == _songServer.Code)
            {
                _crowd.MenuBack();
                Toast("That's your own code", "Give it to friends: they add it here on their PC.");
                return;
            }

            SourceUrl.TryNormalize(shareUrl, allowLocal: true, out var normalized, out var isLocal, out _);
            BeginAddSource(normalized.Length > 0 ? normalized : shareUrl, isLocal, fromLink: false);
            return;
        }

        if (!SourceUrl.TryNormalize(_sourceInput, allowLocal: true, out var url, out var local, out var error))
        {
            _crowd.MenuBack();
            Toast("That address doesn't work", error);
            return;
        }

        _sourceTyping = false;
        BeginAddSource(url, local, fromLink: false);
    }

    /// <summary>Reads the source's manifest; the confirm shows when it arrives.</summary>
    private void BeginAddSource(string url, bool local, bool fromLink)
    {
        if (_settings.Sources.Any(s => s.Url == url))
        {
            Toast("You already have that source", url);
            return;
        }

        var config = new SourceConfig { Url = url, Local = local, Enabled = true };
        _addConfirm = null;
        _addProbe = (config, _hub.ProbeAsync(config, CancellationToken.None), fromLink);
        Toast("Checking the source…", url);
    }

    private void TickAddSource()
    {
        if (_addProbe is not { Probe.IsCompleted: true } p)
        {
            return;
        }

        _addProbe = null;
        if (p.Probe.IsCompletedSuccessfully)
        {
            p.Config.Name = p.Probe.Result.Name;
            _addConfirm = (p.Config, p.Probe.Result, p.FromLink);
            _menuSel[Phase.Settings] = "confirm";
            Toast($"Add {p.Probe.Result.Name}?", "Check its details, then press Enter to add it, or Esc.");
        }
        else if (!OfferOfflineShare(p.Config, p.Probe.Exception))
        {
            var why = p.Probe.Exception?.GetBaseException().Message ?? "it didn't answer";
            Toast("Couldn't add that source", $"{p.Config.Url}: {why}.");
        }
    }

    private void ConfirmAddSource()
    {
        if (_addConfirm is not { } c)
        {
            return;
        }

        _addConfirm = null;
        if (!SourceList.TryAdd(_settings.Sources, c.Config.Url, c.Manifest.Name, c.Config.Local, out var error))
        {
            Toast("Couldn't add that source", error);
            return;
        }

        SourcesChanged();
        _menuSel[Phase.Settings] = "src:" + c.Config.Key;
        Toast($"Added {c.Manifest.Name}", "Its songs and charts show in EXPLORE, marked with its name.");
    }

    private void CancelAddSource()
    {
        _addConfirm = null;
        _menuSel.Remove(Phase.Settings);
        Toast("Not added", "");
    }

    /// <summary>Esc on the sources page: stop typing, then drop a confirm, then back to settings.</summary>
    private void SourcesBack()
    {
        _crowd.MenuBack();
        if (_sourceTyping)
        {
            _sourceTyping = false;
            return;
        }

        if (_addConfirm != null)
        {
            CancelAddSource();
            return;
        }

        if (_sourceOpen is { } open)
        {
            _sourceOpen = null;
            var key = _settings.Sources.FirstOrDefault(x => x.Url == open)?.Key;
            if (key != null)
            {
                _menuSel[Phase.Settings] = "src:" + key;
            }

            return;
        }

        _settingsPage = SettingsPage.Main;
        _menuSel[Phase.Settings] = "sources";
        if (_sourcesFromExplore)
        {
            _sourcesFromExplore = false;
            _phase = Phase.Explore;
            _hub.RefreshBrowse();
        }
    }

    /// <summary>Typing an address on the sources page. True when the key was used.</summary>
    private bool HandleSourceTyping(InputEventKey key)
    {
        if (_phase != Phase.Settings || _settingsPage != SettingsPage.Sources || !_sourceTyping)
        {
            return false;
        }

        switch (key.PhysicalKeycode)
        {
            case Key.Enter or Key.KpEnter when !key.Echo:
                StartOrSubmitSourceInput();
                return true;
            case Key.Escape when !key.Echo:
                SourcesBack();
                return true;
            case Key.Backspace:
                if (_sourceInput.Length > 0)
                {
                    _sourceInput = Game.Typed.Erase(_sourceInput);
                }

                return true;
            case Key.V when key.CtrlPressed || key.MetaPressed:
                _sourceInput = (_sourceInput + DisplayServer.ClipboardGet().Trim()).Replace("\r", "").Replace("\n", "");
                if (_sourceInput.Length > SourceUrl.MaxLength)
                {
                    _sourceInput = _sourceInput[..SourceUrl.MaxLength];
                }

                return true;
        }

        if (key.Unicode >= 32 && key.Unicode < 127 && !key.CtrlPressed && !key.AltPressed && _sourceInput.Length < SourceUrl.MaxLength)
        {
            _sourceInput += (char)key.Unicode;
            return true;
        }

        return key.PhysicalKeycode is Key.Up or Key.Down or Key.Left or Key.Right;
    }

    /// <summary>A riffover://add-source link: the sources page, with the confirm once the manifest is read.</summary>
    private void OpenAddSourceLink(string url)
    {
        EnterSourcesPage();
        BeginAddSource(url, local: false, fromLink: true);
    }
}
