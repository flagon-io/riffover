using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Riffover.Charts;

namespace Riffover.Game;

/// <summary>Best result for one song at one difficulty.</summary>
public sealed class BestScore
{
    public int Score { get; set; }
    public int AccuracyPct { get; set; }
    public int MaxStreak { get; set; }
    public DateTime PlayedAt { get; set; }
}

/// <summary>
/// Personal bests, keyed by track (see <see cref="TrackKeys"/>), then instrument, then difficulty
/// id (<c>easy</c> … <c>expert</c>, <c>expert_plus</c>; open-ended, so a later id is just another key).
/// Stored in user://scores.json. Version 1 files (track → difficulty, guitar only) load as guitar.
/// </summary>
public sealed class Scores
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new DifficultyJsonConverter(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static string FilePath => ProjectSettings.GlobalizePath("user://scores.json");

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

    public BestScore? Get(string trackKey, Instrument instrument, Difficulty difficulty) =>
        Songs.TryGetValue(trackKey, out var byInstrument)
        && byInstrument.TryGetValue(instrument, out var byDifficulty)
        && byDifficulty.TryGetValue(difficulty, out var best)
            ? best
            : null;

    /// <summary>The best result at the hardest difficulty played, on any instrument (or one).</summary>
    public (Instrument Instrument, Difficulty Difficulty, BestScore Best)? Top(string trackKey, Instrument? only = null)
    {
        if (!Songs.TryGetValue(trackKey, out var byInstrument))
        {
            return null;
        }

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

    /// <summary>Records a finished run. Returns true if it's a new best for that part.</summary>
    public bool Record(string trackKey, Part part, int score, int accuracyPct, int maxStreak)
    {
        var byDifficulty = Slot(trackKey, part.Instrument);
        if (byDifficulty.TryGetValue(part.Difficulty, out var previous) && previous.Score >= score)
        {
            return false;
        }

        byDifficulty[part.Difficulty] = new BestScore
        {
            Score = score,
            AccuracyPct = accuracyPct,
            MaxStreak = maxStreak,
            PlayedAt = DateTime.UtcNow,
        };
        Save();
        return true;
    }

    private Dictionary<Difficulty, BestScore> Slot(string trackKey, Instrument instrument)
    {
        if (!Songs.TryGetValue(trackKey, out var byInstrument))
        {
            byInstrument = new Dictionary<Instrument, Dictionary<Difficulty, BestScore>>();
            Songs[trackKey] = byInstrument;
        }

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

    public static Scores Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return Parse(File.ReadAllText(FilePath));
            }
        }
        catch (Exception ex)
        {
            // Keep the unreadable file instead of overwriting it on the next save.
            var backup = $"{FilePath}.unreadable-{DateTime.Now:yyyyMMdd-HHmmss}";
            try
            {
                File.Copy(FilePath, backup, overwrite: false);
            }
            catch
            {
                // best effort
            }

            GD.PrintErr($"Scores unreadable, starting fresh (old file kept as {Path.GetFileName(backup)}): {ex.Message}");
        }

        return new Scores();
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

        if (scores._foreign.Count > 0)
        {
            GD.Print($"[scores] kept bests for parts this build doesn't know: {string.Join(", ", scores._foreign.Values.SelectMany(f => f.Keys).Distinct())}");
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

    private void Save()
    {
        try
        {
            if (ReadOnly)
            {
                GD.Print("[scores] scores.json is from a newer Riffover: not saving over it");
                return;
            }

            File.WriteAllText(FilePath, ToJson());
        }
        catch (Exception ex)
        {
            GD.PrintErr($"Couldn't save scores: {ex.Message}");
        }
    }
}
