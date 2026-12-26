using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>Best result for one song at one difficulty.</summary>
public sealed class BestScore
{
    public int Score { get; set; }
    public int AccuracyPct { get; set; }
    public int MaxStreak { get; set; }
    public DateTime PlayedAt { get; set; }

    /// <summary>Every note was hit with no stray strums, on this run or an earlier one: once earned it stays, whatever scores higher later.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool FullCombo { get; set; }

    /// <summary>The song's goals met on this part so far, on any run (<see cref="SongGoals"/>). They stay, like the full combo.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public GoalSet Goals { get; set; }

    /// <summary>"98,250 · 97%", or "98,250 · FULL COMBO".</summary>
    [JsonIgnore]
    public string Line => $"{Score:N0} · {Accuracy}";

    /// <summary>"97%", or "FULL COMBO".</summary>
    [JsonIgnore]
    public string Accuracy => FullCombo ? "FULL COMBO" : $"{AccuracyPct}%";

    /// <summary>The version of the song's chart it was set on (<see cref="ChartVersions"/>), or null (no versions then).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Version { get; set; }
}

/// <summary>What a finished run beat: the song's best (on any version) and the best on the version played.</summary>
public readonly record struct ScoreRecord(bool SongBest, bool VersionBest);

/// <summary>
/// Personal bests, keyed by track (see <see cref="TrackKeys"/>), then instrument, then difficulty
/// id (<c>easy</c> … <c>expert</c>, <c>expert_plus</c>; open-ended, so a later id is just another key).
/// Stored in user://scores.json. Version 1 files (track → difficulty, guitar only) load as guitar.
/// <see cref="Songs"/> holds each song's bests on any version of its chart (each saying which version);
/// <see cref="Versions"/> the bests per version (track → version number → instrument → difficulty), so a
/// higher score on an older version stays visible. File handling (Godot) is in Scores.Store.cs.
/// </summary>
public sealed partial class Scores
{
    /// <summary>Writes user://scores.json (Scores.Store.cs, in the game); nothing in the unit tests.</summary>
    partial void Save();

    /// <summary>Where notices go (the game prints them; tests ignore them).</summary>
    public static Action<string> Log { get; set; } = _ => { };

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new DifficultyJsonConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>
    /// Bests for instruments (or difficulties) this build doesn't know, from a newer build: track →
    /// instrument key → the raw JSON. Kept untouched and written back, so playing an older build
    /// never deletes them.
    /// </summary>
    private readonly Dictionary<string, Dictionary<string, JsonElement>> _foreign = new();

    /// <summary>Bests at difficulty ids this build doesn't know: track → instrument key → difficulty id → raw JSON. Kept and written back.</summary>
    private readonly Dictionary<(string Track, string Instrument), Dictionary<string, JsonElement>> _foreignDifficulties = new();

    /// <summary>
    /// The file came from a newer build (a higher version). Read what's understood, never write:
    /// saving would drop whatever the newer format added.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ReadOnly { get; private set; }

    public Dictionary<string, Dictionary<Instrument, Dictionary<Difficulty, BestScore>>> Songs { get; set; } = new();

    /// <summary>Bests per version of a song's chart: track → version number → instrument → difficulty.</summary>
    public Dictionary<string, Dictionary<string, Dictionary<Instrument, Dictionary<Difficulty, BestScore>>>> Versions { get; set; } = new();

    /// <summary>When each song was last finished, best or not (UTC).</summary>
    public Dictionary<string, DateTime> Played { get; set; } = new();

    /// <summary>When a song was last finished (UTC): bests from before that was kept count too. Null when it never was.</summary>
    public DateTime? LastPlayed(string trackKey)
    {
        var bests = Songs.TryGetValue(trackKey, out var parts) ? parts.Values.SelectMany(p => p.Values).Select(b => b.PlayedAt).DefaultIfEmpty().Max() : default;
        var last = Played.TryGetValue(trackKey, out var at) && at > bests ? at : bests;
        return last == default ? null : last;
    }

    /// <summary>The best on one version of the song's chart.</summary>
    public BestScore? GetVersion(string trackKey, int version, Instrument instrument, Difficulty difficulty) =>
        Versions.TryGetValue(trackKey, out var byVersion)
        && byVersion.TryGetValue(VersionKey(version), out var byInstrument)
        && byInstrument.TryGetValue(instrument, out var byDifficulty)
        && byDifficulty.TryGetValue(difficulty, out var best)
            ? best
            : null;

