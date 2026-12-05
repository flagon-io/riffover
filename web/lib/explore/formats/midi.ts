import type { Difficulty, ChartParts, ChartSummary, Instrument } from "../chart-stats";

/**
 * A community notes.mid, read the way game/src/Charts/MidiChart.cs reads it, for checking uploads and
 * summarizing them. Each instrument has its own named track:
 *  - guitar-style parts: PART GUITAR (or T1 GEMS, or PART GUITAR COOP when there's neither), PART BASS,
 *    PART RHYTHM, PART KEYS. Per difficulty (base 60 Easy, 72 Medium, 84 Hard, 96 Expert): base+0..4 the
 *    five frets, base-1 an open note when the track has an [ENHANCED_OPENS] text event;
 *  - PART DRUMS (or PART DRUM): base+0 kick, +1..+5 pads; 95 is Expert+'s double kick.
 * A file with no PART tracks at all (older single-track packs) is read whole, as guitar.
 * Note counts are gems, the way the game counts them: a three-note chord is three notes.
 */

type Track = { name: string; keys: number[]; texts: string[]; tempo: number | null };

const BASES: [Difficulty, number][] = [
  ["easy", 60],
  ["medium", 72],
  ["hard", 84],
  ["expert", 96],
];

const GUITAR_TRACKS: [Instrument, string[]][] = [
  ["guitar", ["PART GUITAR", "T1 GEMS", "PART GUITAR COOP"]],
  ["bass", ["PART BASS"]],
  ["rhythm", ["PART RHYTHM"]],
  ["keys", ["PART KEYS"]],
];
const DRUM_TRACKS = ["PART DRUMS", "PART DRUM"];
export const DOUBLE_KICK_NOTE = 95;

/** Walks a Standard MIDI File: each track's name, note-on counts per note number, text events and first tempo. Throws on anything malformed. */
export function readMidiTracks(bytes: Uint8Array): Track[] {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const ascii = (at: number) => String.fromCharCode(bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]);
  if (bytes.length < 14 || ascii(0) !== "MThd") throw new Error("it isn't a MIDI file (no MThd header)");
  const headerLen = view.getUint32(4);
  if (headerLen < 6 || 8 + headerLen > bytes.length) throw new Error("its header is too short");
  const format = view.getUint16(8);
  const trackCount = view.getUint16(10);
  const division = view.getUint16(12);
  if (format > 2) throw new Error(`it's an unknown MIDI format (${format})`);
  if (division & 0x8000 || division === 0) throw new Error("it uses SMPTE timing, which charts don't");
  let pos = 8 + headerLen;
  const tracks: Track[] = [];
  while (pos + 8 <= bytes.length) {
    const len = view.getUint32(pos + 4);
    const start = pos + 8;
    const end = start + len;
    if (end > bytes.length) throw new Error("a track runs past the end of the file");
    if (ascii(pos) === "MTrk") tracks.push(readTrack(bytes, start, end));
    pos = end;
  }
  if (!tracks.length) throw new Error("it has no tracks");
  if (tracks.length < trackCount) throw new Error(`its header says ${trackCount} tracks, but it has ${tracks.length}`);
  return tracks;
}

