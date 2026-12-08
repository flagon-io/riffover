import { decodeText, stripTags } from "./text";

/**
 * song.ini, the metadata next to a community chart (and the metadata block of a .sng): `key = value`
 * lines under a `[song]` header. Read the way the game's SongIni.cs reads it: keys ignore case, the first
 * value wins, files with no header at all are fine, and keys under other sections are skipped.
 */
export type SongIni = Map<string, string>;

export function parseSongIni(input: Uint8Array | string): SongIni {
  const text = typeof input === "string" ? input : decodeText(input);
  const ini: SongIni = new Map();
  let inSong = true;
  let sawHeader = false;
  for (const raw of text.split("\n")) {
    const line = raw.trim().replace(/^[﻿\0]+|[﻿\0]+$/g, "");
    if (!line || line[0] === ";" || line[0] === "#") continue;
    if (line[0] === "[") {
      inSong = line.replace(/^[\s[]+|[\s\]]+$/g, "").toLowerCase() === "song";
      sawHeader = true;
      continue;
    }
    const eq = line.indexOf("=");
    if (eq <= 0 || (sawHeader && !inSong)) continue;
    const key = line.slice(0, eq).trim().toLowerCase();
    if (!key || /\s/.test(key)) continue;
    if (!ini.has(key)) ini.set(key, line.slice(eq + 1).trim());
  }
  return ini;
}

/** song.ini from key/value pairs (a .sng's metadata). */
export function songIniFromPairs(pairs: [string, string][]): SongIni {
  const ini: SongIni = new Map();
  for (const [k, v] of pairs) {
    const key = k.trim().toLowerCase();
    if (key && !ini.has(key)) ini.set(key, v.trim());
  }
  return ini;
}

const num = (ini: SongIni, key: string) => {
  const raw = ini.get(key)?.trim();
  if (!raw) return null;
  const n = Number(raw);
  return Number.isFinite(n) ? n : null;
};

/** The parts song.ini rates (diff_guitar = 3); -1 or missing means not charted. */
const DIFF_KEYS = ["guitar", "bass", "rhythm", "keys", "drums", "vocals"] as const;

/** What the upload form fills in from a song.ini, and what a listing shows. */
export type SongMeta = {
  title: string;
  artist: string;
  album: string;
  charter: string;
  /** song_length, in seconds; null when unknown. */
  durationSec: number | null;
  /** delay, in milliseconds (the chart's notes later than its audio when positive). */
  delayMs: number;
  /** diff_* ratings of the parts it says are charted. */
  ratings: Partial<Record<(typeof DIFF_KEYS)[number], number>>;
  /** Riffover's own keys, when the chart came from Riffover (riffover_origin = generated, …). */
  riffover: Record<string, string>;
};

const text = (ini: SongIni, key: string, max = 200) => stripTags(ini.get(key) ?? "").slice(0, max);

export function songMeta(ini: SongIni): SongMeta {
  const ms = num(ini, "song_length");
  const ratings: SongMeta["ratings"] = {};
  for (const part of DIFF_KEYS) {
    const d = num(ini, `diff_${part}`);
    if (d !== null && d >= 0) ratings[part] = Math.round(d);
  }
  const riffover: Record<string, string> = {};
  for (const [k, v] of ini) if (k.startsWith("riffover_")) riffover[k] = stripTags(v).slice(0, 200);
  return {
    title: text(ini, "name"),
    artist: text(ini, "artist"),
    album: text(ini, "album"),
    charter: text(ini, "charter") || text(ini, "frets"),
    durationSec: ms !== null && ms > 0 ? Math.round(ms) / 1000 : null,
    delayMs: Math.round(num(ini, "delay") ?? 0),
    ratings,
    riffover,
  };
}