    /// <summary>The best result at the hardest difficulty played on one version, on any instrument.</summary>
    public (Instrument Instrument, Difficulty Difficulty, BestScore Best)? TopVersion(string trackKey, int version) =>
        Versions.TryGetValue(trackKey, out var byVersion) && byVersion.TryGetValue(VersionKey(version), out var byInstrument)
            ? TopOf(byInstrument, null)
            : null;

    /// <summary>A deleted version's bests go with it. The song's bests stay (they say which version they were on).</summary>
    public void ForgetVersion(string trackKey, int version)
    {
        if (Versions.TryGetValue(trackKey, out var byVersion) && byVersion.Remove(VersionKey(version)))
        {
            if (byVersion.Count == 0)
            {
                Versions.Remove(trackKey);
            }

            Save();
        }
    }

    private static string VersionKey(int version) => version.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public BestScore? Get(string trackKey, Instrument instrument, Difficulty difficulty) =>
        Songs.TryGetValue(trackKey, out var byInstrument)
        && byInstrument.TryGetValue(instrument, out var byDifficulty)
        && byDifficulty.TryGetValue(difficulty, out var best)
            ? best
            : null;

    /// <summary>The best result at the hardest difficulty played, on any instrument (or one).</summary>
    public (Instrument Instrument, Difficulty Difficulty, BestScore Best)? Top(string trackKey, Instrument? only = null) =>
        Songs.TryGetValue(trackKey, out var byInstrument) ? TopOf(byInstrument, only) : null;

    private static (Instrument Instrument, Difficulty Difficulty, BestScore Best)? TopOf(Dictionary<Instrument, Dictionary<Difficulty, BestScore>> byInstrument, Instrument? only)
    {
        (Instrument, Difficulty, BestScore)? top = null;
        foreach (var (instrument, byDifficulty) in byInstrument)
        {
            if (only != null && instrument != only)
            {
                continue;
            }

            foreach (var (difficulty, best) in byDifficulty)
            {
                if (top == null || difficulty > top.Value.Item2 || (difficulty == top.Value.Item2 && best.Score > top.Value.Item3.Score))
                {
                    top = (instrument, difficulty, best);
                }
            }
        }

        return top;
    }

    /// <summary>
    /// Records a finished run on <paramref name="version"/> of the song's chart (null when the song has no versions):
    /// a new song best and/or a new best on that version.
    /// </summary>
    public ScoreRecord Record(string trackKey, Part part, int score, int accuracyPct, int maxStreak, int? version = null, bool fullCombo = false, GoalSet goals = GoalSet.None)
    {
        BestScore Fresh(BestScore? before) => new()
        {
            Score = score, AccuracyPct = accuracyPct, MaxStreak = maxStreak, PlayedAt = DateTime.UtcNow, Version = version,
            FullCombo = fullCombo || before is { FullCombo: true },
            Goals = goals | (before?.Goals ?? GoalSet.None),
        };

        var songSlot = Slot(trackKey, part.Instrument);
        var songBest = !songSlot.TryGetValue(part.Difficulty, out var previous) || previous.Score < score;
        if (songBest)
        {
            songSlot[part.Difficulty] = Fresh(previous);
        }
        else if ((fullCombo && !previous!.FullCombo) || (goals & ~previous!.Goals) != 0)
        {
            previous.FullCombo |= fullCombo;
            previous.Goals |= goals;
        }

        var versionBest = false;
        if (version is { } v)
        {
            if (!Versions.TryGetValue(trackKey, out var byVersion))
            {
                Versions[trackKey] = byVersion = new Dictionary<string, Dictionary<Instrument, Dictionary<Difficulty, BestScore>>>();
            }

            if (!byVersion.TryGetValue(VersionKey(v), out var byInstrument))
            {
                byVersion[VersionKey(v)] = byInstrument = new Dictionary<Instrument, Dictionary<Difficulty, BestScore>>();
            }

            var versionSlot = SlotIn(byInstrument, part.Instrument);
            versionBest = !versionSlot.TryGetValue(part.Difficulty, out var previousOnVersion) || previousOnVersion.Score < score;
            if (versionBest)
            {
                versionSlot[part.Difficulty] = Fresh(previousOnVersion);
            }
            else if (fullCombo && !previousOnVersion!.FullCombo)
            {
                previousOnVersion.FullCombo = true;
            }
        }

        Played[trackKey] = DateTime.UtcNow;
        Save();

        return new ScoreRecord(songBest, versionBest);
    }

