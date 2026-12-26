/**
 * The timing of Surge's look, the same numbers as the game's (game/src/Stage/SurgeLook.cs): the
 * activation front's run, how the effect weakens as the meter drains, and the flicker near the end,
 * which never dips more than MAX_DIPS_PER_SECOND times a second and never goes dark (photosensitivity:
 * no strobing at large scale). The 3D stage's Surge (Scene.tsx) and the Features page's Surge card
 * (sections/SurgeVisual.tsx) both use it.
 */

/** How fast the activation front runs up the highway, world units a second (the notes come at 10). */
export const WAVE_SPEED = 42;
/** How long the front lasts, seconds: by then it's off the far end. */
export const WAVE_LIFE = 0.7;
/** Below this much meter left, the effect starts to falter. */
export const LOW_METER = 0.15;
/** The flicker's dips: at most this many a second. */
export const MAX_DIPS_PER_SECOND = 2.5;
/** The flicker never takes the effect below this share of its strength. */
export const DIP_FLOOR = 0.45;

/** Eases the effect toward on (quick, so the activation lands) or off (a softer fade). */
export const ease = (shown: number, on: boolean, dt: number) => (on ? Math.min(1, shown + dt * 6) : Math.max(0, shown - dt * 2.5));

/** The effect's strength while on: full with half the meter or more, easing down to 55% as it empties, times the flicker near the end. */
export function strength(shown: number, meter: number, time: number, quality: number) {
  return shown * (0.55 + 0.45 * smooth(0, 0.3, meter)) * stutter(time, meter, quality);
}

/** The bolts that leap along the rails on the beat: never closer together than this, seconds (both rails counted). */
export const STRIKE_GAP = 1 / MAX_DIPS_PER_SECOND;

/**
 * Whether a bolt strikes now: a beat went by since the last frame, and the last strike is at least
 * STRIKE_GAP old. A jump in the song (a loop) strikes nothing.
 */
export const strikes = (beatBefore: number, beat: number, sinceLast: number) =>
  sinceLast >= STRIKE_GAP && beat > beatBefore && beat - beatBefore < 1 && Math.floor(beat) > Math.floor(beatBefore);

/** How bright a strike still is: it lands at 1 and burns out in about half a second. */
export const strike = (age: number) => (age < 0 ? 0 : Math.exp(-age * 6));

/** How much power is left to show, 0..1: the fire sinks and the current thins as the meter drains. */
export const arcs = (meter: number) => 0.3 + 0.7 * smooth(0, 0.4, meter);

/**
 * Near the end, the effect falters: in each 0.4 s slot (2.5 a second at most) it may dip, a smooth dip
 * over the first third of the slot, deeper the closer the meter is to empty, never below DIP_FLOOR.
 * At quality 0 (highway effects off) it never flickers.
 */
export function stutter(time: number, meter: number, quality: number) {
  if (quality <= 0 || meter >= LOW_METER || meter <= 0) return 1;
  const slotLen = 1 / MAX_DIPS_PER_SECOND;
  const slot = Math.floor(time / slotLen);
  const phase = time / slotLen - slot;
  const near = 1 - meter / LOW_METER; // 0 at LOW_METER, 1 at empty
  if (hash(slot) > 0.35 + 0.6 * near) return 1; // this slot doesn't dip (most do, near the very end)
  const dip = phase < 1 / 3 ? Math.sin(Math.PI * phase * 3) ** 2 : 0;
  return 1 - (1 - DIP_FLOOR) * near * dip;
}

/** The activation front: its distance up the highway and strength, or [-1, 0] once it's gone. */
export function wave(age: number): [distance: number, strength: number] {
  if (age < 0 || age >= WAVE_LIFE) return [-1, 0];
  return [age * WAVE_SPEED, 1 - smooth(0.15, WAVE_LIFE, age)];
}

/** The strike line's white flash at activation (a quarter of a second). */
export const flash = (age: number) => (age < 0 ? 0 : Math.exp(-age * 9));

function smooth(e0: number, e1: number, x: number) {
  const t = Math.min(1, Math.max(0, (x - e0) / (e1 - e0)));
  return t * t * (3 - 2 * t);
}

function hash(n: number) {
  const x = Math.sin(n * 127.1 + 11.3) * 43758.5453;
  return x - Math.floor(x);
}
