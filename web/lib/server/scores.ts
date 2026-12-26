import { randomUUID } from "node:crypto";
import { gunzipSync, gzipSync } from "node:zlib";
import { and, asc, count, desc, eq, gte, inArray, isNotNull, isNull, ne, or, sql, sum } from "drizzle-orm";
import rankedFile from "@/lib/scores/ranked-charts.json";
import { canonicalJson } from "@/lib/scores/chart";
import { checkPlausibility } from "@/lib/scores/plausibility";
import { parseReplay, runReplay, scoreSteps } from "@/lib/scores/replay";
import { getDb } from "./db";
import { chart, follow, play, rankedChart, scoreReport, user } from "./db/schema";
import { getStorage } from "./storage";

/**
 * Verified scores: replays in, re-judged plays out. See docs/accounts-and-scores.md.
 *
 * - The client's numbers are never used: every replay is re-judged here (lib/scores) and the play stores the
 *   server's result.
 * - A chart part is ranked when its fingerprint is in lib/scores/ranked-charts.json (catalog songs, written by
 *   tools/fingerprints) or the ranked_chart table (added by an admin). Anything else is a personal chart:
 *   still verified, on the profile, never on a leaderboard.
 * - Plausibility flags hold a play off public boards until an admin reviews it.
 * - Replays are kept for personal bests and for flagged or reported plays; the rest are dropped after judging.
 */

export type Result<T> = { ok: true; value: T; created: boolean } | { ok: false; status: number; message: string; errors?: Record<string, string[]> };

type RankedEntry = { fingerprint: string; song_ref: string; title: string; artist: string; instrument: string; difficulty: string };
const registry = new Map<string, RankedEntry>((rankedFile.charts as RankedEntry[]).map((e) => [e.fingerprint, e]));

/** The order parts and difficulties are listed in; ids not listed here (new ones) come after, alphabetically. */
const INSTRUMENT_ORDER = ["guitar", "bass", "rhythm", "keys", "drums", "vocals"];
const DIFFICULTY_ORDER = ["easy", "medium", "hard", "expert", "expert_plus"];
const orderOf = (list: string[], v: string) => (list.includes(v) ? list.indexOf(v) : list.length);
export const compareParts = (a: { instrument: string; difficulty: string }, b: { instrument: string; difficulty: string }) =>
  orderOf(INSTRUMENT_ORDER, a.instrument) - orderOf(INSTRUMENT_ORDER, b.instrument) ||
  a.instrument.localeCompare(b.instrument) ||
  orderOf(DIFFICULTY_ORDER, a.difficulty) - orderOf(DIFFICULTY_ORDER, b.difficulty) ||
  a.difficulty.localeCompare(b.difficulty);

/** "expert_plus" → "Expert+", "guitar" → "Guitar". */
export { difficultyLabel, instrumentLabel } from "@/lib/scores/labels";

export type RankedChartInfo = {
  fingerprint: string;
  songRef: string;
  title: string;
  artist: string;
  instrument: string;
  difficulty: string;
  /** Where the ranked chart came from, for people: "Catalog chart", or "Ranked by a reviewer on Dec 5, 2026". */
  source: string;
};

const fileSource = (songRef: string) => (songRef.startsWith("community:") ? "The upload's chart" : "Catalog chart");
const dbSource = (at: Date) => `Ranked by a reviewer on ${at.toLocaleDateString("en-US", { year: "numeric", month: "short", day: "numeric", timeZone: "UTC" })}`;

export async function rankedInfo(fp: string): Promise<RankedChartInfo | null> {
  const e = registry.get(fp);
  if (e) return { fingerprint: fp, songRef: e.song_ref, title: e.title, artist: e.artist, instrument: e.instrument, difficulty: e.difficulty, source: fileSource(e.song_ref) };
  const db = await getDb();
  const [row] = await db.select().from(rankedChart).where(eq(rankedChart.fingerprint, fp)).limit(1);
  return row
    ? { fingerprint: row.fingerprint, songRef: row.songRef, title: row.title, artist: row.artist, instrument: row.instrument, difficulty: row.difficulty, source: dbSource(row.createdAt) }
    : null;
}

/**
 * Every ranked part of a song ("official:<id>" or "community:<id>"), in part and difficulty order. A part can have
 * more than one ranked chart (a reviewer ranked a regenerated chart beside the catalog's); those come oldest first.
 */
