/**
 * Difficulties in order, and the parts a chart can have. Expert+ (`expert_plus`) is drums with the
 * 2x kick notes; a part lists only the difficulties it has.
 */
export const DIFFICULTIES = ["easy", "medium", "hard", "expert", "expert_plus"] as const;
export type Difficulty = (typeof DIFFICULTIES)[number];

/** The four every chart can have; Expert+ only shows up when a part has it. */
export const STANDARD_DIFFICULTIES = ["easy", "medium", "hard", "expert"] as const satisfies readonly Difficulty[];

/** A difficulty as players see it: "Easy" … "Expert", "Expert+". */
export const difficultyLabel = (d: Difficulty) => (d === "expert_plus" ? "Expert+" : d[0].toUpperCase() + d.slice(1));
export const INSTRUMENTS = ["guitar", "drums"] as const;
export type Instrument = (typeof INSTRUMENTS)[number];

/** Note counts per part and difficulty: { guitar: { easy: 212, expert: 701 } }. Only parts and difficulties with notes appear. */
export type ChartParts = Partial<Record<Instrument, Partial<Record<Difficulty, number>>>>;

/** Frets on Fire's note numbers for each difficulty's five lanes (guitar and drums use the same bases). */
const FOF_LOW: Record<(typeof STANDARD_DIFFICULTIES)[number], number> = { easy: 60, medium: 72, hard: 84, expert: 96 };

/** The 2x kick note in PART DRUMS: Expert+ is Expert with these. */
const DOUBLE_KICK = 95;

const GUITAR_TRACKS = ["PART GUITAR", "T1 GEMS"];
const DRUM_TRACKS = ["PART DRUMS", "PART DRUM"];

export type ChartSummary = { parts: ChartParts; bpm: number | null };

type MidiTrack = { name: string; notes: number[]; tempo: number | null };

/** Walks a Standard MIDI File track by track: its name, note-on counts per note number, and its first tempo. Throws on anything malformed. */
function readMidiTracks(bytes: Uint8Array): MidiTrack[] {
  const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const ascii = (at: number) => String.fromCharCode(bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3]);
  if (bytes.length < 14 || ascii(0) !== "MThd") throw new Error("missing MThd header");
  let pos = 8 + view.getUint32(4);
  const tracks: MidiTrack[] = [];
  while (pos + 8 <= bytes.length) {
    const len = view.getUint32(pos + 4);
    const start = pos + 8;
    const end = start + len;
    if (end > bytes.length) throw new Error("a track runs past the end of the file");
    if (ascii(pos) === "MTrk") tracks.push(readTrack(bytes, start, end));
    pos = end;
  }
  if (!tracks.length) throw new Error("no tracks");
  return tracks;
}

function readTrack(bytes: Uint8Array, start: number, end: number): MidiTrack {
  const t: MidiTrack = { name: "", notes: new Array(128).fill(0), tempo: null };
  let p = start;
  let running = 0;
  const varlen = () => {
    let v = 0;
    for (let i = 0; i < 4; i++) {
      if (p >= end) throw new Error("truncated event");
      const b = bytes[p++];
      v = (v << 7) | (b & 0x7f);
      if (!(b & 0x80)) return v;
    }
    throw new Error("bad variable-length number");
  };
  while (p < end) {
    varlen();
    let status = bytes[p];
    if (status & 0x80) p++;
    else if (running) status = running;
    else throw new Error("data byte without a status");
    if (status === 0xff) {
      const type = bytes[p++];
      const len = varlen();
      if (p + len > end) throw new Error("truncated event");
      if (type === 0x03 && !t.name) t.name = String.fromCharCode(...bytes.subarray(p, p + len)).trim().toUpperCase();
      if (type === 0x51 && len === 3 && t.tempo === null) t.tempo = (bytes[p] << 16) | (bytes[p + 1] << 8) | bytes[p + 2];
      p += len;
      if (type === 0x2f) break;
    } else if (status === 0xf0 || status === 0xf7) {
      p += varlen();
    } else if (status >= 0x80 && status < 0xf0) {
      running = status;
      const kind = status & 0xf0;
      const n = kind === 0xc0 || kind === 0xd0 ? 1 : 2;
      if (p + n > end) throw new Error("truncated event");
      if (kind === 0x90 && bytes[p + 1] > 0) t.notes[bytes[p] & 0x7f]++;
      p += n;
    } else {
      throw new Error("unexpected status byte");
    }
  }
  return t;
}

