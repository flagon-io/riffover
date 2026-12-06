import { and, asc, count, eq, gt, inArray, sql } from "drizzle-orm";
import { getDb } from "./db";
import { songlist, songlistItem } from "./db/schema";

/*
 * Favorites and songlists (docs/accounts-and-scores.md#favorites-and-songlists). The game keeps them on the
 * player's computer, signed in or not, and syncs them with POST /me/songlists/sync when signed in:
 * - last write wins, by the client's own `updated_at` (a row is written only when it's new or strictly newer);
 * - deletes are tombstones (`deleted: true`), so they reach every device, and a newer write undeletes;
 * - every write takes the next `rev` from one sequence (songlist_rev), and a client pulls every row after the
 *   highest rev it has seen, lists and songs together.
 * The website's edits (/settings/songlists) are writes like any other: the server's time, and a new rev.
 */

export const FAVORITES = "favorites";
export const FAVORITES_NAME = "Favorites";
export const LIST_ID = /^[a-z0-9-]{1,64}$/;
export const MAX_LISTS_PER_REQUEST = 500;
export const MAX_ITEMS_PER_REQUEST = 5000;
/** Live (not deleted) lists a player can have, Favorites not counted. */
export const MAX_LISTS = 100;
/** Live songs on one list, Favorites included. */
export const MAX_ITEMS_PER_LIST = 5000;
export const NAME_MAX = 60;
export const KEY_MAX = 300;
export const TEXT_MAX = 200;
/** A client clock can run ahead; a timestamp further ahead than this is pulled back, so it can't win forever. */
const FUTURE_SLACK_MS = 5 * 60 * 1000;

export type ListIn = { id: string; name: string; updatedAt: Date; deleted: boolean };
export type ItemIn = { list: string; key: string; title: string; artist: string; addedAt: Date; updatedAt: Date; deleted: boolean };
export type SyncInput = { since: number; lists: ListIn[]; items: ItemIn[] };

export type ListOut = { id: string; name: string; updated_at: string; deleted: boolean };
export type ItemOut = { list: string; key: string; title: string; artist: string; added_at: string; updated_at: string; deleted: boolean };
export type SyncOutput = { rev: number; lists: ListOut[]; items: ItemOut[]; skipped: number };

type Parsed = { ok: true; value: SyncInput } | { ok: false; status: 413 | 422; message: string; errors?: Record<string, string[]> };

const stripControls = (s: string) => s.replace(/[\u0000-\u001f\u007f]/g, "");

function time(v: unknown): Date | null {
  if (typeof v !== "string" || v.length > 40) return null;
  const d = new Date(v);
  return Number.isNaN(d.getTime()) ? null : d;
}