export async function songBoards(songRef: string): Promise<RankedChartInfo[]> {
  const fromFile = [...registry.values()]
    .filter((e) => e.song_ref === songRef)
    .map((e): RankedChartInfo => ({ fingerprint: e.fingerprint, songRef: e.song_ref, title: e.title, artist: e.artist, instrument: e.instrument, difficulty: e.difficulty, source: fileSource(e.song_ref) }));
  const db = await getDb();
  const fromDb = await db.select().from(rankedChart).where(eq(rankedChart.songRef, songRef)).orderBy(asc(rankedChart.createdAt));
  const all = new Map<string, RankedChartInfo>();
  for (const r of fromFile) all.set(r.fingerprint, r);
  for (const r of fromDb)
    if (!all.has(r.fingerprint))
      all.set(r.fingerprint, { fingerprint: r.fingerprint, songRef: r.songRef, title: r.title, artist: r.artist, instrument: r.instrument, difficulty: r.difficulty, source: dbSource(r.createdAt) });
  // Array.prototype.sort is stable: within a part, the catalog's chart first, then reviewers' in the order ranked.
  return [...all.values()].sort(compareParts);
}

export type PlayView = {
  id: string;
  username: string;
  displayName: string;
  avatarUrl: string | null;
  fingerprint: string;
  instrument: string;
  difficulty: string;
  title: string;
  artist: string;
  songRef: string | null;
  score: number;
  accuracy: number;
  maxStreak: number;
  fullCombo: boolean;
  hits: number;
  notes: number;
  surgeActivations: number;
  ghostInputs: number;
  misses: number;
  overstrums: number;
  completed: boolean;
  ranked: boolean;
  status: string;
  flags: string[];
  leniency: string;
  device: string;
  noFail: boolean;
  playedAt: Date;
};

const playColumns = {
  id: play.id,
  username: user.username,
  displayUsername: user.displayUsername,
  name: user.name,
  image: user.image,
  fingerprint: play.fingerprint,
  instrument: play.instrument,
  difficulty: play.difficulty,
  songTitle: play.songTitle,
  songArtist: play.songArtist,
  songSource: play.songSource,
  score: play.score,
  accuracy: play.accuracy,
  maxStreak: play.maxStreak,
  fullCombo: play.fullCombo,
  hits: play.hits,
  notes: play.notes,
  surgeActivations: play.surgeActivations,
  ghostInputs: play.ghostInputs,
  misses: play.misses,
  overstrums: play.overstrums,
  completed: play.completed,
  ranked: play.ranked,
  status: play.status,
  flags: play.flags,
  leniency: play.leniency,
  device: play.device,
  noFail: play.noFail,
  playedAt: play.playedAt,
};

type PlayRow = { [K in keyof typeof playColumns]: (typeof playColumns)[K]["_"]["data"] | null };

function toView(r: PlayRow): PlayView {
  const reg = registry.get(r.fingerprint!);
  const username = r.username ?? r.name ?? "";
  return {
    id: r.id!,
    username,
    displayName: r.displayUsername ?? username,
    avatarUrl: r.image ?? null,
    fingerprint: r.fingerprint!,
    instrument: r.instrument!,
    difficulty: r.difficulty!,
    title: reg?.title ?? r.songTitle!,
    artist: reg?.artist ?? r.songArtist!,
    songRef: reg?.song_ref ?? (/^(official|community):/.test(r.songSource ?? "") ? r.songSource : null),
    score: r.score!,
    accuracy: r.accuracy!,
    maxStreak: r.maxStreak!,
    fullCombo: !!r.fullCombo,
    hits: r.hits!,
    notes: r.notes!,
    surgeActivations: r.surgeActivations!,
    ghostInputs: r.ghostInputs ?? 0,
    misses: r.misses ?? 0,
    overstrums: r.overstrums ?? 0,
    completed: !!r.completed,
    ranked: !!r.ranked,
    status: r.status!,
    flags: r.flags ?? [],
    leniency: r.leniency!,
    device: r.device!,
    noFail: !!r.noFail,
    playedAt: r.playedAt!,
  };
}

/** Uploads are capped well above any real song (a long, dense song is a few hundred KB of JSON). */
export const MAX_REPLAY_BYTES = 4 * 1024 * 1024;
const MAX_UNZIPPED_BYTES = 24 * 1024 * 1024;

