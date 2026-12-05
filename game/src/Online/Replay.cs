using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Riffover.Game;

namespace Riffover.Online;

/// <summary>
/// What a replay's events mean. Each is one call the game made into the judge (or a change the judge
/// reads each frame), in song time, so replaying them through <see cref="ReplayRunner"/> gives the same
/// result here and on the server (web/lib/scores/replay.ts).
/// </summary>
public static class ReplayEvent
{
    /// <summary>[t, "S", held]: Judge.Strum with these frets held.</summary>
    public const string Strum = "S";

    /// <summary>[t, "F", held]: Judge.FretsChanged (strum mode).</summary>
    public const string Frets = "F";

    /// <summary>[t, "T", lane, held]: Judge.Tap (tap mode and drums).</summary>
    public const string Tap = "T";

    /// <summary>[t, "O", held]: Judge.TapOpen (the strum key in keyboard tap mode).</summary>
    public const string TapOpen = "O";

    /// <summary>[t, "H", held]: the frets changed with no judge call (a fret let go in tap mode).</summary>
    public const string Held = "H";

    /// <summary>[t, "W", 0 or 1]: the whammy went down or up.</summary>
    public const string Whammy = "W";

    /// <summary>[t, "A"]: the player tried to start Surge (tilt or the key). Does nothing without the meter.</summary>
    public const string Surge = "A";
}

/// <summary>One input, in microseconds of song time.</summary>
public readonly record struct ReplayInput(long T, string Kind, int A = 0, int B = 0);

/// <summary>
/// A recorded run: the chart's part (canonical, see <see cref="JudgeChart"/>), the settings that change
/// judging, and every input in order. Saved to the replays folder and uploaded in the background when
/// signed in; the server re-judges it and keeps what IT computed. The client's own numbers ride along in
/// <see cref="Claimed"/> for diagnostics only. Format documented in docs/accounts-and-scores.md.
/// </summary>
public sealed class Replay
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Game { get; set; } = "";
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";

    /// <summary>"official:&lt;catalog id&gt;", "community:&lt;listing id&gt;", "imported" or "learned".</summary>
    public string Source { get; set; } = "learned";

    public JudgeChart Chart { get; set; } = new();

    public Leniency Leniency { get; set; } = Leniency.Standard;
    public bool NoFail { get; set; }
    public int OffsetMs { get; set; }

    /// <summary>
    /// The controller the inputs came from: "guitar", "drums", "gamepad", "keyboard", or "mixed" when it changed
    /// during the song. The game can't tell a guitar from a gamepad yet, so controllers record as "guitar"
    /// (or "drums" on the drums part).
    /// </summary>
    public string Device { get; set; } = "keyboard";

    /// <summary>Song time (µs) notes start counting from: earlier notes were skipped.</summary>
    public long PlayableFrom { get; set; }

    /// <summary>Song time (µs) the run ended.</summary>
    public long EndedAt { get; set; }

    /// <summary>"completed", "failed" or "quit".</summary>
    public string Outcome { get; set; } = "completed";

    public List<ReplayInput> Events { get; } = new();

    public int ClaimedScore { get; set; }
    public int ClaimedAccuracyPct { get; set; }
    public int ClaimedMaxStreak { get; set; }

    public static long Micros(double seconds) => (long)Math.Round(seconds * 1_000_000, MidpointRounding.AwayFromZero);

    public static string LeniencyKey(Leniency l) => l.ToString().ToLowerInvariant();

    public string ToJson()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("id", Id);
            w.WriteString("game", Game);
            w.WriteString("recorded_at", RecordedAt.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            w.WriteStartObject("song");
            w.WriteString("title", Title);
            w.WriteString("artist", Artist);
            w.WriteString("source", Source);
            w.WriteEndObject();
            w.WriteString("fingerprint", Chart.Fingerprint());
            w.WritePropertyName("chart");
            w.WriteRawValue(Chart.ToCanonicalJson(), skipInputValidation: true);
            w.WriteStartObject("settings");
            w.WriteString("leniency", LeniencyKey(Leniency));
            w.WriteBoolean("no_fail", NoFail);
            w.WriteNumber("offset_ms", OffsetMs);
            w.WriteString("device", Device);
            w.WriteEndObject();
            w.WriteNumber("playable_from", PlayableFrom);
            w.WriteNumber("ended_at", EndedAt);
            w.WriteString("outcome", Outcome);
            w.WriteStartArray("events");
            foreach (var e in Events)
            {
                w.WriteStartArray();
                w.WriteNumberValue(e.T);
                w.WriteStringValue(e.Kind);
                switch (e.Kind)
                {
                    case ReplayEvent.Tap:
                        w.WriteNumberValue(e.A);
                        w.WriteNumberValue(e.B);
                        break;
                    case ReplayEvent.Surge:
                        break;
                    default:
                        w.WriteNumberValue(e.A);
                        break;
                }

                w.WriteEndArray();
            }

            w.WriteEndArray();
            w.WriteStartObject("claimed");
            w.WriteNumber("score", ClaimedScore);
            w.WriteNumber("accuracy_pct", ClaimedAccuracyPct);
            w.WriteNumber("max_streak", ClaimedMaxStreak);
            w.WriteEndObject();
            w.WriteEndObject();
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public static Replay Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        var song = r.GetProperty("song");
        var settings = r.GetProperty("settings");
        var replay = new Replay
        {
            Id = r.GetProperty("id").GetString()!,
            Game = r.GetProperty("game").GetString()!,
            RecordedAt = DateTime.Parse(r.GetProperty("recorded_at").GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
            Title = song.GetProperty("title").GetString()!,
            Artist = song.GetProperty("artist").GetString()!,
            Source = song.GetProperty("source").GetString()!,
            Chart = JudgeChart.Parse(r.GetProperty("chart")),
            Leniency = Enum.Parse<Leniency>(settings.GetProperty("leniency").GetString()!, ignoreCase: true),
            NoFail = settings.GetProperty("no_fail").GetBoolean(),
            OffsetMs = settings.GetProperty("offset_ms").GetInt32(),
            Device = settings.GetProperty("device").GetString()!,
            PlayableFrom = r.GetProperty("playable_from").GetInt64(),
            EndedAt = r.GetProperty("ended_at").GetInt64(),
            Outcome = r.GetProperty("outcome").GetString()!,
        };
        foreach (var e in r.GetProperty("events").EnumerateArray())
        {
            var a = e.GetArrayLength() > 2 ? e[2].GetInt32() : 0;
            var b = e.GetArrayLength() > 3 ? e[3].GetInt32() : 0;
            replay.Events.Add(new ReplayInput(e[0].GetInt64(), e[1].GetString()!, a, b));
        }

        if (r.TryGetProperty("claimed", out var c))
        {
            replay.ClaimedScore = c.GetProperty("score").GetInt32();
            replay.ClaimedAccuracyPct = c.GetProperty("accuracy_pct").GetInt32();
            replay.ClaimedMaxStreak = c.GetProperty("max_streak").GetInt32();
        }

        return replay;
    }
}

