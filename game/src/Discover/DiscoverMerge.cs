using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Charts;

namespace Riffover.Discover;

/// <summary>A result as one source offers it.</summary>
public sealed record Offer(string SourceUrl, string SourceName, bool Official, SourceResult Result)
{
    public string SourceKey => SourceList.KeyOf(SourceUrl);

    /// <summary>Unique across sources: "&lt;source key&gt;:&lt;id&gt;".</summary>
    public string Key => $"{SourceKey}:{Result.Id}";
}

/// <summary>One song in Discover, however many sources offer it. The first offer is the default choice.</summary>
public sealed record DiscoverItem(string Key, IReadOnlyList<Offer> Offers)
{
    public Offer First => Offers[0];
}

/// <summary>
/// Merging results from several sources: the same song (the game's track key: normalized artist and title,
/// lengths within ±2 s, or either unknown) appears once, offering every source that has it. Riffover's
/// own source comes first among offers; results are interleaved by rank across sources so one big source
/// can't bury the rest.
/// </summary>
public static class DiscoverMerge
{
    public static string NameKey(SourceResult r) => $"{TrackKeys.NormalizeArtist(r.Artist)}|{TrackKeys.NormalizeTitle(r.Title)}";

    public static bool SameRecording(double a, double b) => a <= 0 || b <= 0 || Math.Abs(a - b) <= TrackKeys.DurationToleranceSec;

    /// <summary>Lists from each source, in the player's source order, merged.</summary>
    public static List<DiscoverItem> Merge(IReadOnlyList<IReadOnlyList<Offer>> perSource)
    {
        var groups = new List<(string Name, double Duration, List<Offer> Offers)>();
        var longest = perSource.Count == 0 ? 0 : perSource.Max(l => l.Count);
        for (var rank = 0; rank < longest; rank++)
        {
            foreach (var list in perSource)
            {
                if (rank >= list.Count)
                {
                    continue;
                }

                var offer = list[rank];
                var name = NameKey(offer.Result);
                var g = groups.FindIndex(x => x.Name == name && SameRecording(x.Duration, offer.Result.DurationSec));
                if (g < 0)
                {
                    groups.Add((name, offer.Result.DurationSec, new List<Offer> { offer }));
                }
                else if (groups[g].Offers.All(o => o.Key != offer.Key))
                {
                    groups[g].Offers.Add(offer);
                    if (groups[g].Duration <= 0 && offer.Result.DurationSec > 0)
                    {
                        groups[g] = (name, offer.Result.DurationSec, groups[g].Offers);
                    }
                }
            }
        }

        return groups.Select(g =>
        {
            var offers = g.Offers.OrderByDescending(o => o.Official).ToList(); // stable: otherwise source order
            return new DiscoverItem($"{g.Name}|{TrackKeys.Seconds(g.Duration)}", offers);
        }).ToList();
    }
}
