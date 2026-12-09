/**
 * Limits on trying room codes, per client address, so rooms can't be found by guessing codes: a client may
 * fail to join (`not-found` or `full`) `JOIN_FAILURES` times and open `ROOM_OPENS` rooms in any
 * `LIMIT_WINDOW_MS`; past that its `hello` gets `slow-down` until the oldest attempt is out of the window.
 *
 * An IPv6 client is its /64 (see `clientKey`), and its /48 counts too, with `WIDE_LIMIT_FACTOR` times the
 * budget: one connection given a /56 or a /48 holds many /64s, and mustn't multiply its guesses by them,
 * while neighbours sharing a /48 only meet the looser limit together. IPv4 addresses have one tier.
 *
 * Every join takes a slot up front and gives it back once it's known not to count (it got in, rejoined, or
 * failed for another reason), so joins sent all at once can't get past the limit before their answers come.
 * A join that's never answered (the socket closed first) keeps its slot.
 */
import type { ErrorCode } from "./protocol.ts";

/** Failed joins (`not-found`, `full`) allowed per client in a window. */
export const JOIN_FAILURES = 10;
/** Rooms a client may open in a window. */
export const ROOM_OPENS = 20;
/** The window both limits count in: ten minutes. */
export const LIMIT_WINDOW_MS = 600_000;
/**
 * How many /64s' worth of attempts a whole /48 gets. Four: a household or office on one /48 can have a few
 * PCs on separate /64s each use its full budget, while a connection with 65,536 /64s still gets only 40
 * failed joins in ten minutes instead of 655,360.
 */
export const WIDE_LIMIT_FACTOR = 4;

/** A sliding-window limiter: at most `limit` slots per key in any `windowMs`. */
export class WindowLimiter {
  readonly limit: number;
  readonly windowMs: number;
  private readonly now: () => number;
  private readonly slots = new Map<string, number[]>();
  private lastSweep: number;

  constructor(limit: number, windowMs: number, now: () => number = Date.now) {
    this.limit = limit;
    this.windowMs = windowMs;
    this.now = now;
    this.lastSweep = now();
  }

  /** Takes a slot for `key`; false, taking nothing, when `key` has used all its slots in the window. */
  take(key: string): boolean {
    const now = this.now();
    this.sweep(now);
    const times = this.live(key, now);
    if (times.length >= this.limit) return false;
    times.push(now);
    this.slots.set(key, times);
    return true;
  }

  /** Gives back `key`'s newest slot: an attempt that turned out not to count. */
  refund(key: string): void {
    const times = this.slots.get(key);
    if (!times) return;
    times.pop();
    if (times.length === 0) this.slots.delete(key);
  }

  /** How many slots `key` has left in the window. */
  remaining(key: string): number {
    return Math.max(0, this.limit - this.live(key, this.now()).length);
  }

  /** The slot times of every key with one in the window, oldest first: for a host to keep. */
  snapshot(): Record<string, number[]> {
    const now = this.now();
    const out: Record<string, number[]> = {};
    for (const key of [...this.slots.keys()]) {
      const times = this.live(key, now);
      if (times.length > 0) out[key] = [...times];
    }
    return out;
  }

  /** Puts back what `snapshot` returned. */
  restore(snapshot: Record<string, number[]>): void {
    this.slots.clear();
    for (const [key, times] of Object.entries(snapshot)) {
      if (Array.isArray(times)) this.slots.set(key, times.filter((t) => typeof t === "number").slice(-this.limit));
    }
  }

  /** When the newest slot of any key leaves the window, or null when no key has one. */
  get clearAt(): number | null {
    let newest = -Infinity;
    for (const times of this.slots.values()) if (times.length) newest = Math.max(newest, times[times.length - 1]);
    return newest === -Infinity ? null : newest + this.windowMs;
  }