/** Checks a sync request's JSON. Field errors are keyed by dot paths ("items.3.key"). */
export function parseSync(body: unknown): Parsed {
  if (!body || typeof body !== "object" || Array.isArray(body)) return { ok: false, status: 422, message: "The given data was invalid.", errors: { body: ["must be an object"] } };
  const b = body as Record<string, unknown>;
  const errors: Record<string, string[]> = {};
  const fail = (path: string, message: string) => (errors[path] ??= []).push(message);

  let since = 0;
  if (b.since !== undefined && b.since !== null) {
    if (typeof b.since !== "number" || !Number.isSafeInteger(b.since) || b.since < 0) fail("since", "must be a whole number, 0 or more");
    else since = b.since;
  }
  for (const field of ["lists", "items"] as const) if (b[field] !== undefined && b[field] !== null && !Array.isArray(b[field])) fail(field, "must be an array");
  const rawLists = Array.isArray(b.lists) ? b.lists : [];
  const rawItems = Array.isArray(b.items) ? b.items : [];
  if (rawLists.length > MAX_LISTS_PER_REQUEST || rawItems.length > MAX_ITEMS_PER_REQUEST)
    return { ok: false, status: 413, message: `Send at most ${MAX_LISTS_PER_REQUEST} lists and ${MAX_ITEMS_PER_REQUEST} songs in one request.` };

  const lists: ListIn[] = [];
  rawLists.forEach((raw, i) => {
    const p = `lists.${i}`;
    if (!raw || typeof raw !== "object") return fail(p, "must be an object");
    const r = raw as Record<string, unknown>;
    const id = typeof r.id === "string" ? r.id : "";
    if (!LIST_ID.test(id)) fail(`${p}.id`, "must be 1 to 64 lowercase letters, digits or dashes");
    const name = typeof r.name === "string" ? stripControls(r.name).trim() : "";
    if (id !== FAVORITES && (!name || name.length > NAME_MAX)) fail(`${p}.name`, `must be 1 to ${NAME_MAX} characters`);
    const updatedAt = time(r.updated_at);
    if (!updatedAt) fail(`${p}.updated_at`, "must be an ISO 8601 time");
    if (r.deleted !== undefined && typeof r.deleted !== "boolean") fail(`${p}.deleted`, "must be true or false");
    if (updatedAt) lists.push({ id, name: id === FAVORITES ? FAVORITES_NAME : name, updatedAt, deleted: r.deleted === true });
  });

  const items: ItemIn[] = [];
  rawItems.forEach((raw, i) => {
    const p = `items.${i}`;
    if (!raw || typeof raw !== "object") return fail(p, "must be an object");
    const r = raw as Record<string, unknown>;
    const list = typeof r.list === "string" ? r.list : "";
    if (!LIST_ID.test(list)) fail(`${p}.list`, "must be a list id");
    const key = typeof r.key === "string" ? r.key : "";
    if (!key || key.length > KEY_MAX) fail(`${p}.key`, `must be 1 to ${KEY_MAX} characters`);
    const text = (field: "title" | "artist") => {
      const v = r[field];
      if (v === undefined || v === null) return "";
      if (typeof v !== "string" || v.length > TEXT_MAX) {
        fail(`${p}.${field}`, `must be text of at most ${TEXT_MAX} characters`);
        return "";
      }
      return stripControls(v).trim();
    };
    const title = text("title");
    const artist = text("artist");
    const updatedAt = time(r.updated_at);
    if (!updatedAt) fail(`${p}.updated_at`, "must be an ISO 8601 time");
    const addedAt = r.added_at === undefined || r.added_at === null ? updatedAt : time(r.added_at);
    if (!addedAt) fail(`${p}.added_at`, "must be an ISO 8601 time");
    if (r.deleted !== undefined && typeof r.deleted !== "boolean") fail(`${p}.deleted`, "must be true or false");
    if (updatedAt && addedAt) items.push({ list, key, title, artist, addedAt, updatedAt, deleted: r.deleted === true });
  });

  if (Object.keys(errors).length) return { ok: false, status: 422, message: "The given data was invalid.", errors };
  return { ok: true, value: { since, lists, items } };
}

const iso = (d: Date) => d.toISOString();
const listOut = (r: typeof songlist.$inferSelect): ListOut => ({ id: r.id, name: r.name, updated_at: iso(r.updatedAt), deleted: r.deleted });
const itemOut = (r: typeof songlistItem.$inferSelect): ItemOut => ({
  list: r.listId,
  key: r.songKey,
  title: r.title,
  artist: r.artist,
  added_at: iso(r.addedAt),
  updated_at: iso(r.updatedAt),
  deleted: r.deleted,
});

/** Only the newest of several writes to the same row in one request (one statement can't write a row twice). */
function newestBy<T extends { updatedAt: Date }>(rows: T[], key: (r: T) => string) {
  const out = new Map<string, T>();
  for (const r of rows) {
    const k = key(r);
    const had = out.get(k);
    if (!had || r.updatedAt.getTime() > had.updatedAt.getTime()) out.set(k, r);
  }
  return [...out.values()];
}