/** The request body as JSON: plain or gzip (Content-Encoding: gzip), within the size limits. */
export async function readReplayBody(request: Request): Promise<{ ok: true; body: unknown } | { ok: false; status: number; message: string }> {
  const type = (request.headers.get("content-type") ?? "").toLowerCase();
  if (!type.startsWith("application/json")) return { ok: false, status: 415, message: "Send the replay as JSON (Content-Type: application/json)." };
  const declared = Number(request.headers.get("content-length") ?? "0");
  if (declared > MAX_REPLAY_BYTES) return { ok: false, status: 413, message: "The replay is too large." };
  const bytes = new Uint8Array(await request.arrayBuffer());
  if (bytes.length > MAX_REPLAY_BYTES) return { ok: false, status: 413, message: "The replay is too large." };
  let text: string;
  try {
    const gz = (request.headers.get("content-encoding") ?? "").toLowerCase() === "gzip";
    text = gz ? gunzipSync(bytes, { maxOutputLength: MAX_UNZIPPED_BYTES }).toString("utf8") : new TextDecoder().decode(bytes);
  } catch {
    return { ok: false, status: 400, message: "The replay couldn't be decompressed." };
  }
  try {
    return { ok: true, body: JSON.parse(text) };
  } catch {
    return { ok: false, status: 400, message: "The request body isn't valid JSON." };
  }
}

/** Re-judge an uploaded replay and record the play. Uploading the same replay again returns the same play. */
export async function ingestReplay(userId: string, raw: unknown): Promise<Result<PlayView & { rank: number | null; personalBest: boolean }>> {
  const parsed = parseReplay(raw);
  if (!parsed.ok) return { ok: false, status: 422, message: "The replay isn't valid.", errors: parsed.errors };
  const replay = parsed.replay;
  if (Date.parse(replay.recordedAt) > Date.now() + 24 * 60 * 60 * 1000) return { ok: false, status: 422, message: "The replay isn't valid.", errors: { recorded_at: ["is in the future"] } };
  const db = await getDb();

  const [existing] = await db.select({ id: play.id }).from(play).where(and(eq(play.userId, userId), eq(play.replayId, replay.id))).limit(1);
  if (existing) {
    const view = await getPlay(existing.id);
    return { ok: true, value: { ...view!, rank: null, personalBest: false }, created: false };
  }

  const fp = replay.fingerprint;
  await db
    .insert(chart)
    .values({ fingerprint: fp, instrument: replay.chart.instrument, difficulty: replay.chart.difficulty, canonical: canonicalJson(replay.chart), noteCount: replay.chart.notes.length })
    .onConflictDoNothing();

  const result = runReplay(replay);
  const plausibility = checkPlausibility(replay, result);
  const tapMode = replay.chart.instrument !== "drums" && replay.events.some((e) => e[1] === "T" || e[1] === "O");
  const completed = replay.outcome === "completed" && result.resolved;
  const ranked = await rankedInfo(fp);
  const eligible = !!ranked && completed && result.playable === result.notes && replay.settings.leniency !== "relaxed" && !tapMode;
  const status = plausibility.flags.length > 0 ? "flagged" : "ok";

  const [prev] = await db
    .select({ best: sql<number | null>`max(${play.score})` })
    .from(play)
    .where(and(eq(play.userId, userId), eq(play.fingerprint, fp), ne(play.status, "removed")));
  const personalBest = prev?.best == null || result.score > prev.best;

  const id = randomUUID();
  let replayKey: string | null = null;
  if (personalBest || status === "flagged") {
    replayKey = `replays/${id}.json.gz`;
    await getStorage().put(replayKey, new Uint8Array(gzipSync(JSON.stringify(raw))), "application/gzip");
  }

  const startUs = Math.min(replay.playableFrom, replay.events[0]?.[0] ?? replay.playableFrom);
  await db.insert(play).values({
    id,
    userId,
    replayId: replay.id,
    fingerprint: fp,
    instrument: replay.chart.instrument,
    difficulty: replay.chart.difficulty,
    // A ranked chart goes by its catalog or listing name, whatever the game called it.
    songTitle: ranked?.title ?? replay.song.title,
    songArtist: ranked?.artist ?? replay.song.artist,
    songSource: ranked?.songRef ?? replay.song.source,
    score: result.score,
    accuracy: result.accuracy,
    hits: result.hits,
    misses: result.misses,
    perfects: result.perfects,
    overstrums: result.overstrums,
    maxStreak: result.maxStreak,
    playable: result.playable,
    notes: result.notes,
    fullCombo: result.fullCombo,
    surgeActivations: result.surgeActivations,
    ghostInputs: result.ghostInputs,
    completed,
    durationMs: Math.max(0, Math.round((replay.endedAt - startUs) / 1000)),
    leniency: replay.settings.leniency,
    device: replay.settings.device,
    tapMode,
    noFail: replay.settings.noFail,
    game: replay.game,
    ranked: eligible,
    status,
    flags: plausibility.flags,
    stats: plausibility.stats,
    claimed: replay.claimed,
    replayKey,
    playedAt: new Date(replay.recordedAt),
  });

  if (personalBest) await dropOldReplays(userId, fp, id);
  const view = (await getPlay(id))!;
  const rank = eligible && status === "ok" ? await rankOf(fp, result.score) : null;
  return { ok: true, value: { ...view, rank, personalBest }, created: true };
}