  /** `key`'s slots still in the window (and forgets the rest). */
  private live(key: string, now: number): number[] {
    const times = this.slots.get(key);
    if (!times) return [];
    let expired = 0;
    while (expired < times.length && times[expired] <= now - this.windowMs) expired++;
    if (expired > 0) times.splice(0, expired);
    if (times.length === 0) this.slots.delete(key);
    return times;
  }

  /** Forgets every key whose slots are all out of the window, at most once a window. */
  private sweep(now: number): void {
    if (now - this.lastSweep < this.windowMs) return;
    this.lastSweep = now;
    for (const key of [...this.slots.keys()]) this.live(key, now);
  }
}

/** What a `hello` tries: joining a room by its code, or opening one. */
export type Attempt = "join" | "open";

/** Whether a join that ended with `outcome` (null: it got in) counts as a failed attempt. */
export function countsAsFailedJoin(outcome: ErrorCode | null): boolean {
  return outcome === "not-found" || outcome === "full";
}

export interface ClientLimitsSnapshot {
  join: Record<string, number[]>;
  open: Record<string, number[]>;
  /** The /48s' counts. */
  wideJoin?: Record<string, number[]>;
  wideOpen?: Record<string, number[]>;
}

/** Both limits, per client address (and per /48 for an IPv6 one's /64, see `wideKey`). */
export class ClientLimits {
  readonly joins: WindowLimiter;
  readonly opens: WindowLimiter;
  readonly wideJoins: WindowLimiter;
  readonly wideOpens: WindowLimiter;

  constructor(
    now: () => number = Date.now,
    limits: { joinFailures?: number; roomOpens?: number; windowMs?: number; wideFactor?: number } = {},
  ) {
    const windowMs = limits.windowMs ?? LIMIT_WINDOW_MS;
    const joinFailures = limits.joinFailures ?? JOIN_FAILURES;
    const roomOpens = limits.roomOpens ?? ROOM_OPENS;
    const wide = limits.wideFactor ?? WIDE_LIMIT_FACTOR;
    this.joins = new WindowLimiter(joinFailures, windowMs, now);
    this.opens = new WindowLimiter(roomOpens, windowMs, now);
    this.wideJoins = new WindowLimiter(joinFailures * wide, windowMs, now);
    this.wideOpens = new WindowLimiter(roomOpens * wide, windowMs, now);
  }

  /** Takes a slot for an attempt (in the client's /48 too, if it has one); false, taking nothing, when the client must slow down. */
  take(client: string, attempt: Attempt): boolean {
    const [own, group] = attempt === "join" ? [this.joins, this.wideJoins] : [this.opens, this.wideOpens];
    const wide = wideKey(client);
    if (wide !== null && group.remaining(wide) === 0) return false;
    if (!own.take(client)) return false;
    if (wide !== null) group.take(wide);
    return true;
  }

  /** An attempt's outcome (an error code, or null when it got in): a join that doesn't count gives its slot back. */
  settle(client: string, attempt: Attempt, outcome: ErrorCode | null): void {
    if (attempt !== "join" || countsAsFailedJoin(outcome)) return;
    this.joins.refund(client);
    const wide = wideKey(client);
    if (wide !== null) this.wideJoins.refund(wide);
  }

  snapshot(): ClientLimitsSnapshot {
    return {
      join: this.joins.snapshot(),
      open: this.opens.snapshot(),
      wideJoin: this.wideJoins.snapshot(),
      wideOpen: this.wideOpens.snapshot(),
    };
  }

  restore(snapshot: Partial<ClientLimitsSnapshot>): void {
    this.joins.restore(snapshot.join ?? {});
    this.opens.restore(snapshot.open ?? {});
    this.wideJoins.restore(snapshot.wideJoin ?? {});
    this.wideOpens.restore(snapshot.wideOpen ?? {});
  }

  /** When every slot has left the window, or null when there are none. */
  get clearAt(): number | null {
    const times = [this.joins, this.opens, this.wideJoins, this.wideOpens]
      .map((l) => l.clearAt)
      .filter((t): t is number => t !== null);
    return times.length ? Math.max(...times) : null;
  }
}