const nextRev = sql`nextval('songlist_rev')`;
const CHUNK = 500;
const chunks = <T>(rows: T[]) => Array.from({ length: Math.ceil(rows.length / CHUNK) }, (_, i) => rows.slice(i * CHUNK, (i + 1) * CHUNK));

/** Applies a client's changes (lists first, then songs) and answers every row written after `since`. */
export async function sync(userId: string, input: SyncInput): Promise<SyncOutput> {
  const now = Date.now();
  const clamp = (d: Date) => (d.getTime() > now + FUTURE_SLACK_MS ? new Date(now + FUTURE_SLACK_MS) : d);
  let skipped = 0;
  const db = await getDb();

  if (input.lists.length || input.items.length) {
    await db.transaction(async (tx) => {
      // One sync per player at a time, so the limits below count what's really there.
      await tx.execute(sql`select pg_advisory_xact_lock(hashtext(${`songlists:${userId}`}))`);

      const existing = new Map((await tx.select().from(songlist).where(eq(songlist.userId, userId))).map((r) => [r.id, r]));
      let liveLists = [...existing.values()].filter((r) => !r.deleted && r.kind !== "favorites").length;

      // Lists: tombstones first, so a request that deletes one list and makes another fits under the limit.
      const incoming = newestBy(
        input.lists.map((l) => ({ ...l, updatedAt: clamp(l.updatedAt) })),
        (l) => l.id,
      ).sort((a, b) => Number(b.deleted) - Number(a.deleted));
      const listWrites: (typeof songlist.$inferInsert)[] = [];
      for (const l of incoming) {
        const had = existing.get(l.id);
        if (l.id === FAVORITES) {
          // Always there, always named Favorites, never deleted: only ever created.
          if (!had) listWrites.push({ userId, id: FAVORITES, name: FAVORITES_NAME, kind: "favorites", updatedAt: l.updatedAt, deleted: false });
          continue;
        }
        if (had && l.updatedAt.getTime() <= had.updatedAt.getTime()) continue;
        const wasLive = !!had && !had.deleted;
        if (!l.deleted && !wasLive) {
          if (liveLists >= MAX_LISTS) {
            skipped++;
            continue;
          }
          liveLists++;
        } else if (l.deleted && wasLive) liveLists--;
        listWrites.push({ userId, id: l.id, name: l.name, kind: "list", updatedAt: l.updatedAt, deleted: l.deleted });
      }
      // Songs on Favorites make it when it isn't there yet.
      if (!existing.has(FAVORITES) && !listWrites.some((w) => w.id === FAVORITES) && input.items.some((i) => i.list === FAVORITES))
        listWrites.push({ userId, id: FAVORITES, name: FAVORITES_NAME, kind: "favorites", updatedAt: new Date(now), deleted: false });
      for (const rows of chunks(listWrites)) {
        await tx
          .insert(songlist)
          .values(rows)
          .onConflictDoUpdate({
            target: [songlist.userId, songlist.id],
            set: { name: sql`excluded.name`, updatedAt: sql`excluded.updated_at`, deleted: sql`excluded.deleted`, rev: nextRev },
            setWhere: sql`${songlist.updatedAt} < excluded.updated_at`,
          });
      }
      const lists = new Set([...existing.keys(), ...listWrites.map((w) => w.id)]);

      // Songs: skip those on lists that don't exist; then last write wins against what's stored.
      const items = newestBy(
        input.items.map((i) => ({ ...i, updatedAt: clamp(i.updatedAt), addedAt: clamp(i.addedAt) })),
        (i) => `${i.list}\n${i.key}`,
      ).filter((i) => {
        if (lists.has(i.list)) return true;
        skipped++;
        return false;
      });
      if (!items.length) return;
      const byList = new Map<string, ItemIn[]>();
      for (const i of items) byList.set(i.list, [...(byList.get(i.list) ?? []), i]);
      const liveCounts = new Map(
        (
          await tx
            .select({ list: songlistItem.listId, n: count() })
            .from(songlistItem)
            .where(and(eq(songlistItem.userId, userId), eq(songlistItem.deleted, false), inArray(songlistItem.listId, [...byList.keys()])))
            .groupBy(songlistItem.listId)
        ).map((r) => [r.list, Number(r.n)]),
      );
      const itemWrites: (typeof songlistItem.$inferInsert)[] = [];
      for (const [list, group] of byList) {
        const stored = new Map<string, { updatedAt: Date; deleted: boolean }>();
        for (const keys of chunks(group.map((i) => i.key))) {
          const rows = await tx
            .select({ key: songlistItem.songKey, updatedAt: songlistItem.updatedAt, deleted: songlistItem.deleted })
            .from(songlistItem)
            .where(and(eq(songlistItem.userId, userId), eq(songlistItem.listId, list), inArray(songlistItem.songKey, keys)));
          for (const r of rows) stored.set(r.key, r);
        }
        let live = liveCounts.get(list) ?? 0;
        for (const i of group.sort((a, b) => Number(b.deleted) - Number(a.deleted))) {
          const had = stored.get(i.key);
          if (had && i.updatedAt.getTime() <= had.updatedAt.getTime()) continue;
          const wasLive = !!had && !had.deleted;
          if (!i.deleted && !wasLive) {
            if (live >= MAX_ITEMS_PER_LIST) {
              skipped++;
              continue;
            }
            live++;
          } else if (i.deleted && wasLive) live--;
          itemWrites.push({ userId, listId: list, songKey: i.key, title: i.title, artist: i.artist, addedAt: i.addedAt, updatedAt: i.updatedAt, deleted: i.deleted });
        }
      }
      for (const rows of chunks(itemWrites)) {
        await tx
          .insert(songlistItem)
          .values(rows)
          .onConflictDoUpdate({
            target: [songlistItem.userId, songlistItem.listId, songlistItem.songKey],
            set: {
              title: sql`excluded.title`,
              artist: sql`excluded.artist`,
              addedAt: sql`excluded.added_at`,
              updatedAt: sql`excluded.updated_at`,
              deleted: sql`excluded.deleted`,
              rev: nextRev,
            },
            setWhere: sql`${songlistItem.updatedAt} < excluded.updated_at`,
          });
      }
    });
  }

  return { ...(await changesSince(userId, input.since)), skipped };
}

