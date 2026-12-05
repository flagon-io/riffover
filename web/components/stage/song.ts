import { BEAT, LOOP, chart } from "./chart";

export type HitListener = (lane: number) => void;

/**
 * Mutable per-canvas simulation state: the song clock, which frets are lit, and hit events.
 * Every scene part reads it inside useFrame, so it lives outside React state on purpose.
 */
export class Song {
  time = 0;
  /** 0..1 within the current beat, 0 on the beat. */
  beatPhase = 0;
  /** Decaying 1 → 0 flash per lane, refreshed on every hit and while a sustain is held. */
  flash = [0, 0, 0, 0, 0];
  /** Song time until which each lane is held by a sustain. */
  holdUntil = [0, 0, 0, 0, 0];
  /** Decaying "the crowd just felt that" energy, bumped by hits. */
  energy = 0;
  score = 0;
  streak = 0;

  private listeners: HitListener[] = [];

  constructor(startAt = 0) {
    this.time = startAt;
  }

  /** Jump the clock without firing hits (used for the reduced-motion still frame). */
  seek(t: number) {
    this.time = t;
    this.beatPhase = (t / BEAT) % 1;
  }

  onHit(fn: HitListener) {
    this.listeners.push(fn);
    return () => {
      this.listeners = this.listeners.filter((l) => l !== fn);
    };
  }

  isHeld(lane: number) {
    return this.time < this.holdUntil[lane];
  }

  advance(dt: number) {
    const prev = this.time;
    // Clamp so a backgrounded tab doesn't fire a storm of hits when it comes back.
    const now = prev + Math.min(dt, 1 / 20);
    this.time = now;
    this.beatPhase = (now / BEAT) % 1;

    const k = Math.floor(now / LOOP);
    for (let loop = k - 1; loop <= k; loop++) {
      const base = loop * LOOP;
      for (const n of chart) {
        const t = base + n.t;
        if (t > prev && t <= now) this.hit(n.lane, t + n.len);
      }
    }

    const decay = Math.exp(-dt * 7);
    for (let l = 0; l < 5; l++) {
      this.flash[l] = this.isHeld(l) ? Math.max(this.flash[l] * decay, 0.4) : this.flash[l] * decay;
    }
    this.energy *= Math.exp(-dt * 2.5);
  }

  private hit(lane: number, holdUntil: number) {
    this.flash[lane] = 1;
    this.holdUntil[lane] = holdUntil;
    this.energy = Math.min(1, this.energy + 0.18);
    this.streak += 1;
    this.score += 50 * Math.min(4, 1 + Math.floor(this.streak / 10));
    for (const fn of this.listeners) fn(lane);
  }
}
