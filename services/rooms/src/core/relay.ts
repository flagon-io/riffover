/**
 * The room relay with no host in it: room codes, membership, forwarding and limits. A host adapter (the Node
 * WebSocket server, the Durable Object) turns its sockets into `Connection`s and drives the relay with three
 * events: `open`, `message` and `close`.
 *
 * A socket that closes without `bye` leaves its PC in the room as away for `AWAY_MS`, holding its place (and
 * the host's role), so a game that crashed can rejoin with the `rejoin` secret from its last `room` message.
 * Away PCs whose time is up are removed lazily, whenever the relay next handles an event for their room.
 *
 * The room outlives its host: when the host leaves, runs out of time, or has been away `HOST_AWAY_MS` while
 * another PC is here, the room passes to the PC that joined first among those that may host (signed in, where
 * opening a room needs an account; any PC otherwise), preferring one that's here. With none, it closes
 * (`host-left`). The host can also pass it on itself with `host`.
 */
import { TokenBucket } from "./bucket.ts";
import { newCode as randomCode, normalizeCode } from "./codes.ts";
import type { Attempt, ClientLimits } from "./limit.ts";
import {
  type ErrorCode,
  type IncomingMessage,
  type PcInfo,
  type RoomMessage,
  AWAY_MS,
  HOST_AWAY_MS,
  HOST_ONLY_TYPES,
  MAX_PCS,
  RATE_BURST,
  RATE_PER_SECOND,
  errorMessage,
  guestName,
  parseMessage,
  readHello,
} from "./protocol.ts";
import { type Verify, guestsOnly } from "./verify.ts";

/** One PC's socket, as the relay sees it. */
export interface Connection {
  send(text: string): void;
  close(code: number, reason: string): void;
}

/** A PC as kept for a rebuild: who it is and its rejoin secret. */
export interface SavedPc {
  id: number;
  name: string;
  signedIn: boolean;
  token: string;
}

/** What a room needs to be rebuilt after its sockets were put away (Durable Object hibernation). */
export interface RoomMeta {
  code: string;
  host: number;
  nextId: number;
  /** The away PCs, each until when (relay clock) it may rejoin. Absent when nobody is away. */
  away?: (SavedPc & { until: number })[];
}

export interface RelayHooks {
  /** A PC joined or rejoined a room. The Durable Object keeps this with the socket. */
  joined?(conn: Connection, code: string, pc: SavedPc): void;
  /** A room opened, its next PC id moved on, or a PC went away, rejoined or ran out of time. */
  roomSaved?(meta: RoomMeta): void;
  /** A room is gone: its last PC left, or its host left with nobody to take over. */
  roomDropped?(code: string): void;
}

export interface RelayOptions {
  /** Who a sign-in token belongs to. Default: everyone is a guest. */
  verify?: Verify;
  /**
   * Whether opening a room needs a token `verify` accepts (else `sign-in`). True wherever tokens can be
   * checked (an API is configured); off for local development, where anyone may open a room. Joining never
   * needs an account. Default false.
   */
  requireAccountToOpen?: boolean;
  /** Whether the relay speaks to this game build. Every build is accepted for now. */
  acceptBuild?: (build: string | null) => boolean;
  /** The relay's clock, ms since the Unix epoch. */
  now?: () => number;
  /** A candidate code for a new room; the relay retries when it's taken. */
  newCode?: () => string;
  /**
   * Limits on trying room codes per client (limit.ts), for the client given to `open`: a `hello` past them
   * gets `slow-down`. Default: none (the Cloudflare Worker checks them before a room's object sees the PC).
   */
  limits?: ClientLimits;
  hooks?: RelayHooks;
}

interface Member {
  id: number;
  name: string;
  signedIn: boolean;
  token: string;
  /** Null while away. */
  conn: Connection | null;
  /** While away: when its time is up (relay clock). */
  until: number;
}

interface Room {
  code: string;
  host: number;
  nextId: number;
  members: Map<number, Member>;
}