/**
 * Every row written after `since`, and the highest rev now. A `since` ahead of anything the server has (a
 * client that synced with another server, or a restored database) answers everything, so nothing is lost.
 */
export async function changesSince(userId: string, since: number): Promise<Omit<SyncOutput, "skipped">> {
  const db = await getDb();
  const maxRev = (table: typeof songlist | typeof songlistItem) =>
    db
      .select({ rev: sql<string | number | null>`max(${table.rev})` })
      .from(table)
      .where(eq(table.userId, userId))
      .then(([r]) => (r?.rev === null || r?.rev === undefined ? null : Number(r.rev)));
  const [a, b] = await Promise.all([maxRev(songlist), maxRev(songlistItem)]);
  const max = a === null && b === null ? null : Math.max(a ?? 0, b ?? 0);
  if (max === null) return { rev: since, lists: [], items: [] };
  const after = since > max ? 0 : since;
  const [lists, items] = await Promise.all([
    db
      .select()
      .from(songlist)
      .where(and(eq(songlist.userId, userId), gt(songlist.rev, after)))
      .orderBy(asc(songlist.rev)),
    db
      .select()
      .from(songlistItem)
      .where(and(eq(songlistItem.userId, userId), gt(songlistItem.rev, after)))
      .orderBy(asc(songlistItem.rev)),
  ]);
  return { rev: max, lists: lists.map(listOut), items: items.map(itemOut) };
}