/** A new personal best supersedes the old ones' replays, unless they're flagged or reported. */
async function dropOldReplays(userId: string, fp: string, keepId: string) {
  const db = await getDb();
  const old = await db
    .select({ id: play.id, key: play.replayKey })
    .from(play)
    .where(and(eq(play.userId, userId), eq(play.fingerprint, fp), ne(play.id, keepId), isNotNull(play.replayKey), inArray(play.status, ["ok", "approved"])));
  for (const o of old) {
    const [reported] = await db.select({ n: count() }).from(scoreReport).where(and(eq(scoreReport.playId, o.id), isNull(scoreReport.resolvedAt)));
    if (reported.n > 0) continue;
    await getStorage().delete(o.key!).catch(() => {});
    await db.update(play).set({ replayKey: null }).where(eq(play.id, o.id));
  }
}

export async function getPlay(id: string): Promise<PlayView | null> {
  const db = await getDb();
  const [row] = await db.select(playColumns).from(play).innerJoin(user, eq(user.id, play.userId)).where(eq(play.id, id)).limit(1);
  return row ? toView(row) : null;
}

/** Players visible on public boards: ranked, not held for review, public profile. */
const onBoard = (fp: string | string[], viewerId?: string | null) =>
  and(
    Array.isArray(fp) ? inArray(play.fingerprint, fp) : eq(play.fingerprint, fp),
    eq(play.ranked, true),
    inArray(play.status, ["ok", "approved"]),
    viewerId ? or(eq(user.profilePublic, true), eq(user.id, viewerId)) : eq(user.profilePublic, true),
  );

/** 1 + how many players have a better best on the board. */
async function rankOf(fp: string, score: number) {
  const db = await getDb();
  const better = db
    .selectDistinctOn([play.userId], { userId: play.userId, score: play.score })
    .from(play)
    .innerJoin(user, eq(user.id, play.userId))
    .where(onBoard(fp))
    .orderBy(play.userId, desc(play.score))
    .as("best");
  const [r] = await db.select({ n: count() }).from(better).where(sql`${better.score} > ${score}`);
  return r.n + 1;
}

/** Mutual follows: the people who follow the viewer back. */
export async function friendIds(viewerId: string): Promise<string[]> {
  const db = await getDb();
  const rows = await db
    .select({ id: follow.followeeId })
    .from(follow)
    .where(and(eq(follow.followerId, viewerId), sql`exists (select 1 from ${follow} f2 where f2.follower_id = ${follow.followeeId} and f2.followee_id = ${viewerId})`));
  return rows.map((r) => r.id);
}

export type BoardEntry = PlayView & { rank: number };

export const BOARD_SORTS = ["score", "accuracy", "date"] as const;
export type BoardSort = (typeof BOARD_SORTS)[number];

export type BoardOptions = {
  viewerId?: string | null;
  /** Only the viewer and their friends. */
  friends?: boolean;
  /** Only plays from this controller ("guitar", "drums", "gamepad", "keyboard", "mixed"). */
  device?: string | null;
  /** "strict": only strict timing. "no-fail-off": hide runs played with NO FAIL. */
  modifier?: "strict" | "no-fail-off" | null;
  sort?: BoardSort;
  limit?: number;
};