function countsOf(notes: number[], drums = false): Partial<Record<Difficulty, number>> {
  const out: Partial<Record<Difficulty, number>> = {};
  for (const d of STANDARD_DIFFICULTIES) {
    let n = 0;
    // Drums have a fifth pad (5-lane kits) at base + 5.
    for (let k = FOF_LOW[d]; k < FOF_LOW[d] + (drums ? 6 : 5); k++) n += notes[k] ?? 0;
    if (n > 0) out[d] = n;
  }
  if (drums && out.expert && notes[DOUBLE_KICK] > 0) out.expert_plus = out.expert + notes[DOUBLE_KICK];
  return out;
}

const sum = (tracks: MidiTrack[]) => tracks.reduce((acc, t) => acc.map((n, k) => n + t.notes[k]), new Array<number>(128).fill(0));

/**
 * What a chart file holds, for the listing: parts, difficulties, note counts and tempo. Reads a notes.mid
 * the way the game does (game/src/Charts/MidiChart.cs): guitar from PART GUITAR (or T1 GEMS), drums from
 * PART DRUMS (Expert+ when it has 2x kicks, note 95), and a file without PART tracks whole, as guitar. A Riffover chart JSON lists its parts and
 * bpm. Null when the file can't be read.
 */
export function chartSummary(bytes: Uint8Array, kind: "mid" | "json"): ChartSummary | null {
  try {
    if (kind === "mid") {
      const tracks = readMidiTracks(bytes);
      const hasParts = tracks.some((t) => t.name.startsWith("PART ") || GUITAR_TRACKS.includes(t.name));
      const parts: ChartParts = {};
      const guitar = countsOf(sum(hasParts ? tracks.filter((t) => GUITAR_TRACKS.includes(t.name)) : tracks));
      if (Object.keys(guitar).length) parts.guitar = guitar;
      const drums = countsOf(sum(tracks.filter((t) => DRUM_TRACKS.includes(t.name))), true);
      if (Object.keys(drums).length) parts.drums = drums;
      const tempo = tracks.find((t) => t.tempo)?.tempo ?? null;
      if (!Object.keys(parts).length) return null;
      return { parts, bpm: tempo ? Math.round(60_000_000 / tempo) : null };
    }
    const raw = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(bytes)) as {
      bpm?: unknown;
      parts?: Record<string, Record<string, unknown[]>>;
      difficulties?: Record<string, unknown[]>;
    };
    const parts: ChartParts = {};
    const all: Record<string, Record<string, unknown[]>> = { ...(raw.parts ?? {}), ...(raw.difficulties ? { guitar: raw.difficulties } : {}) };
    for (const inst of INSTRUMENTS) {
      const p = all[inst];
      if (!p || typeof p !== "object") continue;
      const counts: Partial<Record<Difficulty, number>> = {};
      for (const d of DIFFICULTIES) if (Array.isArray(p[d]) && p[d].length > 0) counts[d] = p[d].length;
      if (Object.keys(counts).length) parts[inst] = counts;
    }
    if (!Object.keys(parts).length) return null;
    const bpm = typeof raw.bpm === "number" && raw.bpm > 20 && raw.bpm < 400 ? Math.round(raw.bpm) : null;
    return { parts, bpm };
  } catch {
    return null;
  }
}

/** Just the parts (see chartSummary). */
export const chartStats = (bytes: Uint8Array, kind: "mid" | "json"): ChartParts | null => chartSummary(bytes, kind)?.parts ?? null;

/** The difficulties any part has, in order. */
export function difficultiesOf(parts: ChartParts | null): Difficulty[] {
  if (!parts) return [];
  return DIFFICULTIES.filter((d) => Object.values(parts).some((p) => (p?.[d] ?? 0) > 0));
}