/* ---------- The website's view and edits (/settings/songlists) ---------- */

export type SongView = { key: string; title: string; artist: string; addedAt: Date };
export type SonglistView = { id: string; name: string; favorites: boolean; updatedAt: Date; songs: SongView[] };

/** A player's live lists, Favorites first and then by name, each with its live songs (newest first). */
export async function listSonglists(userId: string): Promise<SonglistView[]> {
  const db = await getDb();
  const [lists, items] = await Promise.all([
    db
      .select()
      .from(songlist)
      .where(and(eq(songlist.userId, userId), eq(songlist.deleted, false))),
    db
      .select({ list: songlistItem.listId, key: songlistItem.songKey, title: songlistItem.title, artist: songlistItem.artist, addedAt: songlistItem.addedAt })
      .from(songlistItem)
      .where(and(eq(songlistItem.userId, userId), eq(songlistItem.deleted, false))),
  ]);
  const songs = new Map<string, SongView[]>();
  for (const i of items) songs.set(i.list, [...(songs.get(i.list) ?? []), { key: i.key, title: i.title, artist: i.artist, addedAt: i.addedAt }]);
  return lists
    .map((l) => ({
      id: l.id,
      name: l.name,
      favorites: l.kind === "favorites",
      updatedAt: l.updatedAt,
      songs: (songs.get(l.id) ?? []).sort((a, b) => b.addedAt.getTime() - a.addedAt.getTime()),
    }))
    .sort((a, b) => Number(b.favorites) - Number(a.favorites) || a.name.localeCompare(b.name, "en", { sensitivity: "base" }));
}

/**
 * A website edit's time: now, or a millisecond after the stored time when a client clock ran ahead, so the
 * edit always wins against what it changes. Milliseconds, as clients compare them.
 */
const editTime = (column: typeof songlist.updatedAt | typeof songlistItem.updatedAt) => sql`greatest(date_trunc('milliseconds', now()), ${column} + interval '1 millisecond')`;

export type EditResult = { ok: true } | { ok: false; message: string };

export async function renameSonglist(userId: string, id: string, input: string): Promise<EditResult> {
  if (id === FAVORITES) return { ok: false, message: "Favorites keeps its name." };
  const name = stripControls(String(input)).trim();
  if (!name || name.length > NAME_MAX) return { ok: false, message: `A name is 1 to ${NAME_MAX} characters.` };
  const db = await getDb();
  const done = await db
    .update(songlist)
    .set({ name, updatedAt: editTime(songlist.updatedAt), rev: nextRev })
    .where(and(eq(songlist.userId, userId), eq(songlist.id, id), eq(songlist.deleted, false)))
    .returning({ id: songlist.id });
  return done.length ? { ok: true } : { ok: false, message: "That list isn't there anymore." };
}

export async function deleteSonglist(userId: string, id: string): Promise<EditResult> {
  if (id === FAVORITES) return { ok: false, message: "Favorites can't be deleted." };
  const db = await getDb();
  const done = await db
    .update(songlist)
    .set({ deleted: true, updatedAt: editTime(songlist.updatedAt), rev: nextRev })
    .where(and(eq(songlist.userId, userId), eq(songlist.id, id), eq(songlist.deleted, false)))
    .returning({ id: songlist.id });
  return done.length ? { ok: true } : { ok: false, message: "That list was already deleted." };
}

export async function removeSong(userId: string, listId: string, key: string): Promise<EditResult> {
  const db = await getDb();
  const done = await db
    .update(songlistItem)
    .set({ deleted: true, updatedAt: editTime(songlistItem.updatedAt), rev: nextRev })
    .where(and(eq(songlistItem.userId, userId), eq(songlistItem.listId, listId), eq(songlistItem.songKey, key), eq(songlistItem.deleted, false)))
    .returning({ key: songlistItem.songKey });
  return done.length ? { ok: true } : { ok: false, message: "That song was already removed." };
}
