"use client";

import dynamic from "next/dynamic";
import { useCallback, useEffect, useRef, useState } from "react";
import type { Variant } from "./Scene";
import type { Song } from "./song";

const StageCanvas = dynamic(() => import("./StageCanvas"), { ssr: false });

/**
 * The live 3D stage. three.js loads only on the client, after the page is interactive;
 * until then (and if WebGL is unavailable) the CSS poster behind it carries the look.
 */
export default function Stage({ variant, className = "" }: { variant: Variant; className?: string }) {
  const [ready, setReady] = useState(false);
  const [song, setSong] = useState<Song | null>(null);
  const onReady = useCallback(() => setReady(true), []);
  const onSong = useCallback((s: Song) => setSong(s), []);
  // Hidden with its page (see StageCanvas), the canvas is dropped: fade the fresh one in again when it's back.
  useEffect(() => () => setReady(false), []);

  return (
    <div className={`stage-poster absolute inset-0 overflow-hidden ${className}`}>
      <div className={`absolute inset-0 transition-opacity duration-[1400ms] ${ready ? "opacity-100" : "opacity-0"}`}>
        <StageCanvas variant={variant} onReady={onReady} onSong={onSong} />
      </div>
      {variant === "game" && song && <GameHud song={song} />}
    </div>
  );
}

// The HUD numbers change every frame, so they're written straight to the DOM. Those spans have no
// React children: React never owns the text nodes being replaced, so it can't trip over them later
// (the "removeChild: not a child of this node" class of error).
/**
 * The game's in-song HUD (Hud.Play.cs, Hud.Rails.cs), scaled to a card: the progress bar, the song
 * top-left, score, streak and accuracy top-right, the multiplier beside the crowd rail's cap at the
 * strike line (NO FAIL under it: the demo can't fail), and each judgement popping in the gutter right
 * of the strike line. The crowd and Surge meters are on the highway's rails, in the 3D scene. No
 * centre banners: the streak box pops on every 25 notes and the multiplier tile on each step up.
 */