interface Peer {
  conn: Connection;
  /** new: waiting for hello; hello: checking its token; in: in a room. */
  phase: "new" | "hello" | "in";
  bucket: TokenBucket;
  /** Messages that came while hello was being checked, handled in order once it's in. */
  pending: IncomingMessage[];
  room?: Room;
  id?: number;
  /** Who the PC is to the limits (its address's key), when the host gave one. */
  client?: string;
  /** The attempt this PC's `hello` took a slot for, until its outcome is known. */
  attempt?: Attempt;
  /** Its address is over the limits: only a rejoin with a member's secret gets in (see `open`). */
  rejoinOnly?: boolean;
}

const acceptAnyBuild = () => true;

export class Relay {
  private readonly peers = new Map<Connection, Peer>();
  private readonly rooms = new Map<string, Room>();
  private readonly verify: Verify;
  private readonly acceptBuild: (build: string | null) => boolean;
  private readonly requireAccountToOpen: boolean;
  private readonly now: () => number;
  private readonly newCode: () => string;
  private readonly limits: ClientLimits | undefined;
  private readonly hooks: RelayHooks;

  constructor(options: RelayOptions = {}) {
    this.verify = options.verify ?? guestsOnly;
    this.acceptBuild = options.acceptBuild ?? acceptAnyBuild;
    this.requireAccountToOpen = options.requireAccountToOpen ?? false;
    this.now = options.now ?? Date.now;
    this.newCode = options.newCode ?? (() => randomCode());
    this.limits = options.limits;
    this.hooks = options.hooks ?? {};
  }

  /**
   * A socket opened. Its first message must be `hello`. `client` is its address's key for the limits.
   * `rejoinOnly`: the host found its address over the limits, so its `hello` gets in only as a rejoin with a
   * member's secret and slows down otherwise (the Cloudflare Worker, which can't check the secret itself).
   */
  open(conn: Connection, client?: string, rejoinOnly = false): void {
    this.expire();
    const peer = this.newPeer(conn);
    if (client !== undefined) peer.client = client;
    if (rejoinOnly) peer.rejoinOnly = true;
    this.peers.set(conn, peer);
  }

  /** Removes the away PCs whose time is up, in every room. */
  expire(): void {
    for (const room of [...this.rooms.values()]) this.expireRoom(room);
  }

  /** A frame arrived. Resolves once it's handled (a `hello` waits for its token check). */
  async message(conn: Connection, data: string | ArrayBuffer | ArrayBufferView): Promise<void> {
    const peer = this.peers.get(conn);
    if (!peer) return;
    if (peer.room) {
      this.expireRoom(peer.room);
      if (this.peers.get(conn) !== peer) return; // the room closed: its host ran out of time
    }
    if (!peer.bucket.take(this.now())) return this.fail(peer, "rate");
    const message = parseMessage(data);
    if (!message) return this.fail(peer, "bad-message");
    switch (peer.phase) {
      case "new":
        if (message.type !== "hello") return this.fail(peer, "bad-message");
        peer.phase = "hello";
        return this.hello(peer, message);
      case "hello":
        peer.pending.push(message);
        return;
      case "in":
        return this.dispatch(peer, message);
    }
  }

  /** The socket closed without `bye`: the PC stays in its room as away until it rejoins or its time is up. */
  close(conn: Connection): void {
    const peer = this.peers.get(conn);
    if (!peer) return;
    this.peers.delete(conn);
    if (peer.phase !== "in") return;
    const room = peer.room!;
    this.expireRoom(room);
    const member = room.members.get(peer.id!);
    if (this.rooms.get(room.code) !== room || member?.conn !== conn) return;
    member.conn = null;
    member.until = this.now() + AWAY_MS;
    this.save(room);
    this.broadcastRoom(room);
  }

