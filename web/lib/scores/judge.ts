/**
 * The game's judge (game/src/Game/Judge.cs), ported line for line so the server can re-judge replays.
 * Doubles are doubles in both languages; the C# floats (the Surge meter) go through Math.fround so every
 * step rounds to single precision exactly as .NET does. Any change to Judge.cs must land here too:
 * tools/fixtures/judge-replays.json fails the web tests until it does.
 *
 * Only what scoring needs is ported: no HUD events, no diagnostics.
 */

const f = Math.fround;

export type Note = { t: number; lane: number; len: number; open: boolean; hopo: boolean; strum: boolean; tap: boolean };
export type Phrase = { t: number; len: number };
export type Leniency = "relaxed" | "standard" | "strict";
export type JudgementKind = "perfect" | "good" | "miss" | "overstrum";
export type Judgement = { kind: JudgementKind; offsetSec: number; lane: number; hopo: boolean };

const STRUM_GRACE = 0.07;
const BOUNCE_GUARD = 0.1;
const RELEASE_GRACE = 0.09;
const CHORD_EPSILON = 0.012;
export const OPEN_BIT = 1 << 5;
const FRET_BITS = 0x1f;
const HOPO_SLACK_BEATS = 0.002;
const NOTE_POINTS = 50;
const SURGE_EVERY_BEATS = 48;
const SURGE_LEN_BEATS = 8;
const SURGE_FIRST_AFTER_BEATS = 16;
const SURGE_MIN_CHORDS = 4;
const SURGE_PHRASE_FILL = f(0.25);
const SURGE_WHAMMY_PER_SEC = f(0.06);
const SURGE_FULL_BEATS = 32;
const SUSTAIN_POINTS_PER_SEC = 25;
/** Riffover's natural HOPO threshold: 170/480 of a beat (Chart.DefaultHopoThreshold). */
export const DEFAULT_HOPO_THRESHOLD = 170.0 / 480;

/** Phrase.Contains. */
const phraseContains = (p: Phrase, t: number) => t >= p.t - 0.0005 && t < p.t + p.len - 0.0005;

class NoteState {
  hit = false;
  missed = false;
  skipped = false;
  sustainActive = false;
  hitOffset = 0;
  hopo = false;
  surgePhrase = -1;
  surgeLost = false;
  releasedAt = NaN;
  tap = false;
  constructor(readonly note: Note) {}
  get resolved() {
    return this.hit || this.missed || this.skipped;
  }
  get t() {
    return this.note.t;
  }
  get lane() {
    return this.note.lane;
  }
  get open() {
    return this.note.open;
  }
  get bit() {
    return this.note.open ? OPEN_BIT : 1 << this.note.lane;
  }
  get end() {
    return this.note.t + this.note.len;
  }
}

class Chord {
  index = 0;
  t = 0;
  mask = 0;
  lowest = 99;
  hopo = false;
  tap = false;
  readonly notes: NoteState[] = [];
  get open() {
    return (this.mask & OPEN_BIT) !== 0;
  }
  get resolved() {
    return this.notes.every((n) => n.resolved);
  }
  get anyHit() {
    return this.notes.some((n) => n.hit);
  }
  get skipped() {
    return this.notes.every((n) => n.skipped);
  }
}

export class Judge {
  private notes: NoteState[] = [];
  private chords: Chord[] = [];
  private cursor = 0;
  private sustainAccum = 0;
  private pendingStrum = NaN;
  private lastHitAt = -Infinity;
  private beatLengthAt: ((t: number) => number) | null = null;
  private surgeLeft: number[] = [];

  hitWindow = 0.1;
  perfectWindow = 0.045;
  score = 0;
  streak = 0;
  maxStreak = 0;
  hits = 0;
  perfects = 0;
  misses = 0;
  overstrums = 0;
  surgeMeter = f(0);
  surgeActive = false;
  whammy = false;
  playable = 0;

  onJudged: ((j: Judgement) => void) | null = null;
  onSurgePhraseCompleted: (() => void) | null = null;

  get noteStates(): readonly { resolved: boolean; skipped: boolean }[] {
    return this.notes;
  }

  get baseMultiplier() {
    return Math.min(4, 1 + Math.trunc(this.streak / 10));
  }

