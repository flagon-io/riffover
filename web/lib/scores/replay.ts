import { beatLengthAt, FLAG_HOPO, FLAG_OPEN, FLAG_STRUM, FLAG_TAP, fingerprint, type JudgeChart, parseJudgeChart, TIME_SCALE } from "./chart";
import { Judge, type LaneMarker, type Leniency, type Note, type Phrase } from "./judge";

/**
 * Replays: the format the game uploads (game/src/Online/Replay.cs) and the re-judge (ReplayRunner.cs).
 * The server never takes a client's score: it runs the replay's inputs through the judge over the chart's
 * notes and keeps what it computed. Both runners follow the same steps; the shared fixtures pin them.
 */

export type ReplayEvent = [number, "S" | "F" | "O" | "H" | "W", number] | [number, "T", number, number] | [number, "A"];

/** The controller the inputs came from: "mixed" when it changed during the song. */
export const DEVICES = ["guitar", "drums", "gamepad", "keyboard", "mixed"] as const;
export type Device = (typeof DEVICES)[number];

export type Replay = {
  id: string;
  game: string;
  recordedAt: string;
  song: { title: string; artist: string; source: string };
  fingerprint: string;
  chart: JudgeChart;
  settings: { leniency: Leniency; noFail: boolean; offsetMs: number; device: Device };
  /** Microseconds of song time. */
  playableFrom: number;
  endedAt: number;
  outcome: "completed" | "failed" | "quit";
  events: ReplayEvent[];
  claimed: { score: number; accuracyPct: number; maxStreak: number } | null;
};

export type ReplayResult = {
  score: number;
  hits: number;
  misses: number;
  perfects: number;
  overstrums: number;
  maxStreak: number;
  playable: number;
  notes: number;
  accuracy: number;
  fullCombo: boolean;
  /** Taps that hit nothing (tap mode and drums don't punish them); strum mode's extras are overstrums. */
  ghostInputs: number;
  surgeActivations: number;
  surgePhrases: number;
  resolved: boolean;
  /** Seconds, positive = late: strummed and tapped hits. */
  offsets: number[];
};

export const REPLAY_LIMITS = { events: 200_000, durationUs: 60 * 60 * 1_000_000, text: 256 };
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const SOURCE = /^(official:[a-z0-9][a-z0-9-]{0,63}|community:[0-9a-f-]{36}|imported|learned)$/;

const int = (v: unknown, min: number, max: number): v is number => typeof v === "number" && Number.isSafeInteger(v) && v >= min && v <= max;
const str = (v: unknown, max = REPLAY_LIMITS.text): v is string => typeof v === "string" && v.length <= max;