/**
 * A chart part's leaderboard: each player's best (by score, earlier wins a tie) among the plays that match the
 * filters, then ordered by `sort`. Places follow that order.
 */
export async function leaderboard(fp: string, opts: BoardOptions = {}): Promise<BoardEntry[]> {
  const db = await getDb();
  let where = onBoard(fp, opts.viewerId);
  if (opts.friends) {
    if (!opts.viewerId) return [];
    where = and(where, inArray(play.userId, [opts.viewerId, ...(await friendIds(opts.viewerId))]));
  }
  if (opts.device) where = and(where, eq(play.device, opts.device));
  if (opts.modifier === "strict") where = and(where, eq(play.leniency, "strict"));
  if (opts.modifier === "no-fail-off") where = and(where, eq(play.noFail, false));
  const best = db
    .selectDistinctOn([play.userId], { ...playColumns, userId: play.userId })
    .from(play)
    .innerJoin(user, eq(user.id, play.userId))
    .where(where)
    .orderBy(play.userId, desc(play.score), asc(play.playedAt))
    .as("best");
  const order =
    opts.sort === "accuracy" ? [desc(best.accuracy), desc(best.score)] : opts.sort === "date" ? [desc(best.playedAt)] : [desc(best.score), asc(best.playedAt)];
  const rows = await db
    .select()
    .from(best)
    .orderBy(...order)
    .limit(Math.min(100, opts.limit ?? 50));
  return rows.map((r, i) => ({ ...toView(r as unknown as PlayRow), rank: i + 1 }));
}

/**
 * A song's top runs since a moment, whichever part they were on: each player's best. Runs count when they were both played
 * and uploaded since then, so neither an old run nor a clock set wrong gets in.
 */
export async function songWeek(songRef: string, since: Date, limit = 5): Promise<BoardEntry[]> {
  const parts = (await songBoards(songRef)).map((b) => b.fingerprint);
  if (parts.length === 0) return [];
  const db = await getDb();
  const best = db
    .selectDistinctOn([play.userId], { ...playColumns, userId: play.userId })
    .from(play)
    .innerJoin(user, eq(user.id, play.userId))
    .where(and(onBoard(parts), gte(play.playedAt, since), gte(play.createdAt, since)))
    .orderBy(play.userId, desc(play.score), asc(play.playedAt))
    .as("best");
  const rows = await db.select().from(best).orderBy(desc(best.score), asc(best.playedAt)).limit(limit);
  return rows.map((r, i) => ({ ...toView(r as unknown as PlayRow), rank: i + 1 }));
}

/** How busy a board is: verified plays on it and how many players made them (public boards' rules). */
export async function boardTotals(fp: string) {
  const db = await getDb();
  const [r] = await db
    .select({ plays: count(), players: sql<number>`count(distinct ${play.userId})`.mapWith(Number) })
    .from(play)
    .innerJoin(user, eq(user.id, play.userId))
    .where(onBoard(fp));
  return { plays: r?.plays ?? 0, players: r?.players ?? 0 };
}

/** Riffover-wide numbers for the leaderboards page. Every verified play counts, ranked or not. */
export async function siteStats() {
  const db = await getDb();
  const [r] = await db
    .select({
      players: sql<number>`count(distinct ${play.userId})`.mapWith(Number),
      plays: count(),
      songs: sql<number>`count(distinct ${play.fingerprint})`.mapWith(Number),
      notesHit: sum(play.hits).mapWith(Number),
      fullCombos: sql<number>`count(*) filter (where ${play.fullCombo})`.mapWith(Number),
      timeMs: sum(play.durationMs).mapWith(Number),
      totalScore: sum(play.score).mapWith(Number),
    })
    .from(play)
    .where(ne(play.status, "removed"));
  return {
    players: r?.players ?? 0,
    plays: r?.plays ?? 0,
    charts: r?.songs ?? 0,
    notesHit: r?.notesHit ?? 0,
    fullCombos: r?.fullCombos ?? 0,
    hoursPlayed: Math.round((r?.timeMs ?? 0) / 3_600_000),
    totalScore: r?.totalScore ?? 0,
  };
}

export const TRENDING_PERIODS = ["week", "month", "year", "all"] as const;
export type TrendingPeriod = (typeof TRENDING_PERIODS)[number];

