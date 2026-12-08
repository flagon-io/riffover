/**
 * The room relay with no host in it: room codes, membership, forwarding and limits. A host adapter (the Node
 * WebSocket server, the Durable Object) turns its sockets into `Connection`s and drives the relay with three
 * events: `open`, `message` and `close`.
 */
import { TokenBucket } from "./bucket.ts";
import { newCode as randomCode, normalizeCode } from "./codes.ts";
import {
  type ErrorCode,
  type IncomingMessage,
  type PcInfo,
  type RoomMessage,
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

/** What a room needs to be rebuilt after its sockets were put away (Durable Object hibernation). */
export interface RoomMeta {
  code: string;
  host: number;
  nextId: number;
}

export interface RelayHooks {
  /** A PC joined a room. The Durable Object keeps this with the socket. */
  joined?(conn: Connection, code: string, pc: PcInfo): void;
  /** A room opened, or its next PC id moved on. */
  roomSaved?(meta: RoomMeta): void;
  /** A room is gone: its last PC or its host left. */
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
  hooks?: RelayHooks;
}

interface Member extends PcInfo {
  conn: Connection;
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
  private readonly hooks: RelayHooks;

  constructor(options: RelayOptions = {}) {
    this.verify = options.verify ?? guestsOnly;
    this.acceptBuild = options.acceptBuild ?? acceptAnyBuild;
    this.requireAccountToOpen = options.requireAccountToOpen ?? false;
    this.now = options.now ?? Date.now;
    this.newCode = options.newCode ?? (() => randomCode());
    this.hooks = options.hooks ?? {};
  }

  /** A socket opened. Its first message must be `hello`. */
  open(conn: Connection): void {
    this.peers.set(conn, this.newPeer(conn));
  }

  /** A frame arrived. Resolves once it's handled (a `hello` waits for its token check). */
  async message(conn: Connection, data: string | ArrayBuffer | ArrayBufferView): Promise<void> {
    const peer = this.peers.get(conn);
    if (!peer) return;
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

  /** The socket closed: the PC left, or its connection dropped. */
  close(conn: Connection): void {
    const peer = this.peers.get(conn);
    if (!peer) return;
    this.peers.delete(conn);
    if (peer.phase === "in") this.leaveRoom(peer);
  }

  /**
   * Rebuilds a room from what was kept (Durable Object hibernation): its code, host and next id, and each
   * socket still open with the PC it belongs to. A room whose host is gone closes as if the host just left.
   */
  restore(meta: RoomMeta, pcs: { conn: Connection; pc: PcInfo }[]): void {
    const room: Room = { code: meta.code, host: meta.host, nextId: meta.nextId, members: new Map() };
    for (const { conn, pc } of pcs) {
      room.members.set(pc.id, { ...pc, conn });
      const peer = this.newPeer(conn);
      peer.phase = "in";
      peer.room = room;
      peer.id = pc.id;
      this.peers.set(conn, peer);
    }
    this.rooms.set(room.code, room);
    if (!room.members.has(room.host)) this.closeRoom(room);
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

    let code: string | null = null;
    if (hello.room !== null && hello.room !== undefined) {
      code = normalizeCode(hello.room);
      const found = code ? this.rooms.get(code) : undefined;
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
    const member: Member = { id, name, signedIn: identity !== null, conn: peer.conn };
    room.members.set(id, member);
    peer.phase = "in";
    peer.room = room;
    peer.id = id;
    this.hooks.joined?.(peer.conn, room.code, { id, name, signedIn: member.signedIn });
    this.hooks.roomSaved?.({ code: room.code, host: room.host, nextId: room.nextId });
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
        const targetPeer = this.peers.get(target.conn);
        if (targetPeer) this.fail(targetPeer, "removed");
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
      for (const member of room.members.values()) if (member.id !== from) send(member.conn, text);
      return;
    }
    const ids = typeof to === "number" ? [to] : Array.isArray(to) ? to : [];
    const sent = new Set<number>();
    for (const target of ids) {
      if (typeof target !== "number" || target === from || sent.has(target)) continue;
      const member = room.members.get(target);
      if (!member) continue;
      sent.add(target);
      send(member.conn, text);
    }
  }

  /** Sends an error and closes the socket. */
  private fail(peer: Peer, code: ErrorCode): void {
    send(peer.conn, JSON.stringify(errorMessage(code)));
    this.drop(peer, code);
  }

  /** Closes a PC's socket from the relay's side and takes it out of its room. */
  private drop(peer: Peer, reason: string): void {
    if (this.peers.get(peer.conn) !== peer) return;
    this.peers.delete(peer.conn);
    closeQuietly(peer.conn, reason);
    if (peer.phase === "in") this.leaveRoom(peer);
  }

  private leaveRoom(peer: Peer): void {
    const room = peer.room!;
    room.members.delete(peer.id!);
    if (this.rooms.get(room.code) !== room) return;
    if (peer.id === room.host || room.members.size === 0) this.closeRoom(room);
    else this.broadcastRoom(room);
  }

  /** Closes a room: everyone still in it gets `host-left`. */
  private closeRoom(room: Room): void {
    this.rooms.delete(room.code);
    const error = JSON.stringify(errorMessage("host-left"));
    for (const member of room.members.values()) {
      this.peers.delete(member.conn);
      send(member.conn, error);
      closeQuietly(member.conn, "host-left");
    }
    room.members.clear();
    this.hooks.roomDropped?.(room.code);
  }

  private broadcastRoom(room: Room): void {
    const pcs = this.pcs(room);
    for (const member of room.members.values()) {
      const message: RoomMessage = { type: "room", code: room.code, you: member.id, host: room.host, pcs };
      send(member.conn, JSON.stringify(message));
    }
  }

  private pcs(room: Room): PcInfo[] {
    return [...room.members.values()]
      .sort((a, b) => a.id - b.id)
      .map(({ id, name, signedIn }) => ({ id, name, signedIn }));
  }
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
