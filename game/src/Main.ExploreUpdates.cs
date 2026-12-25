using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;
using Riffover.Explore;

namespace Riffover;

/// <summary>
/// UPDATE AVAILABLE for charts got from EXPLORE: when whoever published a chart puts out a newer version (STUDIO's
/// PUBLISH updates its listing in place), the game says so and gets it on request. An install remembers the sha256 of
/// the chart it got (<see cref="InstallRecord.ChartSha256"/>); the same listing with a different chart is an update.
///
/// Two ways to know: a result on screen in EXPLORE is compared as it is, and every half hour (and on opening EXPLORE)
/// the game asks each source for just the listings it installed (/songs?ids=…). That check runs in the background, one
/// source at a time; a source that can't be reached is skipped and keeps its last answer, so nothing ever waits on it.
/// </summary>
public partial class Main
{
    /// <summary>The newest result seen for each install that has an update waiting, by install id.</summary>
    private readonly Dictionary<string, Offer> _latestForInstall = new();

    private Task? _updateCheck;
    private double _updateCheckAt = 20; // a little after starting, then every half hour

    private const double UpdateCheckEverySec = 30 * 60;

    /// <summary>Installs that can tell an update: song folders from a source whose chart sha256 was kept.</summary>
    private IEnumerable<InstallRecord> CheckableInstalls => _installs.All.Where(r => r.ChartSha256.Length > 0 && r.ResultId.Length > 0);

    private void TickExploreUpdates()
    {
        if (_shot != null || _updateCheck is { IsCompleted: false } || Now < _updateCheckAt || _phase is Phase.Playing or Phase.Intro or Phase.Paused)
        {
            return;
        }

        _updateCheckAt = Now + UpdateCheckEverySec;
        var bySource = CheckableInstalls.GroupBy(r => r.SourceUrl).ToList();
        if (bySource.Count == 0)
        {
            return;
        }

        var sources = EffectiveSources();
        var work = bySource
            .Select(g => (Source: sources.FirstOrDefault(s => s.Enabled && s.Url == g.Key), Records: g.ToList()))
            .Where(w => w.Source != null)
            .ToList();
        _updateCheck = Task.Run(async () =>
        {
            foreach (var (src, records) in work)
            {
                foreach (var chunk in records.Chunk(SourceProtocol.MaxResults))
                {
                    try
                    {
                        var page = await _installClient.LookupAsync(src!, chunk.Select(r => r.ResultId).ToList(), CancellationToken.None);
                        var name = _hub.StatusOf(src!.Url)?.Name ?? src.Name;
                        var found = page.Items.ToDictionary(i => i.Id, i => i);
                        _exploreDone.Enqueue(() =>
                        {
                            foreach (var rec in chunk)
                            {
                                if (found.TryGetValue(rec.ResultId, out var latest) && ExploreInstaller.HasUpdate(rec, latest))
                                {
                                    _latestForInstall[rec.InstallId] = new Offer(rec.SourceUrl, name, src.Official, latest);
                                }
                                else if (found.ContainsKey(rec.ResultId))
                                {
                                    _latestForInstall.Remove(rec.InstallId); // up to date
                                }
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        GD.Print($"[explore] update check of {(src!.Official ? "Riffover's source" : "an added source")} skipped: {ex.Message}");
                        break; // unreachable: try again next round, keep what we knew
                    }
                }
            }
        });
    }

    /// <summary>Check now (opening EXPLORE), unless a check ran in the last minute.</summary>
    private void CheckExploreUpdatesSoon()
    {
        if (_updateCheckAt - Now > UpdateCheckEverySec - 60)
        {
            return;
        }

        _updateCheckAt = Math.Min(_updateCheckAt, Now);
    }

    /// <summary>The newer result for an offer on screen, when it's installed and its chart changed; else null.</summary>
    private Offer? UpdateForOffer(Offer o)
    {
        if (CatalogIdFor(o) != null || _installs.Get(ExploreInstaller.InstallIdOf(o)) is not { } rec)
        {
            return null;
        }

        if (ExploreInstaller.HasUpdate(rec, o.Result))
        {
            return o;
        }

        return o.Result.Id == rec.ResultId && ExploreInstaller.ChartShaOf(o.Result) == rec.ChartSha256 ? null : _latestForInstall.GetValueOrDefault(rec.InstallId);
    }

    /// <summary>The newer result for an install, from the last check; else null.</summary>
    private Offer? UpdateForInstall(InstallRecord? rec) => rec == null ? null : _latestForInstall.GetValueOrDefault(rec.InstallId);

    /// <summary>
    /// A setlist song got from a source has a newer chart waiting: "V3 → V5" (or "" when the source doesn't number
    /// versions), else null. For the setlist's detail card.
    /// </summary>
    private string? UpdateAvailableFor(SongEntry song) =>
        LocalOf(song) is { Kind: LocalKind.FromSource, Record: { } rec } && UpdateForInstall(rec) is { } o ? ExploreInstaller.VersionStep(rec, o.Result) : null;

    /// <summary>"UPDATE · V3 → V5" or "UPDATE CHART", for a button.</summary>
    private static string UpdateLabel(InstallRecord rec, Offer latest) =>
        ExploreInstaller.VersionStep(rec, latest.Result) is { Length: > 0 } step ? $"UPDATE · {step}" : "UPDATE CHART";

    /// <summary>Gets the newer chart in place of the one installed (same title, artist and length, so scores stay).</summary>
    private void UpdateInstall(InstallRecord rec, Offer latest)
    {
        if (OfferBusy(latest) != null)
        {
            return;
        }

        InstallOffer(latest, replacing: rec);
    }
}