  /**
   * Rebuilds a room from what was kept (Durable Object hibernation): its code, host and next id, its away PCs,
   * and each socket still open with the PC it belongs to (a PC kept without a rejoin secret gets a new one).
   * Away PCs whose time is up are removed; a room whose host is neither here nor away passes on (or closes) as if
   * the host just left.
   */
  restore(meta: RoomMeta, pcs: { conn: Connection; pc: PcInfo & { token?: string } }[]): void {
    const room: Room = { code: meta.code, host: meta.host, nextId: meta.nextId, members: new Map() };
    for (const { conn, pc } of pcs) {
      const { id, name, signedIn } = pc;
      room.members.set(id, { id, name, signedIn, token: pc.token ?? newToken(), conn, until: 0 });
      const peer = this.newPeer(conn);
      peer.phase = "in";
      peer.room = room;
      peer.id = id;
      this.peers.set(conn, peer);
    }
    for (const { id, name, signedIn, token, until } of meta.away ?? []) {
      if (!room.members.has(id)) room.members.set(id, { id, name, signedIn, token, conn: null, until });
    }
    this.rooms.set(room.code, room);
    this.expireRoom(room);
  }

  /** How many rooms are open. */
  get roomCount(): number {
    return this.rooms.size;
  }

  /** A room's code, host and PCs, or undefined when there's no such room. */
  room(code: string): { code: string; host: number; pcs: PcInfo[] } | undefined {
    const room = this.rooms.get(code);
    return room && { code: room.code, host: room.host, pcs: this.pcs(room) };
  }

  private newPeer(conn: Connection): Peer {
    return { conn, phase: "new", bucket: new TokenBucket(RATE_PER_SECOND, RATE_BURST, this.now()), pending: [] };
  }

  private async hello(peer: Peer, message: IncomingMessage): Promise<void> {
    const hello = readHello(message);
    if (!hello) return this.fail(peer, "bad-message");
    if (!this.acceptBuild(hello.build ?? null)) return this.fail(peer, "build");

    const joining = hello.room !== null && hello.room !== undefined;
    const code = joining ? normalizeCode(hello.room!) : null;
    let found = code ? this.rooms.get(code) : undefined;
    if (found) {
      this.expireRoom(found);
      if (this.rooms.get(found.code) !== found) found = undefined;
    }

    // A PC coming back with its rejoin secret is never limited: on a shared address, others' wrong codes
    // mustn't keep it out of its own room. Nothing is learned from trying, as the secret is 128 random bits.
    const returning = found && hello.rejoin ? [...found.members.values()].find((m) => m.token === hello.rejoin) : undefined;
    if (returning) return this.rejoin(peer, found!, returning);
    // Let through an over-the-limit address only to rejoin (the Worker): anything else, room or not, slows down.
    if (peer.rejoinOnly) return this.fail(peer, "slow-down");

    if (this.limits && peer.client !== undefined) {
      const attempt: Attempt = joining ? "join" : "open";
      if (!this.limits.take(peer.client, attempt)) return this.fail(peer, "slow-down");
      peer.attempt = attempt;
    }

    if (joining) {
      if (!found) return this.fail(peer, "not-found");
      if (found.members.size >= MAX_PCS) return this.fail(peer, "full");
    }

    // A guest can't open a room: no need to wait for the API.
    if (code === null && this.requireAccountToOpen && !hello.token) return this.fail(peer, "sign-in");

    let identity: { name: string } | null = null;
    if (hello.token) identity = await this.verify(hello.token).catch(() => null);
    if (this.peers.get(peer.conn) !== peer) return; // closed while the token was checked

    // The room may have filled or closed while the token was checked.
    let room: Room | undefined;
    if (code) {
      room = this.rooms.get(code);
      if (!room) return this.fail(peer, "not-found");
      if (room.members.size >= MAX_PCS) return this.fail(peer, "full");
    } else {
      if (this.requireAccountToOpen && identity === null) return this.fail(peer, "sign-in");
      room = this.openRoom();
      if (!room) return this.fail(peer, "full");
    }

    const id = room.nextId++;
    if (room.host === 0) room.host = id;
    const name = identity?.name ?? guestName(hello.name, id);
    const member: Member = { id, name, signedIn: identity !== null, token: newToken(), conn: peer.conn, until: 0 };
    room.members.set(id, member);
    this.enter(peer, room, member);
  }

  /** A `hello` with a member's rejoin secret: the PC takes that member's place, from any old socket too. */
  private rejoin(peer: Peer, room: Room, member: Member): void {
    const old = member.conn;
    if (old) {
      this.peers.delete(old);
      closeQuietly(old, "replaced");
    }
    member.conn = peer.conn;
    member.until = 0;
    this.enter(peer, room, member);
  }

