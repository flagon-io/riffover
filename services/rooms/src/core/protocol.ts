/** The room service's wire format (docs/online-multiplayer.md, "Wire format"). Times are milliseconds. */

/** A message is at most 64 kB. */
export const MAX_MESSAGE_BYTES = 64 * 1024;
/**
 * A room holds eight PCs, away ones included. Four players play a song at a time (the host decides who, with
 * `roster`); the rest watch, and swap in between songs.
 */
export const MAX_PCS = 8;
/** A PC may send 120 messages a second on average, in bursts of up to 240. */
export const RATE_PER_SECOND = 120;
export const RATE_BURST = 240;
/** A guest's name is cut to this many characters. */
export const MAX_NAME_LENGTH = 24;
/** A PC whose socket closed without `bye` stays in its room as away this long, so it can rejoin. */
export const AWAY_MS = 180_000;
/**
 * A host away this long passes the room to a PC that's here and may host (see `Relay`), so the room isn't stuck
 * without anyone to pick songs. Back after that, it's an ordinary PC.
 */
export const HOST_AWAY_MS = 30_000;

/** Only the host may send these; the relay drops them from anyone else. */
export const HOST_ONLY_TYPES: ReadonlySet<string> = new Set(["song", "start", "chart", "resume", "remove", "roster", "host", "setlist"]);

export type ErrorCode = "not-found" | "full" | "build" | "bad-message" | "rate" | "removed" | "host-left" | "sign-in" | "slow-down";

const ERROR_TEXT: Record<ErrorCode, string> = {
  "not-found": "There's no room with that code.",
  full: "That room is full (eight PCs).",
  build: "This version of Riffover can't join online rooms. Update the game.",
  "bad-message": "The relay couldn't read a message.",
  rate: "Too many messages.",
  removed: "The host removed this PC from the room.",
  "host-left": "The host left and nobody here could take over, so the room closed.",
  "sign-in": "Opening a room needs a signed-in Riffover account.",
  "slow-down": "Too many room codes tried. Wait a few minutes.",
};

export interface PcInfo {
  id: number;
  name: string;
  signedIn: boolean;
  /** True while the PC's socket is gone and it may still rejoin; absent for a PC that's here. */
  away?: true;
}

export interface RoomMessage {
  type: "room";
  code: string;
  you: number;
  host: number;
  pcs: PcInfo[];
  /** This PC's own secret: a `hello` with it rejoins the room as the same PC. */
  rejoin: string;
}

export interface PongMessage {
  type: "pong";
  t: unknown;
  relay: number;
}

export interface ErrorMessage {
  type: "error";
  code: ErrorCode;
  message: string;
}

export interface HelloMessage {
  type: "hello";
  name?: string | null;
  token?: string | null;
  build?: string | null;
  room?: string | null;
  rejoin?: string | null;
}

/** Any message a PC sends: a JSON object with a string `type`. */
export interface IncomingMessage {
  type: string;
  [key: string]: unknown;
}

export function errorMessage(code: ErrorCode): ErrorMessage {
  return { type: "error", code, message: ERROR_TEXT[code] };
}

const encoder = new TextEncoder();

/** A text frame's size in bytes (UTF-8), without encoding it when the answer is obvious. */
export function byteLength(text: string): number {
  // A UTF-16 code unit is at most three UTF-8 bytes.
  if (text.length * 3 <= MAX_MESSAGE_BYTES) return text.length;
  if (text.length > MAX_MESSAGE_BYTES) return text.length;
  return encoder.encode(text).length;
}

/**
 * Reads one frame: a JSON object with a string `type`, at most 64 kB. Binary frames, anything else, and
 * anything too big are null (`bad-message`).
 */
export function parseMessage(data: string | ArrayBuffer | ArrayBufferView): IncomingMessage | null {
  if (typeof data !== "string") return null;
  if (byteLength(data) > MAX_MESSAGE_BYTES) return null;
  let value: unknown;
  try {
    value = JSON.parse(data);
  } catch {
    return null;
  }
  if (typeof value !== "object" || value === null || Array.isArray(value)) return null;
  const type = (value as { type?: unknown }).type;
  if (typeof type !== "string" || type.length === 0) return null;
  return value as IncomingMessage;
}

/** A `hello` with the right field types, or null. Missing fields read as null. */
export function readHello(message: IncomingMessage): HelloMessage | null {
  if (message.type !== "hello") return null;
  const { name, token, build, room, rejoin } = message;
  const optionalString = (v: unknown) => v === undefined || v === null || typeof v === "string";
  if (![name, token, build, room, rejoin].every(optionalString)) return null;
  return {
    type: "hello",
    name: (name as string | undefined) ?? null,
    token: (token as string | undefined) ?? null,
    build: (build as string | undefined) ?? null,
    room: (room as string | undefined) ?? null,
    rejoin: (rejoin as string | undefined) ?? null,
  };
}

/** A guest's name: trimmed and cut to 24 characters; an empty one becomes "Player N". */
export function guestName(name: string | null | undefined, id: number): string {
  const trimmed = Array.from((name ?? "").trim()).slice(0, MAX_NAME_LENGTH).join("").trim();
  return trimmed.length > 0 ? trimmed : `Player ${id}`;
}