/** The most played ranked songs over a period, optionally on one instrument. */
export async function trendingSongs(period: TrendingPeriod, instrument?: string | null, limit = 10) {
  const db = await getDb();
  const days = period === "week" ? 7 : period === "month" ? 30 : period === "year" ? 365 : null;
  let where = and(eq(play.ranked, true), inArray(play.status, ["ok", "approved"]));
  if (days) where = and(where, sql`${play.playedAt} > now() - make_interval(days => ${days})`);
  if (instrument) where = and(where, eq(play.instrument, instrument));
  const rows = await db
    .select({ songRef: play.songSource, title: play.songTitle, artist: play.songArtist, plays: count(), players: sql<number>`count(distinct ${play.userId})`.mapWith(Number) })
    .from(play)
    .where(where)
    .groupBy(play.songSource, play.songTitle, play.songArtist)
    .orderBy(desc(count()), asc(play.songTitle))
    .limit(limit);
  return rows;
}

/** The newest verified plays on public boards. */
export async function latestPlays(limit = 12): Promise<PlayView[]> {
  const db = await getDb();
  const rows = await db
    .select(playColumns)
    .from(play)
    .innerJoin(user, eq(user.id, play.userId))
    .where(and(eq(play.ranked, true), inArray(play.status, ["ok", "approved"]), eq(user.profilePublic, true)))
    .orderBy(desc(play.createdAt))
    .limit(limit);
  return rows.map(toView);
}

/** Where a song's page is on this site, from its ref. */
export const songHref = (ref: string | null) =>
  !ref ? null : ref.startsWith("official:") ? `/explore/songs/${ref.slice(9)}` : ref.startsWith("community:") ? `/explore/${ref.slice(10)}` : null;

/* ---------- Profiles ---------- */

export type PartStats = { instrument: string; difficulty: string; plays: number; bestScore: number; bestAccuracy: number; fullCombos: number };
export type ProfileStats = {
  lifetime: { plays: number; songs: number; notesHit: number; accuracy: number | null; fullCombos: number; surgeActivations: number; timePlayedMs: number };
  parts: PartStats[];
  top: PlayView[];
  recent: PlayView[];
  personal: PlayView[];
};

/** A player's stats. Runs held for review count only when `includeHeld` (the player looking at their own). */
export async function profileStats(userId: string, includeHeld = false): Promise<ProfileStats> {
  const db = await getDb();
  const mine = and(eq(play.userId, userId), includeHeld ? ne(play.status, "removed") : inArray(play.status, ["ok", "approved"]));
  const [life] = await db
    .select({
      plays: count(),
      songs: sql<number>`count(distinct lower(${play.songTitle}) || '|' || lower(${play.songArtist}))`.mapWith(Number),
      hits: sum(play.hits).mapWith(Number),
      misses: sum(play.misses).mapWith(Number),
      fullCombos: sql<number>`count(*) filter (where ${play.fullCombo})`.mapWith(Number),
      surge: sum(play.surgeActivations).mapWith(Number),
      time: sum(play.durationMs).mapWith(Number),
    })
    .from(play)
    .where(mine);
  const parts = await db
    .select({
      instrument: play.instrument,
      difficulty: play.difficulty,
      plays: count(),
      bestScore: sql<number>`max(${play.score})`.mapWith(Number),
      bestAccuracy: sql<number>`max(${play.accuracy})`.mapWith(Number),
      fullCombos: sql<number>`count(*) filter (where ${play.fullCombo})`.mapWith(Number),
    })
    .from(play)
    .where(mine)
    .groupBy(play.instrument, play.difficulty);

  // Each chart part's best, then split: ranked charts (top plays) and the player's own learned or imported charts (personal bests).
  const bests = await db
    .selectDistinctOn([play.fingerprint], playColumns)
    .from(play)
    .innerJoin(user, eq(user.id, play.userId))
    .where(mine)
    .orderBy(play.fingerprint, desc(play.score), asc(play.playedAt))
    .limit(500);
  const views = bests.map(toView);
  const rankedSet = new Set<string>();
  for (const v of views) if (await rankedInfo(v.fingerprint)) rankedSet.add(v.fingerprint);
  const recent = await db.select(playColumns).from(play).innerJoin(user, eq(user.id, play.userId)).where(mine).orderBy(desc(play.playedAt)).limit(10);
  const hits = life?.hits ?? 0;
  const misses = life?.misses ?? 0;
  return {
    lifetime: {
      plays: life?.plays ?? 0,
      songs: life?.songs ?? 0,
      notesHit: hits,
      accuracy: hits + misses > 0 ? hits / (hits + misses) : null,
      fullCombos: life?.fullCombos ?? 0,
      surgeActivations: life?.surge ?? 0,
      timePlayedMs: life?.time ?? 0,
    },
    parts: parts.sort(compareParts),
    top: bestPerPart(views.filter((v) => rankedSet.has(v.fingerprint))).slice(0, 10),
    recent: recent.map(toView),
    personal: views.filter((v) => !rankedSet.has(v.fingerprint)).sort((a, b) => b.playedAt.getTime() - a.playedAt.getTime()).slice(0, 10),
  };
}