    private Dictionary<Difficulty, BestScore> Slot(string trackKey, Instrument instrument)
    {
        if (!Songs.TryGetValue(trackKey, out var byInstrument))
        {
            byInstrument = new Dictionary<Instrument, Dictionary<Difficulty, BestScore>>();
            Songs[trackKey] = byInstrument;
        }

        return SlotIn(byInstrument, instrument);
    }

    private static Dictionary<Difficulty, BestScore> SlotIn(Dictionary<Instrument, Dictionary<Difficulty, BestScore>> byInstrument, Instrument instrument)
    {
        if (!byInstrument.TryGetValue(instrument, out var byDifficulty))
        {
            byDifficulty = new Dictionary<Difficulty, BestScore>();
            byInstrument[instrument] = byDifficulty;
        }

        return byDifficulty;
    }

    /// <summary>
    /// Moves bests filed under an old key (the pre-2026-12 "Artist — Title" format, or a key
    /// whose length rounded differently) to the library's key for that song. Keeps the better
    /// score per part. Saves only if something moved.
    /// </summary>
    public void Migrate(IReadOnlyList<SongEntry> library)
    {
        var current = new HashSet<string>(library.Select(s => s.TrackKey));
        var moved = false;
        foreach (var oldKey in Songs.Keys.ToList())
        {
            if (current.Contains(oldKey))
            {
                continue;
            }

            var song = library.FirstOrDefault(s => s.LegacyKey == oldKey) ?? FromKey(library, oldKey);
            if (song == null)
            {
                continue;
            }

            foreach (var (instrument, byDifficulty) in Songs[oldKey])
            {
                var target = Slot(song.TrackKey, instrument);
                foreach (var (difficulty, best) in byDifficulty)
                {
                    if (!target.TryGetValue(difficulty, out var existing) || existing.Score < best.Score)
                    {
                        target[difficulty] = best;
                    }
                }
            }

            Songs.Remove(oldKey);
            if (Versions.Remove(oldKey, out var oldVersions) && !Versions.ContainsKey(song.TrackKey))
            {
                Versions[song.TrackKey] = oldVersions;
            }

            moved = true;
        }

        if (moved)
        {
            Save();
        }
    }

    /// <summary>A current-format key ("artist|title|seconds") whose length differs slightly.</summary>
    private static SongEntry? FromKey(IReadOnlyList<SongEntry> library, string key)
    {
        var parts = key.Split('|');
        return parts.Length == 3 && int.TryParse(parts[2], out var seconds)
            ? SongLibrary.Find(library, parts[0], parts[1], seconds)
            : null;
    }

    /// <summary>Reads either version; version 1 bests become guitar bests.</summary>
    public static Scores Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var version = doc.RootElement.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 1;
        if (version >= 2)
        {
            return ParseV2(doc.RootElement, version);
        }

        var legacy = JsonSerializer.Deserialize<LegacyScores>(json, Json) ?? new LegacyScores();
        var scores = new Scores();
        foreach (var (track, byDifficulty) in legacy.Songs)
        {
            scores.Songs[track] = new Dictionary<Instrument, Dictionary<Difficulty, BestScore>> { [Instrument.Guitar] = byDifficulty };
        }