  get multiplier() {
    return this.baseMultiplier * (this.surgeActive ? 2 : 1);
  }

  get surgeReady() {
    return !this.surgeActive && this.surgeMeter >= 0.5;
  }

  get accuracy() {
    return this.hits + this.misses === 0 ? 0 : this.hits / (this.hits + this.misses);
  }

  activateSurge() {
    if (!this.surgeReady) return false;
    this.surgeActive = true;
    return true;
  }

  setLeniency(leniency: Leniency) {
    [this.hitWindow, this.perfectWindow] = leniency === "relaxed" ? [0.13, 0.055] : leniency === "strict" ? [0.075, 0.035] : [0.1, 0.045];
  }

  load(notes: Note[], playableFrom: number, beatLengthAt: ((t: number) => number) | null, hopos: boolean, hopoThreshold: number | null, surge: Phrase[] | null) {
    this.notes = notes.map((n) => {
      const s = new NoteState(n);
      s.skipped = n.t < playableFrom;
      return s;
    });
    this.chords = [];
    // Stable here; in C# List.Sort isn't, but canonical charts have no two notes that compare equal and
    // would play differently (see JudgeChart: one note per time, lane and open).
    this.notes.sort((a, b) => (a.t !== b.t ? a.t - b.t : a.lane - b.lane));
    for (const n of this.notes) {
      let last: Chord | null = this.chords.length > 0 ? this.chords[this.chords.length - 1] : null;
      const bit = hopos ? n.bit : 1 << n.lane;
      if (last === null || n.t - last.t > CHORD_EPSILON || (last.mask & bit) !== 0) {
        last = new Chord();
        last.index = this.chords.length;
        last.t = n.t;
        this.chords.push(last);
      }
      last.notes.push(n);
      last.mask |= bit;
      last.lowest = Math.min(last.lowest, n.open && hopos ? 0 : n.lane);
    }

    if (hopos) {
      const threshold = hopoThreshold ?? DEFAULT_HOPO_THRESHOLD;
      for (let i = 0; i < this.chords.length; i++) {
        const c = this.chords[i];
        const forcedHopo = c.notes.some((n) => n.note.hopo);
        const forcedStrum = c.notes.some((n) => n.note.strum);
        c.tap = c.notes.some((n) => n.note.tap);
        let natural = false;
        if (i > 0 && threshold > 0 && beatLengthAt !== null && !forcedStrum) {
          const prev = this.chords[i - 1];
          const single = (c.mask & (c.mask - 1)) === 0;
          const prevSingle = (prev.mask & (prev.mask - 1)) === 0;
          const gap = c.t - prev.t;
          natural = single && (prevSingle ? c.mask !== prev.mask : (prev.mask & c.mask) === 0) && gap > 0.02 && gap <= (threshold + HOPO_SLACK_BEATS) * beatLengthAt(c.t);
        }
        c.hopo = c.tap || forcedHopo || natural;
        for (const n of c.notes) {
          n.hopo = c.hopo;
          n.tap = c.tap;
        }
      }
    }

    this.beatLengthAt = beatLengthAt;
    if (surge !== null) this.useSurgePhrases(surge);
    else this.markSurgePhrases();

    this.cursor = 0;
    this.sustainAccum = 0;
    this.pendingStrum = NaN;
    this.lastHitAt = -Infinity;
    this.score = this.streak = this.maxStreak = this.hits = this.perfects = this.misses = this.overstrums = 0;
    this.surgeMeter = f(0);
    this.surgeActive = false;
    this.playable = this.notes.filter((n) => !n.skipped).length;
  }

  update(songTime: number, dt: number, held: boolean[]) {
    if (!Number.isNaN(this.pendingStrum) && songTime - this.pendingStrum > STRUM_GRACE) {
      this.pendingStrum = NaN;
      this.overstrum();
    }

    while (this.cursor < this.chords.length && this.chords[this.cursor].resolved) this.cursor++;

    for (let i = this.cursor; i < this.chords.length; i++) {
      const c = this.chords[i];
      if (c.t > songTime - this.hitWindow) break;
      if (c.resolved) continue;
      for (const n of c.notes) {
        if (!n.resolved) {
          n.missed = true;
          this.misses++;
          this.loseSurgePhrase(n.surgePhrase);
        }
      }
      this.onJudged?.({ kind: "miss", offsetSec: 0, lane: c.lowest, hopo: c.hopo });
      this.breakStreak();
    }

    this.updateSustains(songTime, dt, held);
    this.updateSurge(songTime, dt);
  }