/**
 * One run per song, part and difficulty: the best. A part can have two ranked charts (a reviewer ranked a
 * regenerated one), and the profile lists the song once. Highest score first; earlier wins a tie.
 */
export function bestPerPart(plays: PlayView[]): PlayView[] {
  const best = new Map<string, PlayView>();
  for (const v of plays) {
    const key = `${v.songRef ?? v.fingerprint}|${v.instrument}|${v.difficulty}`;
    const b = best.get(key);
    if (!b || v.score > b.score || (v.score === b.score && v.playedAt < b.playedAt)) best.set(key, v);
  }
  return [...best.values()].sort((a, b) => b.score - a.score || a.playedAt.getTime() - b.playedAt.getTime());
}

/** Everything about a player's plays, for "download my data". */
export async function exportPlays(userId: string) {
  const db = await getDb();
  const rows = await db.select().from(play).where(eq(play.userId, userId)).orderBy(desc(play.playedAt));
  return rows.map((r) => {
    const { userId, replayKey, reviewedBy, ...rest } = r;
    void userId;
    void reviewedBy;
    return { ...rest, replayKept: replayKey !== null };
  });
}

/** Upload status for /settings/scores: how many plays, when the last one arrived, how many are held for review. */
export async function uploadSummary(userId: string) {
  const db = await getDb();
  const [r] = await db
    .select({
      plays: count(),
      last: sql<Date | null>`max(${play.createdAt})`,
      flagged: sql<number>`count(*) filter (where ${play.status} = 'flagged')`.mapWith(Number),
      ranked: sql<number>`count(*) filter (where ${play.ranked})`.mapWith(Number),
    })
    .from(play)
    .where(eq(play.userId, userId));
  return { plays: r?.plays ?? 0, lastUploadAt: r?.last ? new Date(r.last) : null, flagged: r?.flagged ?? 0, ranked: r?.ranked ?? 0 };
}

/* ---------- Reports and review ---------- */

export async function reportPlay(reporterId: string, playId: string, reason: string): Promise<{ ok: boolean; message: string }> {
  const text = reason.trim().slice(0, 500);
  if (text.length < 3) return { ok: false, message: "Say briefly what looks wrong." };
  const db = await getDb();
  const [p] = await db.select({ userId: play.userId }).from(play).where(eq(play.id, playId)).limit(1);
  if (!p) return { ok: false, message: "That score doesn't exist." };
  if (p.userId === reporterId) return { ok: false, message: "You can't report your own score." };
  await db.insert(scoreReport).values({ id: randomUUID(), playId, reporterId, reason: text }).onConflictDoNothing();
  return { ok: true, message: "Thanks. A reviewer will look at the replay." };
}

export type ReviewItem = PlayView & { stats: unknown; reports: { reason: string; createdAt: Date }[]; hasReplay: boolean };

/** Flagged plays and plays with open reports, oldest first. */
export async function reviewQueue(): Promise<ReviewItem[]> {
  const db = await getDb();
  const reported = db.select({ id: scoreReport.playId }).from(scoreReport).where(isNull(scoreReport.resolvedAt));
  const rows = await db
    .select({ ...playColumns, stats: play.stats, replayKey: play.replayKey })
    .from(play)
    .innerJoin(user, eq(user.id, play.userId))
    .where(or(eq(play.status, "flagged"), inArray(play.id, reported)))
    .orderBy(asc(play.createdAt))
    .limit(100);
  const out: ReviewItem[] = [];
  for (const r of rows) {
    const reports = await db
      .select({ reason: scoreReport.reason, createdAt: scoreReport.createdAt })
      .from(scoreReport)
      .where(and(eq(scoreReport.playId, r.id), isNull(scoreReport.resolvedAt)));
    out.push({ ...toView(r), stats: r.stats, reports, hasReplay: !!r.replayKey });
  }
  return out;
}