function readTrack(bytes: Uint8Array, start: number, end: number): Track {
  const t: Track = { name: "", keys: new Array(128).fill(0), texts: [], tempo: null };
  let p = start;
  let running = 0;
  const varlen = () => {
    let v = 0;
    for (let i = 0; i < 4; i++) {
      if (p >= end) throw new Error("an event is cut off");
      const b = bytes[p++];
      v = (v << 7) | (b & 0x7f);
      if (!(b & 0x80)) return v;
    }
    throw new Error("a length is malformed");
  };
  const need = (n: number) => {
    if (p + n > end) throw new Error("an event is cut off");
  };
  while (p < end) {
    varlen(); // delta time
    need(1);
    let status = bytes[p];
    if (status & 0x80) p++;
    else if (running) status = running;
    else throw new Error("a data byte has no status");
    if (status === 0xff) {
      need(1);
      const type = bytes[p++];
      const len = varlen();
      need(len);
      if (type >= 0x01 && type <= 0x0f) {
        const s = String.fromCharCode(...bytes.subarray(p, p + Math.min(len, 200)));
        if (type === 0x03 && !t.name) t.name = s.trim().toUpperCase();
        else t.texts.push(s);
      }
      if (type === 0x51 && len === 3 && t.tempo === null) t.tempo = (bytes[p] << 16) | (bytes[p + 1] << 8) | bytes[p + 2];
      p += len;
      if (type === 0x2f) break;
    } else if (status === 0xf0 || status === 0xf7) {
      const len = varlen();
      need(len);
      p += len;
    } else if (status >= 0x80 && status < 0xf0) {
      running = status;
      const kind = status & 0xf0;
      const n = kind === 0xc0 || kind === 0xd0 ? 1 : 2;
      need(n);
      if (kind === 0x90 && bytes[p + 1] > 0) t.keys[bytes[p] & 0x7f]++;
      p += n;
    } else {
      throw new Error(`it has an unexpected status byte (0x${status.toString(16)})`);
    }
  }
  return t;
}

const range = (keys: number[], from: number, count: number) => {
  let n = 0;
  for (let k = from; k < from + count; k++) n += keys[k] ?? 0;
  return n;
};

function guitarPart(t: Track) {
  const opens = t.texts.some((s) => s.replace(/^[\s[]+|[\s\]]+$/g, "").toUpperCase() === "ENHANCED_OPENS");
  const out: Partial<Record<Difficulty, number>> = {};
  for (const [d, base] of BASES) {
    const n = range(t.keys, base, 5) + (opens ? t.keys[base - 1] : 0);
    if (n > 0) out[d] = n;
  }
  return Object.keys(out).length ? out : null;
}

function drumPart(t: Track) {
  const out: Partial<Record<Difficulty, number>> = {};
  for (const [d, base] of BASES) {
    const n = range(t.keys, base, 6);
    if (n > 0) out[d] = n;
  }
  if (out.expert && t.keys[DOUBLE_KICK_NOTE] > 0) out.expert_plus = out.expert + t.keys[DOUBLE_KICK_NOTE];
  return Object.keys(out).length ? out : null;
}

/** Parts, note counts and tempo of a notes.mid. Throws (with a reason a person can read) when it isn't one the game can play. */
export function readMidiChart(bytes: Uint8Array): ChartSummary {
  const tracks = readMidiTracks(bytes);
  const named = (name: string) => tracks.find((t) => t.name === name);
  const hasParts = tracks.some((t) => t.name.startsWith("PART ") || t.name === "T1 GEMS");
  const parts: ChartParts = {};
  if (!hasParts) {
    const whole: Track = { name: "", keys: new Array(128).fill(0), texts: tracks.flatMap((t) => t.texts), tempo: null };
    for (const t of tracks) t.keys.forEach((n, k) => (whole.keys[k] += n));
    const g = guitarPart(whole);
    if (g) parts.guitar = g;
  } else {
    for (const [inst, names] of GUITAR_TRACKS) {
      for (const name of names) {
        const t = named(name);
        const p = t && guitarPart(t);
        if (p) {
          parts[inst] = p;
          break;
        }
      }
    }
    for (const name of DRUM_TRACKS) {
      const t = named(name);
      const p = t && drumPart(t);
      if (p) {
        parts.drums = p;
        break;
      }
    }
  }
  if (!Object.keys(parts).length)
    throw new Error(hasParts ? "it has no part Riffover can play (PART GUITAR, PART BASS, PART RHYTHM, PART KEYS or PART DRUMS with notes)" : "it has no guitar notes");
  const tempo = tracks.find((t) => t.tempo)?.tempo ?? null;
  return { parts, bpm: tempo ? Math.round(60_000_000 / tempo) : null };
}
