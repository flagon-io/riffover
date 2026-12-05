/**
 * A deterministic, procedurally generated "song" for the decorative stage. It loops forever,
 * so the scene can ask "which notes are near time t?" without keeping a growing list.
 */

export const BPM = 126;
export const BEAT = 60 / BPM;
const LOOP_BEATS = 32;
export const LOOP = LOOP_BEATS * BEAT;

/**
 * Open notes sit on the centre lane and are drawn across the board. The later notes of a fast run are HOPOs, as
 * in community charts (white-hot caps); taps (dark caps) only come from a chart's tap sections, which the demo has none of.
 */
export type Note = { t: number; lane: number; len: number; open?: boolean; hopo?: boolean; tap?: boolean };

function mulberry32(seed: number) {
  return () => {
    seed |= 0;
    seed = (seed + 0x6d2b79f5) | 0;
    let r = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    r = (r + Math.imul(r ^ (r >>> 7), 61 | r)) ^ r;
    return ((r ^ (r >>> 14)) >>> 0) / 4294967296;
  };
}

function buildChart(seed: number): Note[] {
  const rand = mulberry32(seed);
  const notes: Note[] = [];
  let lane = 2;
  // Start one beat in so the loop seam never stacks notes.
  let beat = 1;
  let lastOpen = 0;
  while (beat < LOOP_BEATS - 1) {
    const barPos = beat % 4;
    const roll = rand();
    lane = Math.max(0, Math.min(4, lane + [-1, 0, 1, 1, -1, 2, -2][Math.floor(rand() * 7)]));

    if (barPos === 0 && roll < 0.35) {
      // Downbeat chord, sometimes held.
      const other = lane >= 3 ? lane - 2 : lane + 2;
      const len = rand() < 0.5 ? BEAT * (1 + Math.floor(rand() * 2)) : 0;
      notes.push({ t: beat * BEAT, lane, len }, { t: beat * BEAT, lane: other, len });
      beat += len ? len / BEAT + 0.5 : 1;
    } else if (roll < 0.14) {
      // Sustain.
      const len = BEAT * (1 + rand() * 1.5);
      notes.push({ t: beat * BEAT, lane, len });
      beat += len / BEAT + 0.5;
    } else if (roll < 0.3) {
      // Sixteenth run, walking one direction.
      const dir = lane > 2 ? -1 : 1;
      for (let i = 0; i < 4; i++) {
        notes.push({ t: (beat + i * 0.25) * BEAT, lane: Math.max(0, Math.min(4, lane + dir * i)), len: 0, hopo: i > 0 });
      }
      beat += 1;
    } else {
      // A lone note at least two bars after the last open note is an open note.
      const open = beat - lastOpen >= 8;
      if (open) lastOpen = beat;
      notes.push(open ? { t: beat * BEAT, lane: 2, len: 0, open } : { t: beat * BEAT, lane, len: 0 });
      beat += rand() < 0.65 ? 0.5 : 1;
    }
  }
  return notes.sort((a, b) => a.t - b.t);
}

export const chart = buildChart(7);