/// <summary>
/// Records a run while it's played. The game calls it right next to each judge call (Main.DrainPlayInputs),
/// so the replay holds exactly what the judge saw. Engine-free.
/// </summary>
public sealed class ReplayRecorder
{
    private bool _guitar;
    private bool _keyboard;

    public ReplayRecorder(Replay replay)
    {
        Replay = replay;
    }

    public Replay Replay { get; }

    public static int Mask(bool[] held)
    {
        var mask = 0;
        for (var i = 0; i < held.Length; i++)
        {
            if (held[i])
            {
                mask |= 1 << i;
            }
        }

        return mask;
    }

    private void Add(double t, string kind, int a = 0, int b = 0) => Replay.Events.Add(new ReplayInput(Replay.Micros(t), kind, a, b));

    public void Device(bool fromGuitar)
    {
        _guitar |= fromGuitar;
        _keyboard |= !fromGuitar;
        var controller = Replay.Chart.IsDrums ? "drums" : "guitar";
        Replay.Device = _guitar && _keyboard ? "mixed" : _guitar ? controller : "keyboard";
    }

    public void Strum(double t, bool[] held) => Add(t, ReplayEvent.Strum, Mask(held));

    public void Frets(double t, bool[] held) => Add(t, ReplayEvent.Frets, Mask(held));

    public void Tap(double t, int lane, bool[] held) => Add(t, ReplayEvent.Tap, lane, Mask(held));

    public void TapOpen(double t, bool[] held) => Add(t, ReplayEvent.TapOpen, Mask(held));

    public void Held(double t, bool[] held) => Add(t, ReplayEvent.Held, Mask(held));

    public void Whammy(double t, bool on) => Add(t, ReplayEvent.Whammy, on ? 1 : 0);

    public void Surge(double t) => Add(t, ReplayEvent.Surge);

    /// <summary>Close the run: when it ended, how, and what the game showed (diagnostics only).</summary>
    public Replay Finish(double endedAt, string outcome, int score, int accuracyPct, int maxStreak)
    {
        // Song time can't go backwards in a replay: inputs that raced the clock are clamped to stay in order.
        long last = long.MinValue;
        for (var i = 0; i < Replay.Events.Count; i++)
        {
            var e = Replay.Events[i];
            if (e.T < last)
            {
                Replay.Events[i] = e with { T = last };
            }

            last = Math.Max(last, Replay.Events[i].T);
        }

        Replay.EndedAt = Math.Max(Replay.Micros(endedAt), last == long.MinValue ? 0 : last);
        Replay.Outcome = outcome;
        Replay.ClaimedScore = score;
        Replay.ClaimedAccuracyPct = accuracyPct;
        Replay.ClaimedMaxStreak = maxStreak;
        return Replay;
    }
}