  private updateSurge(songTime: number, dt: number) {
    if (!this.surgeActive) return;
    const beat = this.beatLengthAt?.(songTime) ?? 0.5;
    this.surgeMeter = f(this.surgeMeter - f(dt / (SURGE_FULL_BEATS * Math.min(1.5, Math.max(0.25, beat)))));
    if (this.surgeMeter <= 0) {
      this.surgeMeter = f(0);
      this.surgeActive = false;
    }
  }

  private markSurgePhrases() {
    this.surgeLeft = [];
    const beatLengthAt = this.beatLengthAt;
    if (beatLengthAt === null || this.chords.length === 0) return;
    const first = this.chords.findIndex((c) => !c.skipped);
    if (first < 0) return;
    let t = this.chords[first].t + SURGE_FIRST_AFTER_BEATS * beatLengthAt(this.chords[first].t);
    let i = first;
    for (;;) {
      while (i < this.chords.length && this.chords[i].t < t) i++;
      if (i >= this.chords.length) return;
      const beat = beatLengthAt(this.chords[i].t);
      const start = this.chords[i].t;
      const end = start + SURGE_LEN_BEATS * beat;
      let j = i;
      while (j < this.chords.length && this.chords[j].t < end) j++;
      if (j - i >= SURGE_MIN_CHORDS) {
        const phrase = this.surgeLeft.length;
        let count = 0;
        for (let k = i; k < j; k++) {
          for (const n of this.chords[k].notes) {
            n.surgePhrase = phrase;
            count++;
          }
        }
        this.surgeLeft.push(count);
        t = start + SURGE_EVERY_BEATS * beat;
      } else {
        t = start + 4 * beat;
      }
      i = j;
    }
  }

  private useSurgePhrases(phrases: Phrase[]) {
    this.surgeLeft = [];
    // OrderBy(p => p.T) is a stable sort, as is Array.prototype.sort.
    for (const p of [...phrases].sort((a, b) => a.t - b.t)) {
      const members = this.notes.filter((n) => !n.skipped && n.surgePhrase < 0 && phraseContains(p, n.t));
      if (members.length === 0) continue;
      for (const n of members) n.surgePhrase = this.surgeLeft.length;
      this.surgeLeft.push(members.length);
    }
  }

  private loseSurgePhrase(phrase: number) {
    if (phrase < 0 || this.surgeLeft[phrase] < 0) return;
    this.surgeLeft[phrase] = -1;
    for (const n of this.notes) if (n.surgePhrase === phrase) n.surgeLost = true;
  }

  private surgeNoteHit(n: NoteState) {
    const p = n.surgePhrase;
    if (p < 0 || this.surgeLeft[p] <= 0) return;
    if (--this.surgeLeft[p] === 0) {
      this.surgeMeter = f(Math.min(1, f(this.surgeMeter + SURGE_PHRASE_FILL)));
      this.onSurgePhraseCompleted?.();
    }
  }

  private updateSustains(songTime: number, dt: number, held: boolean[]) {
    const start = Math.max(0, this.cursor - 24);
    for (let i = start; i < this.chords.length && this.chords[i].t <= songTime; i++) {
      for (const n of this.chords[i].notes) {
        if (!n.sustainActive) continue;
        if (songTime >= n.end) {
          n.sustainActive = false;
          continue;
        }
        if (!n.open && !held[n.lane]) {
          if (Number.isNaN(n.releasedAt)) n.releasedAt = songTime;
          if (songTime - n.releasedAt > RELEASE_GRACE) n.sustainActive = false;
          continue;
        }
        n.releasedAt = NaN;
        if (this.whammy && n.surgePhrase >= 0 && !n.surgeLost) {
          this.surgeMeter = f(Math.min(1, f(this.surgeMeter + f(f(dt) * SURGE_WHAMMY_PER_SEC))));
        }
        this.sustainAccum += dt * SUSTAIN_POINTS_PER_SEC * this.multiplier;
        if (this.sustainAccum >= 1) {
          const whole = Math.trunc(this.sustainAccum);
          this.score += whole;
          this.sustainAccum -= whole;
        }
      }
    }
  }