  /** Puts a peer in its room as `member`, tells everyone, and handles what it sent meanwhile. */
  private enter(peer: Peer, room: Room, member: Member): void {
    this.settle(peer, null);
    peer.phase = "in";
    peer.room = room;
    peer.id = member.id;
    const { id, name, signedIn, token } = member;
    this.hooks.joined?.(peer.conn, room.code, { id, name, signedIn, token });
    this.save(room);
    this.broadcastRoom(room);

    const pending = peer.pending;
    peer.pending = [];
    for (const next of pending) {
      if (this.peers.get(peer.conn) !== peer) break;
      this.dispatch(peer, next);
    }
  }

  private openRoom(): Room | undefined {
    for (let attempt = 0; attempt < 32; attempt++) {
      const code = this.newCode();
      if (this.rooms.has(code)) continue;
      const room: Room = { code, host: 0, nextId: 1, members: new Map() };
      this.rooms.set(code, room);
      return room;
    }
    return undefined;
  }

  private dispatch(peer: Peer, message: IncomingMessage): void {
    const room = peer.room!;
    const id = peer.id!;
    switch (message.type) {
      case "hello":
        return this.fail(peer, "bad-message");
      case "ping":
        send(peer.conn, JSON.stringify({ type: "pong", t: message.t, relay: this.now() }));
        return;
      case "remove": {
        if (id !== room.host) return;
        const target = typeof message.pc === "number" ? room.members.get(message.pc) : undefined;
        if (!target || target.id === id) return;
        const targetPeer = target.conn && this.peers.get(target.conn);
        if (targetPeer) this.fail(targetPeer, "removed");
        else if (!target.conn) this.removeMember(room, target.id);
        return;
      }
      case "host": {
        // The host passes the room on: only to a PC that's here and may host.
        if (id !== room.host) return;
        const target = typeof message.pc === "number" ? room.members.get(message.pc) : undefined;
        if (!target || target.id === id || !target.conn || !this.mayHost(target)) return;
        room.host = target.id;
        this.save(room);
        this.broadcastRoom(room);
        return;
      }
      case "bye":
        this.forward(room, id, message);
        this.drop(peer, "bye");
        return;
    }
    if (HOST_ONLY_TYPES.has(message.type) && id !== room.host) return;
    this.forward(room, id, message);
  }

  /** Sends a message on with `from` set to its sender, to every other PC or only to `to`. */
  private forward(room: Room, from: number, message: IncomingMessage): void {
    const text = JSON.stringify({ ...message, from });
    const to = message.to;
    if (to === undefined || to === null) {
      for (const member of room.members.values()) if (member.id !== from && member.conn) send(member.conn, text);
      return;
    }
    const ids = typeof to === "number" ? [to] : Array.isArray(to) ? to : [];
    const sent = new Set<number>();
    for (const target of ids) {
      if (typeof target !== "number" || target === from || sent.has(target)) continue;
      const member = room.members.get(target);
      if (!member?.conn) continue;
      sent.add(target);
      send(member.conn, text);
    }
  }

  /** Sends an error and closes the socket. */
  private fail(peer: Peer, code: ErrorCode): void {
    this.settle(peer, code);
    send(peer.conn, JSON.stringify(errorMessage(code)));
    this.drop(peer, code);
  }

  /** A `hello`'s outcome, for the limits: a join that got in or failed for another reason gives its slot back. */
  private settle(peer: Peer, outcome: ErrorCode | null): void {
    if (!peer.attempt) return;
    this.limits?.settle(peer.client!, peer.attempt, outcome);
    peer.attempt = undefined;
  }

  /** Closes a PC's socket from the relay's side and takes it out of its room. */
  private drop(peer: Peer, reason: string): void {
    if (this.peers.get(peer.conn) !== peer) return;
    this.peers.delete(peer.conn);
    closeQuietly(peer.conn, reason);
    if (peer.phase === "in") this.leaveRoom(peer);
  }

  /** The PC left for good (`bye`, an error, removed). */
  private leaveRoom(peer: Peer): void {
    const room = peer.room!;
    if (room.members.get(peer.id!)?.conn !== peer.conn) return; // already replaced by a rejoin
    this.removeMember(room, peer.id!);
  }