/** Validates an untrusted replay. Anything malformed is refused (a 422), never "fixed". */
export function parseReplay(v: unknown): { ok: true; replay: Replay } | { ok: false; errors: Record<string, string[]> } {
  const errors: Record<string, string[]> = {};
  const bad = (field: string, message: string) => (errors[field] ??= []).push(message);
  if (!v || typeof v !== "object") return { ok: false, errors: { replay: ["must be an object"] } };
  const r = v as Record<string, unknown>;
  if (typeof r.id !== "string" || !UUID.test(r.id)) bad("id", "must be a UUID");
  if (!str(r.game, 64)) bad("game", "must be a short string");
  if (!str(r.recorded_at, 40) || Number.isNaN(Date.parse(r.recorded_at))) bad("recorded_at", "must be an ISO 8601 time");
  const song = (r.song ?? {}) as Record<string, unknown>;
  if (!str(song.title)) bad("song.title", "must be a string of 256 characters or fewer");
  if (!str(song.artist)) bad("song.artist", "must be a string of 256 characters or fewer");
  if (typeof song.source !== "string" || !SOURCE.test(song.source)) bad("song.source", "must be official:<id>, community:<id>, imported or learned");
  const chart = parseJudgeChart(r.chart);
  if (!chart.ok) bad("chart", chart.reason);
  else if (fingerprint(chart.chart) !== r.fingerprint) bad("fingerprint", "doesn't match the chart");
  const s = (r.settings ?? {}) as Record<string, unknown>;
  if (s.leniency !== "relaxed" && s.leniency !== "standard" && s.leniency !== "strict") bad("settings.leniency", "must be relaxed, standard or strict");
  if (typeof s.no_fail !== "boolean") bad("settings.no_fail", "must be a boolean");
  if (!int(s.offset_ms, -10_000, 10_000)) bad("settings.offset_ms", "must be an integer number of milliseconds");
  if (!(DEVICES as readonly unknown[]).includes(s.device)) bad("settings.device", `must be one of ${DEVICES.join(", ")}`);
  const max = REPLAY_LIMITS.durationUs;
  if (!int(r.playable_from, -max, max)) bad("playable_from", "must be microseconds of song time");
  if (!int(r.ended_at, -max, max)) bad("ended_at", "must be microseconds of song time");
  if (r.outcome !== "completed" && r.outcome !== "failed" && r.outcome !== "quit") bad("outcome", "must be completed, failed or quit");
  if (!Array.isArray(r.events) || r.events.length > REPLAY_LIMITS.events) bad("events", `must be a list of at most ${REPLAY_LIMITS.events} inputs`);
  else {
    let last = -Infinity;
    for (let i = 0; i < r.events.length; i++) {
      const e = r.events[i] as unknown[];
      const ok =
        Array.isArray(e) &&
        int(e[0], -max, max) &&
        e[0] >= last &&
        (e[1] === "A"
          ? e.length === 2
          : e[1] === "T"
            ? e.length === 4 && int(e[2], 0, 4) && int(e[3], 0, 31)
            : e[1] === "W"
              ? e.length === 3 && (e[2] === 0 || e[2] === 1)
              : (e[1] === "S" || e[1] === "F" || e[1] === "O" || e[1] === "H") && e.length === 3 && int(e[2], 0, 31));
      if (!ok) {
        bad(`events.${i}`, "isn't a valid input, or is out of order");
        break;
      }
      last = e[0] as number;
    }
    if (int(r.ended_at, -max, max) && last > r.ended_at) bad("ended_at", "is before the last input");
  }
  let claimed: Replay["claimed"] = null;
  if (r.claimed !== undefined && r.claimed !== null) {
    const c = r.claimed as Record<string, unknown>;
    if (!int(c.score, 0, 1e9) || !int(c.accuracy_pct, 0, 100) || !int(c.max_streak, 0, 1e6)) bad("claimed", "must hold score, accuracy_pct and max_streak");
    else claimed = { score: c.score, accuracyPct: c.accuracy_pct, maxStreak: c.max_streak };
  }
  if (Object.keys(errors).length > 0 || !chart.ok) return { ok: false, errors };
  return {
    ok: true,
    replay: {
      id: (r.id as string).toLowerCase(),
      game: r.game as string,
      recordedAt: r.recorded_at as string,
      song: { title: song.title as string, artist: song.artist as string, source: song.source as string },
      fingerprint: r.fingerprint as string,
      chart: chart.chart,
      settings: { leniency: s.leniency as Leniency, noFail: s.no_fail as boolean, offsetMs: s.offset_ms as number, device: s.device as Device },
      playableFrom: r.playable_from as number,
      endedAt: r.ended_at as number,
      outcome: r.outcome as Replay["outcome"],
      events: r.events as ReplayEvent[],
      claimed,
    },
  };
}

/** JudgeChart.ToChart: the judge's notes, beat grid and phrases, in seconds. */
export function judgeInput(c: JudgeChart) {
  const notes: Note[] = c.notes.map(([t, lane, len, flags]) => ({
    t: t / TIME_SCALE,
    lane,
    len: len / TIME_SCALE,
    open: (flags & FLAG_OPEN) !== 0,
    hopo: (flags & FLAG_HOPO) !== 0,
    strum: (flags & FLAG_STRUM) !== 0,
    tap: (flags & FLAG_TAP) !== 0,
  }));
  const beats = c.beats.map((b) => b / TIME_SCALE);
  const bpm = c.bpm / 1000.0;
  const span = ([t, len]: [number, number]): Phrase => ({ t: t / TIME_SCALE, len: len / TIME_SCALE });
  return {
    notes,
    beats,
    bpm,
    hopoThreshold: c.hopoThreshold === null ? null : c.hopoThreshold / 1_000_000.0,
    surge: c.surge.map(span),
    lanes: c.lanes.map(([t, len, kind]): LaneMarker => ({ t: t / TIME_SCALE, len: len / TIME_SCALE, kind: kind === 1 ? "double" : "single" })),
    solos: c.solos.map(span),
    fills: c.fills.map(span),
    ending: c.ending === null ? null : span(c.ending),
  };
}

