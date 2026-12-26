using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Riffover.Catalog;
using Riffover.Platform;
using Riffover.UI;
using HttpClient = System.Net.Http.HttpClient;

namespace Riffover;

/// <summary>
/// "Open in Riffover" links from Riffover Explore on the website:
///   riffover://song/&lt;catalog id&gt;         a free catalog song
///   riffover://community/&lt;submission id&gt; an approved community upload
///   riffover://room/&lt;code&gt;                a friend's online room (PLAY ONLINE, joined straight away)
///
/// Windows starts the game with the link as an argument (the installer registers riffover:// for the
/// user, and an exported game re-registers itself at startup if the keys are missing or point at another
/// exe, so portable copies work too). If a copy is already running, the new one hands the link over
/// (<see cref="SingleInstance"/>) and quits; the running one comes to the front.
///
/// A link only ever opens the song in EXPLORE's FREE SONGS tab with a confirm on its card:
/// nothing downloads until the player presses Download. Community songs are fetched from the website as
/// a source-protocol Song (<see cref="SourceSong"/>), checked, and installed like catalog songs (size and
/// SHA-256 of every file).
/// </summary>
public partial class Main
{
    private SingleInstance? _linkServer;
    private DeepLink? _pendingLink;
    private Task<(CatalogSong? Song, string Error)>? _linkFetch;
    private string _linkConfirmId = "";
    private bool _linkWaitToasted;
    private string _site = SourceSong.DefaultSite;
    private bool _siteIsLocal;

    /// <summary>Community songs from riffover.com, read for old-build notices like every other API call (ServerSupport).</summary>
    private static readonly HttpClient LinkHttp = new(new Online.ServerSupportHandler(new System.Net.Http.HttpClientHandler())) { Timeout = TimeSpan.FromSeconds(15) };