/** Where a host's limits for a hello's slot were reached: the address's own store, this process's fallback, or neither. */
export type SlotWhere = "object" | "local";

/**
 * Takes a slot for a hello from the address's shared store (`remote`: on Cloudflare, its `LimitObject`); when
 * that can't be reached (it throws or rejects), counts in `local` instead: looser, as each process counts
 * apart, but never no limit at all.
 */
export async function takeSlot(
  remote: () => Promise<boolean>,
  local: ClientLimits,
  client: string,
  attempt: Attempt,
): Promise<{ ok: boolean; where: SlotWhere }> {
  let pending: Promise<boolean>;
  try {
    pending = remote();
  } catch (error) {
    pending = Promise.reject(error);
  }
  return pending.then(
    (ok) => ({ ok, where: "object" as const }),
    () => ({ ok: local.take(client, attempt), where: "local" as const }),
  );
}

/**
 * Settles a hello's slot where it was taken (see `takeSlot`): a join that got in, or failed other than
 * `not-found`/`full`, gives its slot back. Nothing to do for a slot that wasn't taken (`where` null). A
 * failing `remote` is ignored: its slot just stays until the window passes.
 */
export function settleSlot(
  where: SlotWhere | null,
  remote: () => Promise<void>,
  local: ClientLimits,
  client: string,
  attempt: Attempt,
  outcome: ErrorCode | null,
): Promise<void> | undefined {
  if (attempt !== "join" || where === null || countsAsFailedJoin(outcome)) return undefined;
  if (where === "local") {
    local.settle(client, attempt, outcome);
    return undefined;
  }
  return remote().catch(() => {});
}

/**
 * The key a client is limited by: an IPv4 address as is (an IPv4-mapped IPv6 one as IPv4), and an IPv6
 * address by its /64, since one connection usually gets a whole /64.
 */
export function clientKey(address: string | null | undefined): string {
  let ip = (address ?? "").trim().toLowerCase();
  if (ip.startsWith("[") && ip.includes("]")) ip = ip.slice(1, ip.indexOf("]"));
  const zone = ip.indexOf("%");
  if (zone >= 0) ip = ip.slice(0, zone);
  if (ip.startsWith("::ffff:") && ip.includes(".")) return ip.slice(7);
  if (!ip.includes(":")) return ip || "unknown";
  const groups = expandIpv6(ip);
  return groups ? `${groups.slice(0, 4).join(":")}::/64` : ip;
}

/**
 * The /48 an IPv6 client key (`a:b:c:d::/64`, from `clientKey`) belongs to, or null for any other key (IPv4,
 * `unknown`): the wider tier of the limits.
 */
export function wideKey(client: string): string | null {
  const m = /^([0-9a-f]{1,4}:[0-9a-f]{1,4}:[0-9a-f]{1,4}):[0-9a-f]{1,4}::\/64$/.exec(client);
  return m ? `${m[1]}::/48` : null;
}

/**
 * Which shared store holds a client's counts, so every key its slots count under (its own and its /48) is
 * in one place: the /48 for an IPv6 client, the client key itself otherwise.
 */
export function limitGroup(client: string): string {
  return wideKey(client) ?? client;
}

function expandIpv6(ip: string): string[] | null {
  const halves = ip.split("::");
  if (halves.length > 2) return null;
  const head = halves[0] ? halves[0].split(":") : [];
  const tail = halves.length === 2 && halves[1] ? halves[1].split(":") : [];
  const fill = 8 - head.length - tail.length;
  if (fill < 0 || (halves.length === 1 && fill !== 0)) return null;
  const groups = [...head, ...Array<string>(fill).fill("0"), ...tail];
  if (!groups.every((g) => /^[0-9a-f]{1,4}$/.test(g))) return null;
  return groups.map((g) => g.replace(/^0+(?=.)/, ""));
}