        return scores;
    }

    /// <summary>
    /// Version 2 and up, read entry by entry so an instrument or difficulty this build doesn't know
    /// is set aside (and kept) instead of failing the whole file.
    /// </summary>
    private static Scores ParseV2(JsonElement root, int version)
    {
        var scores = new Scores { ReadOnly = version > CurrentVersion };
        if (root.TryGetProperty("played", out var played) && played.ValueKind == JsonValueKind.Object)
        {
            foreach (var track in played.EnumerateObject())
            {
                if (track.Value.ValueKind == JsonValueKind.String && track.Value.TryGetDateTime(out var at))
                {
                    scores.Played[track.Name] = at;
                }
            }
        }

        if (!root.TryGetProperty("songs", out var songs) || songs.ValueKind != JsonValueKind.Object)
        {
            return scores;
        }

        foreach (var track in songs.EnumerateObject())
        {
            if (track.Value.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (var inst in track.Value.EnumerateObject())
            {
                if (!Enum.TryParse<Instrument>(inst.Name, ignoreCase: true, out var instrument) || inst.Value.ValueKind != JsonValueKind.Object)
                {
                    scores.Foreign(track.Name)[inst.Name] = inst.Value.Clone();
                    continue;
                }

                foreach (var diff in inst.Value.EnumerateObject())
                {
                    if (!Chart.TryParseDifficulty(diff.Name, out var difficulty))
                    {
                        // A difficulty this build doesn't know: kept as it is.
                        var key = (track.Name, inst.Name);
                        if (!scores._foreignDifficulties.TryGetValue(key, out var map))
                        {
                            scores._foreignDifficulties[key] = map = new Dictionary<string, JsonElement>();
                        }

                        map[diff.Name] = diff.Value.Clone();
                        continue;
                    }

                    var best = diff.Value.Deserialize<BestScore>(Json);
                    if (best != null)
                    {
                        scores.Slot(track.Name, instrument)[difficulty] = best;
                    }
                }
            }
        }

        if (root.TryGetProperty("versions", out var versions) && versions.ValueKind == JsonValueKind.Object)
        {
            foreach (var track in versions.EnumerateObject())
            {
                if (track.Value.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                foreach (var ver in track.Value.EnumerateObject())
                {
                    if (!int.TryParse(ver.Name, out var number) || ver.Value.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    foreach (var inst in ver.Value.EnumerateObject())
                    {
                        if (!Enum.TryParse<Instrument>(inst.Name, ignoreCase: true, out var instrument) || inst.Value.ValueKind != JsonValueKind.Object)
                        {
                            continue; // an instrument this build doesn't know: per-version bests aren't kept for it
                        }

                        foreach (var diff in inst.Value.EnumerateObject())
                        {
                            if (Chart.TryParseDifficulty(diff.Name, out var difficulty) && diff.Value.Deserialize<BestScore>(Json) is { } best)
                            {
                                if (!scores.Versions.TryGetValue(track.Name, out var byVersion))
                                {
                                    scores.Versions[track.Name] = byVersion = new Dictionary<string, Dictionary<Instrument, Dictionary<Difficulty, BestScore>>>();
                                }

                                if (!byVersion.TryGetValue(VersionKey(number), out var byInstrument))
                                {
                                    byVersion[VersionKey(number)] = byInstrument = new Dictionary<Instrument, Dictionary<Difficulty, BestScore>>();
                                }

                                SlotIn(byInstrument, instrument)[difficulty] = best;
                            }
                        }
                    }
                }
            }
        }

        if (scores._foreign.Count > 0)
        {
            Log($"[scores] kept bests for parts this build doesn't know: {string.Join(", ", scores._foreign.Values.SelectMany(f => f.Keys).Distinct())}");
        }

        return scores;
    }

    private Dictionary<string, JsonElement> Foreign(string track)
    {
        if (!_foreign.TryGetValue(track, out var map))
        {
            _foreign[track] = map = new Dictionary<string, JsonElement>();
        }

        return map;
    }

    /// <summary>The JSON to save: the known bests plus every foreign entry, unchanged.</summary>
    public string ToJson()
    {
        var node = JsonSerializer.SerializeToNode(this, Json)!.AsObject();
        if (_foreign.Count > 0)
        {
            var songs = node["songs"]!.AsObject();
            foreach (var (track, parts) in _foreign)
            {
                if (songs[track] is not System.Text.Json.Nodes.JsonObject byInstrument)
                {
                    byInstrument = new System.Text.Json.Nodes.JsonObject();
                    songs[track] = byInstrument;
                }

                foreach (var (key, raw) in parts)
                {
                    byInstrument[key] = System.Text.Json.Nodes.JsonNode.Parse(raw.GetRawText());
                }
            }
        }

        if (_foreignDifficulties.Count > 0)
        {
            var songs = node["songs"]!.AsObject();
            foreach (var ((track, instrument), byDifficulty) in _foreignDifficulties)
            {
                if (songs[track] is not System.Text.Json.Nodes.JsonObject byInstrument)
                {
                    songs[track] = byInstrument = new System.Text.Json.Nodes.JsonObject();
                }

                if (byInstrument[instrument] is not System.Text.Json.Nodes.JsonObject slot)
                {
                    byInstrument[instrument] = slot = new System.Text.Json.Nodes.JsonObject();
                }

                foreach (var (id, raw) in byDifficulty)
                {
                    slot[id] ??= System.Text.Json.Nodes.JsonNode.Parse(raw.GetRawText());
                }
            }
        }

        return node.ToJsonString(Json);
    }

    private sealed class LegacyScores
    {
        public Dictionary<string, Dictionary<Difficulty, BestScore>> Songs { get; set; } = new();
    }
}