const LOOP_LEN = 150;
const clock = (s: number) => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, "0")}`;

function GameHud({ song }: { song: Song }) {
  const root = useRef<HTMLDivElement>(null);
  const score = useRef<HTMLSpanElement>(null);
  const streakBox = useRef<HTMLDivElement>(null);
  const streak = useRef<HTMLSpanElement>(null);
  const mult = useRef<HTMLSpanElement>(null);
  const tile = useRef<HTMLDivElement>(null);
  const tileBox = useRef<HTMLDivElement>(null);
  const notches = useRef<HTMLSpanElement>(null);
  const bar = useRef<HTMLDivElement>(null);
  const time = useRef<HTMLSpanElement>(null);
  const judge = useRef<HTMLDivElement>(null);
  const judgeSub = useRef<HTMLSpanElement>(null);

  useEffect(() => {
    let raf = 0;
    // When things last happened, on the page's clock (seconds): a step up, a streak milestone, a judgement.
    const at = { step: -10, streak: -10, judge: -10 };
    let lastStep = 1;
    let lastStreak = song.streak;
    let lastJudge = song.judgeSerial;
    const tick = () => {
      const now = performance.now() / 1000;
      const step = Math.min(4, 1 + Math.floor(song.streak / 10));
      if (step > lastStep) at.step = now;
      lastStep = step;
      // The game's Judge fires a streak milestone every 25 notes.
      if (Math.floor(song.streak / 25) > Math.floor(lastStreak / 25)) at.streak = now;
      lastStreak = song.streak;
      if (song.judgeSerial !== lastJudge) {
        lastJudge = song.judgeSerial;
        at.judge = now;
        if (judgeSub.current) judgeSub.current.textContent = song.judgeHopo ? "Hammer-on" : "";
      }

      if (score.current) score.current.textContent = song.score.toLocaleString("en-US").padStart(7, "0");
      if (streak.current) streak.current.textContent = String(song.streak);
      if (mult.current) mult.current.textContent = `${step}×`;
      if (notches.current) {
        const lit = step >= 4 ? 10 : song.streak % 10;
        const kids = notches.current.children;
        for (let i = 0; i < kids.length; i++) (kids[i] as HTMLElement).dataset.lit = i < lit ? "1" : "";
      }
      if (tile.current && tileBox.current) {
        const c = song.capLeft;
        tile.current.style.visibility = c.known ? "visible" : "hidden";
        tile.current.style.left = `calc(${(c.x * 100).toFixed(2)}% - 14px)`;
        tile.current.style.top = `calc(${(c.y * 100).toFixed(2)}% - 1px)`;
        tileBox.current.dataset.full = step >= 4 ? "1" : "";
        tileBox.current.classList.toggle("cut-chip", step >= 4); // live: the top step
        // A small pop when the multiplier steps up (Hud.Rails.cs).
        const pt = Math.min(1, Math.max(0, (now - at.step) / 0.25));
        tileBox.current.style.transform = `scale(${1 + 0.1 * (1 - pt) * (1 - pt)})`;
      }
      if (streakBox.current) {
        // A streak milestone: the box pops to about 1.12 and flashes amber, easing back over a quarter second.
        const k = 1 - Math.min(1, Math.max(0, (now - at.streak) / 0.25));
        const e = k * k;
        streakBox.current.style.transform = `scale(${1 + 0.12 * e})`;
        streakBox.current.style.borderColor = `color-mix(in srgb, var(--color-amber) ${(e * 100).toFixed(0)}%, rgb(255 255 255 / 0.15))`;
        if (streak.current) streak.current.style.color = `color-mix(in srgb, var(--color-amber-hot) ${(e * 100).toFixed(0)}%, white)`;
      }
      if (judge.current && root.current) {
        // Judgement: a quick pop beside the strike line, a small drift up, gone in about half a second.
        // In the gutter right of the strike line, or above the far end when the gutter's too narrow.
        const w = root.current.clientWidth;
        const h = root.current.clientHeight;
        const s = h / 900;
        const jt = now - at.judge;
        const ja = Math.min(1, Math.max(0, 1 - (jt - 0.22) / 0.25));
        const pop = 1.18 - 0.18 * Math.min(1, jt / 0.07);
        const sr = song.strikeRight;
        const far = song.highwayFar;
        const jw = judge.current.offsetWidth;
        let x = sr.x * w + 40 * s;
        let y = sr.y * h - 80 * s;
        let left = true;
        if (x + Math.max(jw * 1.2, 190 * s) > w - 24 * s) {
          x = far.x * w;
          y = Math.max(far.y * h - 30 * s, 24);
          left = false;
        }
        judge.current.style.visibility = sr.known && ja > 0 ? "visible" : "hidden";
        judge.current.style.opacity = ja.toFixed(3);
        judge.current.style.transform = `translate(${x.toFixed(1)}px, ${(y - jt * 14 * s).toFixed(1)}px) translate(${left ? "0" : "-50%"}, -50%) scale(${pop.toFixed(3)})`;
        judge.current.style.transformOrigin = left ? "left center" : "center";
      }
      const t = song.time % LOOP_LEN;
      if (bar.current) bar.current.style.width = `${(t / LOOP_LEN) * 100}%`;
      if (time.current) time.current.textContent = `${clock(t)} / ${clock(LOOP_LEN)}`;
      raf = requestAnimationFrame(tick);
    };
    tick();
    return () => cancelAnimationFrame(raf);
  }, [song]);

  return (
    <div ref={root} className="pointer-events-none absolute inset-0 overflow-hidden font-mono text-white">
      <div className="absolute inset-x-0 top-0 h-[3px] bg-white/8">
        <div ref={bar} className="h-full bg-amber" />
      </div>
      <div className="absolute top-3 left-3.5 leading-tight [text-shadow:0_1px_6px_rgb(0_0_0/0.8)]">
        <span className="block font-display text-lg leading-none">Demo Song</span>
        <span className="mt-0.5 block font-sans text-[10px] font-bold text-white/70">Riffover</span>
        <span ref={time} className="block text-[8px] tracking-[0.2em] text-white/45" />
      </div>
      <div className="absolute top-3 right-3 flex flex-col items-end gap-1.5">
        <div className="flex items-center gap-2 cut-sm border border-white/15 bg-black/55 px-2 py-1">
          <span className="text-[8px] uppercase tracking-[0.2em] text-white/60">Score</span>
          <span ref={score} className="text-sm tabular-nums tracking-wider text-amber" />
        </div>
        <div ref={streakBox} className="flex origin-right items-center gap-2 cut-sm border border-white/15 bg-black/55 px-2 py-1">
          <span className="text-[8px] uppercase tracking-[0.2em] text-white/60">Streak</span>
          <span ref={streak} className="min-w-6 text-right text-sm tabular-nums" />
        </div>
        <span className="text-[7px] uppercase tracking-[0.2em] text-white/60 [text-shadow:0_1px_4px_rgb(0_0_0/0.8)]">100% accuracy</span>
      </div>
      <div ref={tile} style={{ visibility: "hidden" }} className="absolute flex -translate-x-full -translate-y-1/2 flex-col items-end gap-0.5">
        <div
          ref={tileBox}
          className="flex flex-col items-center gap-0.5 cut-sm border border-white/15 bg-black/70 px-1.5 pt-0.5 pb-1 data-[full=1]:border-amber/70"
        >
          <span ref={mult} className="font-display text-base leading-none text-amber" />
          <span ref={notches} className="flex gap-px" aria-hidden="true">
            {Array.from({ length: 10 }, (_, i) => (
              <span key={i} className="block h-[3px] w-[3px] bg-white/16 data-[lit=1]:bg-amber" />
            ))}
          </span>
        </div>
        <span className="text-[6px] uppercase tracking-[0.2em] text-white/60">No fail</span>
      </div>
      <div ref={judge} style={{ visibility: "hidden" }} className="absolute top-0 left-0 flex flex-col leading-none [text-shadow:0_1px_6px_rgb(0_0_0/0.8)]">
        <span className="font-display text-base uppercase text-amber-hot">Perfect</span>
        <span ref={judgeSub} className="pl-px text-[6px] uppercase tracking-[0.2em] text-white/60 empty:hidden" />
      </div>
    </div>
  );
}