    private static string[] AllCmdlineArgs() => OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs()).ToArray();

    /// <summary>
    /// First thing at startup: a link on the command line while another copy runs goes to that copy, and
    /// this one quits (true). Otherwise the link waits for this copy to finish starting.
    /// </summary>
    private bool ForwardDeepLink()
    {
        var args = AllCmdlineArgs();
        if (args.Any(a => a.StartsWith("--shot=", StringComparison.Ordinal)))
        {
            return false;
        }

        var link = DeepLink.FindIn(args);
        if (link == null)
        {
            return false;
        }

        if (SingleInstance.TrySend(link))
        {
            GD.Print($"[link] handed {link} to the running copy");
            SetProcess(false);
            SetProcessInput(false);
            GetTree().Quit();
            return true;
        }

        GD.Print($"[link] opening {link}");
        _pendingLink = link;
        return false;
    }

    /// <summary>After startup: listen for links from later copies, and make sure riffover:// opens this game.</summary>
    private void InitDeepLinks()
    {
        var args = AllCmdlineArgs();
        if (args.Any(a => a.StartsWith("--shot=", StringComparison.Ordinal)))
        {
            return;
        }

        // Testing against a local copy of the website: --site=http://localhost:3101 (not in exported builds).
        if (!OS.HasFeature("template") && args.FirstOrDefault(a => a.StartsWith("--site=", StringComparison.Ordinal)) is { } site
            && Uri.TryCreate(site["--site=".Length..], UriKind.Absolute, out var u) && (u.Scheme == "https" || (u.Scheme == "http" && u.IsLoopback)))
        {
            _site = u.GetLeftPart(UriPartial.Authority);
            _siteIsLocal = u.Scheme == "http";
            GD.Print($"[link] community songs from {_site}");
        }

        // Two copies on one PC in a room (testing): --room=open, --room=CODE, --room=lan (host on this network) or --room=lan-join, past the one-copy handoff (not in exported builds).
        if (!OS.HasFeature("template") && args.FirstOrDefault(a => a.StartsWith("--room=", StringComparison.Ordinal)) is { } room)
        {
            var code = room["--room=".Length..];
            if (code is "lan" or "lan-join")
            {
                _devLan = code; // Main.Lan.cs: host a room on this network, or join the first one found
            }
            else
            {
                _pendingLink = new DeepLink(DeepLinkKind.Room, code == "open" ? "" : new string(code.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray()));
            }
        }

        _catalog.RefetchLinked = RefetchCommunityAsync;
        _linkServer = SingleInstance.Listen(log: msg => GD.Print(msg));

        // Exported builds only: from the editor, the "exe" is Godot itself.
        if (OS.HasFeature("template"))
        {
            var exe = OS.GetExecutablePath();
            exe = OperatingSystem.IsWindows() ? exe.Replace('/', '\\') : exe; // Linux and macOS paths keep their slashes
            GD.Print($"[link] riffover:// {UrlProtocol.EnsureRegistered(exe)} ({exe})");
        }
    }

    private void DisposeDeepLinks() => _linkServer?.Dispose();

    /// <summary>Per frame: links from other copies, and opening the pending one once the game can show it.</summary>
    private void TickDeepLinks()
    {
        while (_linkServer != null && _linkServer.TryTake(out var incoming))
        {
            GD.Print($"[link] received {incoming}");
            _pendingLink = incoming;
            _linkFetch = null;
            _linkWaitToasted = false;
            BringWindowToFront();
        }

        if (_linkConfirmId.Length > 0 && (_phase != Phase.Explore || SelectedFreeSong?.Id != _linkConfirmId
                || _catalog.Installed.ContainsKey(_linkConfirmId) || _catalog.DownloadingId == _linkConfirmId || _catalog.IsQueued(_linkConfirmId)))
        {
            _linkConfirmId = "";
        }

        if (_pendingLink is not { } link)
        {
            return;
        }

        // Never interrupt a song (or a learn): the link waits for the menus.
        if (_phase is not (Phase.Menu or Phase.Studio or Phase.Setlist or Phase.Part or Phase.Explore or Phase.Settings or Phase.Results or Phase.Room or Phase.Tour))
        {
            if (!_linkWaitToasted && _phase is Phase.Playing or Phase.Intro or Phase.Paused)
            {
                _linkWaitToasted = true;
                Toast("Link received", link.Kind == DeepLinkKind.Room ? "It opens the room after this song." : "It opens in EXPLORE after this song.");
            }

            return;
        }

        if (link.Kind == DeepLinkKind.Room)
        {
            _pendingLink = null;
            OpenRoomLink(link.Id);
            return;
        }

        if (link.Kind == DeepLinkKind.AddSource)
        {
            _pendingLink = null;
            OpenAddSourceLink(link.Id);
            return;
        }

        if (link.Kind == DeepLinkKind.Song)
        {
            var song = _catalog.AllSongs().FirstOrDefault(s => s.Id == link.Id);
            if (song == null && _catalog.Status == CatalogStatus.Loading)
            {
                _catalog.Refresh();
                return; // the song list is still on its way
            }

            _pendingLink = null;
            if (song == null)
            {
                _catalog.Refresh(force: true);
                Toast(_catalog.Status == CatalogStatus.Failed ? "Riffover is unreachable" : "Couldn't find that song", _catalog.Status == CatalogStatus.Failed
                    ? "Riffover's listings can't be reached right now, so this link can't open. Everything else still works; open the link again later."
                    : "It isn't in the free song list (any more). Try the link again later.");
                return;
            }

            OpenLinkedSong(song, community: false);
            return;
        }

        _linkFetch ??= FetchCommunityAsync(link, CancellationToken.None);
        if (!_linkFetch.IsCompleted)
        {
            return;
        }

        var (fetched, error) = _linkFetch.Result;
        _linkFetch = null;
        _pendingLink = null;
        if (fetched == null)
        {
            Toast("Couldn't open that song", error);
            return;
        }

        _catalog.AddLinked(fetched);
        OpenLinkedSong(fetched, community: true);
    }

    /// <summary>Show the song in FREE SONGS, selected, with the download confirm on its card.</summary>
    private void OpenLinkedSong(CatalogSong song, bool community)
    {
        if (_phase != Phase.Explore)
        {
            EnterExplore();
        }
        else
        {
            ExploreSetTab(TabCatalog);
            ExploreSetQuery("");
        }

        var i = FreeSongs.FindIndex(s => s.Id == song.Id);
        if (i < 0)
        {
            Toast("Couldn't open that song", "It didn't make it into the song list.");
            return;
        }

        ExploreNav(i - _exploreIndex);
        _crowd.MenuConfirm();
        if (_catalog.Installed.ContainsKey(song.Id))
        {
            Toast($"“{Short(song.Title)}” is already downloaded", "It's in your setlist. Press Enter to play it.");
            return;
        }

        _linkConfirmId = song.Id;
        Toast(community ? "Opened a community song" : "Opened a free song", "Check the details, then press Enter to download it.");
    }

    /// <summary>The selected song's card, turned into the confirm while it's the song a link opened.</summary>
    private ExploreDetail LinkConfirmDetail(CatalogSong s, ExploreDetail detail)
    {
        if (_linkConfirmId != s.Id || _catalog.Installed.ContainsKey(s.Id) || _catalog.DownloadingId == s.Id || _catalog.IsQueued(s.Id))
        {
            return detail;
        }

        var community = s.Id.StartsWith(DeepLink.CommunityPrefix, StringComparison.Ordinal);
        var license = s.License.Name.Length > 0 ? s.License.Name : s.License.Id;
        var keep = s.License.FreeToKeep ? $"\n{s.License.KeepBadge.ToUpperInvariant()} · {s.License.Url}" : "";
        return detail with
        {
            PartLines = community
                ? new[]
                {
                    $"CHART   by {s.ChartAuthor} (notes.mid)",
                    $"AUDIO   backing track{(s.Files.ContainsKey(CatalogSong.GuitarFile) ? " + guitar stem" : "")}",
                }
                : detail.PartLines,
            Eyebrow = community ?"Community song · opened from a link" : "Free song · opened from a link",
            Match = $"Download “{s.Title}” by {s.Artist}, {SongInstall.FormatSize(s.TotalSize)}, {license}? Press Enter to download it, Esc to go back.{keep}",
            Footer = community
                ? $"Shared by {s.ChartAuthor} and reviewed before it was listed on riffover.com. Every file is checked before it's installed."
                : detail.Footer,
        };
    }

    private void BringWindowToFront()
    {
        if (DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Minimized)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        }

        DisplayServer.WindowMoveToForeground();
        GetWindow().GrabFocus();
    }

    private async Task<(CatalogSong? Song, string Error)> FetchCommunityAsync(DeepLink link, CancellationToken token)
    {
        try
        {
            return (await FetchCommunitySongAsync(link, token), "");
        }
        catch (HttpRequestStatusException ex) when (ex.Status == HttpStatusCode.NotFound)
        {
            return (null, "It isn't listed on Riffover Explore (any more).");
        }
        catch (InvalidDataException ex)
        {
            GD.PrintErr($"[link] {link}: {ex.Message}");
            return (null, $"Riffover can't install it: {ex.Message}.");
        }
        catch (Exception ex)
        {
            GD.PrintErr($"[link] {link}: {ex.Message}");
            return (null, "Riffover's listings can't be reached right now, so this link can't open. Everything else still works; open the link again later.");
        }
    }

    private async Task<CatalogSong> FetchCommunitySongAsync(DeepLink link, CancellationToken token)
    {
        using var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, SourceSong.CommunityUrl(_site, link.Id));
        request.Headers.UserAgent.ParseAdd($"Riffover/{ThisBuild.Label}");
        request.Headers.Accept.ParseAdd("application/json");
        using var response = await LinkHttp.SendAsync(request, System.Net.Http.HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestStatusException(response.StatusCode);
        }

        await using var body = await response.Content.ReadAsStreamAsync(token);
        using var reader = new StreamReader(body);
        var buffer = new char[64 * 1024];
        var read = await reader.ReadBlockAsync(buffer, token);
        if (read == buffer.Length)
        {
            throw new InvalidDataException("the song's details are too large");
        }

        return SourceSong.Parse(new string(buffer, 0, read), link, _siteIsLocal);
    }

    /// <summary>Fresh signed URLs for a community song whose download starts a while after it was opened.</summary>
    private Task<CatalogSong> RefetchCommunityAsync(CatalogSong song, CancellationToken token)
    {
        if (!song.Id.StartsWith(DeepLink.CommunityPrefix, StringComparison.Ordinal) || song.Files.Values.Any(f => f.Url?.Contains("/files/", StringComparison.Ordinal) == true))
        {
            // Songs from Explore's sources: their links don't expire (Riffover's own source links a redirect that signs on each use).
            return Task.FromResult(song);
        }

        var id = song.Id[DeepLink.CommunityPrefix.Length..];
        return DeepLink.TryParse($"{DeepLink.Scheme}://community/{id}", out var link)
            ? FetchCommunitySongAsync(link, token)
            : Task.FromException<CatalogSong>(new InvalidDataException("not a community song"));
    }

    private sealed class HttpRequestStatusException(HttpStatusCode status) : Exception($"HTTP {(int)status}")
    {
        public HttpStatusCode Status { get; } = status;
    }
}