/** Approve (fine: back on the boards) or remove (off every board and out of the stats). Resolves its reports. */
export async function reviewPlay(adminId: string, playId: string, action: "approve" | "remove") {
  const db = await getDb();
  const done = await db
    .update(play)
    .set({ status: action === "approve" ? "approved" : "removed", reviewedBy: adminId, reviewedAt: new Date() })
    .where(eq(play.id, playId))
    .returning({ id: play.id });
  await db.update(scoreReport).set({ resolvedAt: new Date() }).where(and(eq(scoreReport.playId, playId), isNull(scoreReport.resolvedAt)));
  return done.length === 1;
}

/** The stored replay, as JSON text (admins, and the player themselves). */
export async function replayText(playId: string): Promise<string | null> {
  const db = await getDb();
  const [p] = await db.select({ key: play.replayKey }).from(play).where(eq(play.id, playId)).limit(1);
  if (!p?.key) return null;
  const bytes = await getStorage().get(p.key);
  return bytes ? gunzipSync(bytes).toString("utf8") : null;
}

export type FriendGhost = { username: string; displayName: string; score: number; steps: [number, number][] };

/**
 * A friend's best run on a chart part, to race: the one just above `above`, else the best of them. Only friends (mutual
 * follows) with a public profile, and only runs that aren't held for review; the caller gets the score over time, not
 * the replay.
 */
export async function friendGhost(viewerId: string, fp: string, above: number): Promise<FriendGhost | null> {
  const friends = await friendIds(viewerId);
  if (friends.length === 0) return null;
  const db = await getDb();
  const rows = await db
    .selectDistinctOn([play.userId], { id: play.id, username: user.username, shown: user.displayUsername, score: play.score })
    .from(play)
    .innerJoin(user, eq(user.id, play.userId))
    .where(and(eq(play.fingerprint, fp), inArray(play.userId, friends), eq(user.profilePublic, true), eq(play.completed, true), inArray(play.status, ["ok", "approved"]), isNotNull(play.replayKey)))
    .orderBy(play.userId, desc(play.score));
  const best = rows.sort((a, b) => a.score - b.score);
  const pick = best.find((r) => r.score > above) ?? best.at(-1);
  if (!pick) return null;
  const text = await replayText(pick.id);
  const parsed = text ? parseReplay(JSON.parse(text)) : null;
  if (!parsed?.ok) return null;
  return { username: pick.username ?? "", displayName: pick.shown ?? pick.username ?? "", score: pick.score, steps: scoreSteps(parsed.replay) };
}

/** Charts that named a catalog or Explore song but aren't ranked: an admin can rank them (an approved upload's chart, say). */
export async function unrankedSongCharts() {
  const db = await getDb();
  const rows = await db
    .select({ fingerprint: play.fingerprint, songSource: play.songSource, title: play.songTitle, artist: play.songArtist, instrument: play.instrument, difficulty: play.difficulty, plays: count() })
    .from(play)
    .where(sql`${play.songSource} like 'community:%' or ${play.songSource} like 'official:%'`)
    .groupBy(play.fingerprint, play.songSource, play.songTitle, play.songArtist, play.instrument, play.difficulty)
    .orderBy(desc(count()))
    .limit(100);
  const out = [];
  for (const r of rows) if (!(await rankedInfo(r.fingerprint))) out.push(r);
  return out;
}

export async function rankChart(adminId: string, fp: string, songRef: string, title: string, artist: string) {
  const db = await getDb();
  const [c] = await db.select().from(chart).where(eq(chart.fingerprint, fp)).limit(1);
  if (!c) return false;
  await db
    .insert(rankedChart)
    .values({ fingerprint: fp, songRef, title, artist, instrument: c.instrument, difficulty: c.difficulty, addedBy: `admin:${adminId}` })
    .onConflictDoNothing();
  // Plays already on this chart that meet the board's rules join it.
  await db
    .update(play)
    .set({ ranked: true })
    .where(and(eq(play.fingerprint, fp), eq(play.completed, true), sql`${play.playable} = ${play.notes}`, ne(play.leniency, "relaxed"), eq(play.tapMode, false)));
  return true;
}