export const TICK_HZ = 120;

/**
 * ReplayRunner.Run: inputs in order, the judge's Update on a fixed 120 Hz song-time grid, then up to the end.
 * `scored` hears the score each time it changes, with the song time.
 */
export function runReplay(replay: Replay, scored?: (t: number, score: number) => void): ReplayResult {
  const input = judgeInput(replay.chart);
  const judge = new Judge();
  const drums = replay.chart.instrument === "drums";
  judge.setLeniency(replay.settings.leniency, replay.chart.difficulty, drums);
  const playableFrom = replay.playableFrom / 1e6;
  judge.load(input.notes, playableFrom, (t) => beatLengthAt(input.beats, input.bpm, t), !drums, input.hopoThreshold, input.surge);
  // In the order Main.LoadJudge calls them.
  judge.useLanes(input.lanes, !drums);
  judge.useSolos(input.solos);
  if (drums) judge.useFills(input.fills);
  judge.useBigRockEnding(input.ending);

  const offsets: number[] = [];
  let surgePhrases = 0;
  judge.onJudged = (j) => {
    if ((j.kind === "perfect" || j.kind === "good") && !j.hopo) offsets.push(j.offsetSec);
  };
  judge.onSurgePhraseCompleted = () => surgePhrases++;

  const held = [false, false, false, false, false];
  let activations = 0;
  judge.onSurgeChanged = (on) => {
    if (on) activations++; // the player's, and a drum fill's
  };
  let ghosts = 0;
  const start = replay.events.length > 0 ? Math.min(playableFrom, replay.events[0][0] / 1e6) : playableFrom;
  const end = replay.endedAt / 1e6;
  let prev = start;
  let k = Math.ceil(start * TICK_HZ);

  let last = 0;
  const note = (t: number) => {
    if (judge.score !== last) scored?.(t, (last = judge.score));
  };
  const advanceTo = (t: number) => {
    for (;;) {
      const tick = k / TICK_HZ;
      if (tick > t) return;
      if (tick > prev) {
        judge.update(tick, tick - prev, held);
        prev = tick;
        note(tick);
      }
      k++;
    }
  };
  const setHeld = (mask: number) => {
    for (let i = 0; i < held.length; i++) held[i] = ((mask >> i) & 1) === 1;
  };

  for (const e of replay.events) {
    const t = e[0] / 1e6;
    advanceTo(t);
    switch (e[1]) {
      case "S":
        setHeld(e[2]);
        judge.strum(t, [...held]);
        break;
      case "F":
        setHeld(e[2]);
        judge.fretsChanged(t, [...held]);
        break;
      case "T": {
        setHeld(e[3]);
        const before = judge.hits;
        judge.tap(t, e[2]);
        if (judge.hits === before) ghosts++;
        break;
      }
      case "O": {
        setHeld(e[2]);
        const before = judge.hits;
        judge.tapOpen(t);
        if (judge.hits === before) ghosts++;
        break;
      }
      case "H":
        setHeld(e[2]);
        break;
      case "W":
        judge.whammy = e[2] !== 0;
        break;
      case "A":
        judge.activateSurge();
        break;
    }
    note(t);
  }

  advanceTo(end);
  if (end > prev) judge.update(end, end - prev, held);
  note(end);

  const states = judge.noteStates;
  return {
    score: judge.score,
    hits: judge.hits,
    misses: judge.misses,
    perfects: judge.perfects,
    overstrums: judge.overstrums,
    maxStreak: judge.maxStreak,
    playable: judge.playable,
    notes: states.length,
    accuracy: judge.accuracy,
    fullCombo: judge.playable > 0 && judge.misses === 0 && judge.overstrums === 0 && judge.hits === judge.playable,
    ghostInputs: ghosts,
    surgeActivations: activations,
    surgePhrases,
    resolved: states.every((n) => n.skipped || n.resolved),
    offsets,
  };
}

/** A run's score over the song as [ms, score] steps, at most five a second: what the game races (its Online/GhostRun.cs). */
export function scoreSteps(replay: Replay): [number, number][] {
  const steps: [number, number][] = [];
  let slot = -Infinity;
  runReplay(replay, (t, score) => {
    const ms = Math.round(t * 1000);
    const s = Math.floor(ms / 200);
    if (s === slot) steps.pop(); // the last change in each fifth of a second
    slot = s;
    steps.push([ms, score]);
  });
  return steps;
}