  private removeMember(room: Room, id: number): void {
    const member = room.members.get(id);
    room.members.delete(id);
    if (this.rooms.get(room.code) !== room) return;
    if (room.members.size === 0) return this.closeRoom(room);
    if (id === room.host) {
      const next = this.successor(room);
      if (!next) return this.closeRoom(room);
      room.host = next.id;
      this.save(room);
    } else if (member && !member.conn) this.save(room);
    this.broadcastRoom(room);
  }

  /**
   * Removes a room's away PCs whose time is up, and passes the room on from a host that's gone or has been away
   * `HOST_AWAY_MS` while a PC that may host is here. The room closes when it's empty, or its host is gone with
   * nobody to take over.
   */
  private expireRoom(room: Room): void {
    if (this.rooms.get(room.code) !== room) return;
    const now = this.now();
    let changed = false;
    for (const member of [...room.members.values()]) {
      if (member.conn || member.until > now) continue;
      room.members.delete(member.id);
      changed = true;
    }
    if (room.members.size === 0) return this.closeRoom(room);
    const host = room.members.get(room.host);
    if (!host) {
      const next = this.successor(room);
      if (!next) return this.closeRoom(room);
      room.host = next.id;
      changed = true;
    } else if (!host.conn && host.until - AWAY_MS + HOST_AWAY_MS <= now) {
      const next = this.successor(room);
      if (next?.conn) {
        room.host = next.id;
        changed = true;
      }
    }
    if (!changed) return;
    this.save(room);
    this.broadcastRoom(room);
  }

  /** Whether a PC may host: signed in, where opening a room needs an account. */
  private mayHost(member: Member): boolean {
    return member.signedIn || !this.requireAccountToOpen;
  }

  /** Who takes the room from its host: the first to join of the PCs that may host, one that's here before one that's away. */
  private successor(room: Room): Member | undefined {
    const can = [...room.members.values()].filter((m) => m.id !== room.host && this.mayHost(m)).sort((a, b) => a.id - b.id);
    return can.find((m) => m.conn) ?? can[0];
  }

  /** Closes a room: every connected PC still in it gets `host-left` (its host left, and nobody could take over). */
  private closeRoom(room: Room): void {
    this.rooms.delete(room.code);
    const error = JSON.stringify(errorMessage("host-left"));
    for (const member of room.members.values()) {
      if (!member.conn) continue;
      this.peers.delete(member.conn);
      send(member.conn, error);
      closeQuietly(member.conn, "host-left");
    }
    room.members.clear();
    this.hooks.roomDropped?.(room.code);
  }

  private save(room: Room): void {
    const meta: RoomMeta = { code: room.code, host: room.host, nextId: room.nextId };
    const away = [...room.members.values()]
      .filter((m) => !m.conn)
      .map(({ id, name, signedIn, token, until }) => ({ id, name, signedIn, token, until }));
    if (away.length > 0) meta.away = away;
    this.hooks.roomSaved?.(meta);
  }

  private broadcastRoom(room: Room): void {
    const pcs = this.pcs(room);
    for (const member of room.members.values()) {
      if (!member.conn) continue;
      const message: RoomMessage = {
        type: "room",
        code: room.code,
        you: member.id,
        host: room.host,
        pcs,
        rejoin: member.token,
      };
      send(member.conn, JSON.stringify(message));
    }
  }

  private pcs(room: Room): PcInfo[] {
    return [...room.members.values()]
      .sort((a, b) => a.id - b.id)
      .map(({ id, name, signedIn, conn }) => (conn ? { id, name, signedIn } : { id, name, signedIn, away: true }));
  }
}

/** A PC's rejoin secret: 128 random bits as hex. */
function newToken(): string {
  return crypto.randomUUID().replaceAll("-", "");
}

function send(conn: Connection, text: string): void {
  try {
    conn.send(text);
  } catch {
    // The socket is already closing; its close event takes the PC out.
  }
}

function closeQuietly(conn: Connection, reason: string): void {
  try {
    conn.close(1000, reason);
  } catch {
    // Already closed.
  }
}