  strum(t: number, held: boolean[]) {
    if (!Number.isNaN(this.pendingStrum)) {
      if (t - this.pendingStrum < BOUNCE_GUARD) return;
      this.pendingStrum = NaN;
      this.overstrum();
    }
    const match = this.matchingChord(t, held);
    if (match !== null) {
      this.hitChord(match, t, true);
      return;
    }
    if (this.openChordNear(t) !== null) {
      this.pendingStrum = t;
      return;
    }
    if (t - this.lastHitAt < BOUNCE_GUARD) return;
    this.overstrum();
  }

  fretsChanged(t: number, held: boolean[]) {
    if (!Number.isNaN(this.pendingStrum)) {
      const strum = this.pendingStrum;
      const match = this.matchingChord(strum, held);
      if (match !== null) {
        this.pendingStrum = NaN;
        this.hitChord(match, strum, true);
      }
      return;
    }
    const c = this.openChordNear(t);
    if (c !== null && c.hopo && (c.tap || c.index === 0 || this.chords[c.index - 1].anyHit) && fretsMatch(c, held)) {
      this.hitChord(c, t, false);
    }
  }

  tapOpen(t: number) {
    const c = this.openChordNear(t);
    if (c !== null && c.open && (c.mask & FRET_BITS) === 0) this.hitChord(c, t, true);
  }

  tap(t: number, lane: number) {
    for (let i = this.cursor; i < this.chords.length; i++) {
      const c = this.chords[i];
      if (c.t > t + this.hitWindow) return;
      if (c.t < t - this.hitWindow) continue;
      for (const n of c.notes) {
        if (!n.resolved && !n.open && n.lane === lane) {
          this.registerHit(n, t);
          this.onJudged?.({ kind: this.grade(t - n.t), offsetSec: t - n.t, lane: n.lane, hopo: false });
          return;
        }
      }
    }
  }

  private openChordNear(t: number): Chord | null {
    for (let i = this.cursor; i < this.chords.length; i++) {
      const c = this.chords[i];
      if (c.t > t + this.hitWindow) return null;
      if (!c.resolved && c.t >= t - this.hitWindow) return c;
    }
    return null;
  }

  private matchingChord(t: number, held: boolean[]): Chord | null {
    for (let i = this.cursor; i < this.chords.length; i++) {
      const c = this.chords[i];
      if (c.t > t + this.hitWindow) return null;
      if (!c.resolved && c.t >= t - this.hitWindow && fretsMatch(c, held)) return c;
    }
    return null;
  }

  private grade(offset: number): JudgementKind {
    return Math.abs(offset) <= this.perfectWindow ? "perfect" : "good";
  }

  private hitChord(c: Chord, t: number, counted: boolean) {
    for (const n of c.notes) if (!n.resolved) this.registerHit(n, t);
    const offset = t - c.t;
    this.lastHitAt = t;
    this.onJudged?.({ kind: this.grade(offset), offsetSec: offset, lane: c.lowest, hopo: c.hopo && !counted });
  }

  private registerHit(n: NoteState, t: number) {
    n.hit = true;
    n.hitOffset = t - n.t;
    n.sustainActive = n.note.len > 0.15;
    n.releasedAt = NaN;
    this.hits++;
    if (Math.abs(n.hitOffset) <= this.perfectWindow) this.perfects++;
    this.streak++;
    this.maxStreak = Math.max(this.maxStreak, this.streak);
    this.score += NOTE_POINTS * this.multiplier;
    this.surgeNoteHit(n);
  }

  private overstrum() {
    this.overstrums++;
    this.onJudged?.({ kind: "overstrum", offsetSec: 0, lane: -1, hopo: false });
    this.breakStreak();
  }

  private breakStreak() {
    this.streak = 0;
  }
}

function heldMask(held: boolean[]) {
  let mask = 0;
  for (let i = 0; i < held.length; i++) if (held[i]) mask |= 1 << i;
  return mask;
}

function fretsMatch(c: Chord, held: boolean[]) {
  const mask = heldMask(held) & FRET_BITS;
  const frets = c.mask & FRET_BITS;
  if (c.open) return mask === frets;
  return mask >> c.lowest === frets >> c.lowest;
}
