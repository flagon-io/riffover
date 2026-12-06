import { BEAT, LOOP, chart } from "./chart";

export type HitListener = (lane: number) => void;

/**
 * The meters the demo shows on the highway's rails at a time, on a two-loop cycle (64 beats), the same
 * as the game's (DemoSong.Meters): Surge charges a quarter at a time from completed phrases, tops up
 * with the whammy, turns on and drains at the game's rate; the crowd swells and dips.
 */
export function demoMeters(t: number) {
  const b = (((t / BEAT) % 64) + 64) % 64;
  const crowd = 0.62 + 0.28 * Math.sin((b / 64) * Math.PI * 2 + 1.2);
  const topped = 0.75 + 0.06 * 4 * BEAT; // three phrases, then four beats of whammy
  const surge =
    b < 8 ? 0
    : b < 16 ? 0.25
    : b < 24 ? 0.5
    : b < 26 ? 0.75
    : b < 30 ? 0.75 + 0.06 * (b - 26) * BEAT
    : b < 34 ? topped
    : Math.max(0, topped - (b - 34) / 32);
  return { crowd, surge, surgeOn: b >= 34 && surge > 0 };
}

/** Where a rail's cap is in the canvas, as fractions of its width and height (written by the scene for the HUD). */
export type ScreenPoint = { x: number; y: number; known: boolean };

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
  /**
   * The crowd and band (the game's StageScene.UpdateCrowd and UpdateBand in its menu demo): how
   * well the demo's "player" is doing, the room's energy easing after it, a big moment's burst
   * easing back, and seconds since the last big moment (one every 40 s).
   */
  crowdPerf = 0.5;
  crowdEnergy = 0.5;
  crowdBurst = 0;
  burstAge = 100;
  private nextBurst = 24;
  /** The left rail's cap on screen: the HUD's multiplier sits beside it. */
  capLeft: ScreenPoint = { x: 0, y: 0, known: false };
  /** The strike line's right end and the middle of the highway's far end on screen: the HUD's judgements go beside them. */
  strikeRight: ScreenPoint = { x: 0, y: 0, known: false };
  highwayFar: ScreenPoint = { x: 0, y: 0, known: false };
  /** Bumped on every judged note (the demo hits them all, PERFECT); judgeHopo: that note was a HOPO. */
  judgeSerial = 0;
  judgeHopo = false;

  private listeners: HitListener[] = [];

  constructor(startAt = 0) {
    this.time = startAt;
  }

  /** Jump the clock without firing hits (used for the reduced-motion still frame). */
  seek(t: number) {
    this.time = t;
    this.beatPhase = (t / BEAT) % 1;
  }

  /** The scene says where the left rail's cap is on screen, each frame. */
  placeCap(x: number, y: number, known: boolean) {
    this.capLeft.x = x;
    this.capLeft.y = y;
    this.capLeft.known = known;
  }

  /** The scene says where the highway is on screen, each frame. */
  placeHighway(strikeRight: [number, number], far: [number, number], known: boolean) {
    this.strikeRight.x = strikeRight[0];
    this.strikeRight.y = strikeRight[1];
    this.highwayFar.x = far[0];
    this.highwayFar.y = far[1];
    this.strikeRight.known = this.highwayFar.known = known;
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
        if (t > prev && t <= now) this.hit(n.lane, t + n.len, n.open, n.hopo);
      }
    }

    const decay = Math.exp(-dt * 7);
    for (let l = 0; l < 5; l++) {
      this.flash[l] = this.isHeld(l) ? Math.max(this.flash[l] * decay, 0.4) : this.flash[l] * decay;
    }
    this.energy *= Math.exp(-dt * 2.5);

    const perf = 0.62 + 0.3 * Math.sin(now * 0.07);
    this.crowdPerf += (perf - this.crowdPerf) * (1 - Math.exp(-dt * 1.5));
    this.crowdEnergy += (this.crowdPerf - this.crowdEnergy) * (1 - Math.exp(-dt * 0.8));
    // Development only: ?perf=0..1 holds the crowd's energy, like the game's --perf, to compare the two.
    if (process.env.NODE_ENV !== "production" && devPerf !== undefined) this.crowdPerf = this.crowdEnergy = devPerf;
    this.crowdBurst *= Math.exp(-dt * 0.7);
    this.burstAge += dt;
    if (now >= this.nextBurst) {
      this.nextBurst = now + 40;
      this.burst(0.8);
    }
  }

  /** A big moment: the room erupts and the band reacts (a jump, a guitar up, a spotlight hit). */
  burst(amount: number) {
    this.crowdBurst = Math.max(this.crowdBurst, Math.min(1, Math.max(0, amount)));
    if (amount >= 0.5 && this.burstAge > 1.5) this.burstAge = 0;
  }

  /** An open note flashes every fret, a little softer, like the game. */
  private hit(lane: number, holdUntil: number, open = false, hopo = false) {
    this.holdUntil[lane] = holdUntil;
    this.judgeSerial++;
    this.judgeHopo = hopo;
    this.energy = Math.min(1, this.energy + 0.18);
    this.streak += 1;
    // Surge doubles the multiplier, as in the game (Judge.Multiplier).
    this.score += 50 * Math.min(4, 1 + Math.floor(this.streak / 10)) * (demoMeters(this.time).surgeOn ? 2 : 1);
    for (const l of open ? [0, 1, 2, 3, 4] : [lane]) {
      this.flash[l] = Math.max(this.flash[l], open ? 0.7 : 1);
      for (const fn of this.listeners) fn(l);
    }
  }
}

const devPerfParam =
  process.env.NODE_ENV !== "production" && typeof window !== "undefined" ? new URLSearchParams(window.location.search).get("perf") : null;
const devPerf = devPerfParam ? Number(devPerfParam) : undefined;
