"use client";

import dynamic from "next/dynamic";
import { useCallback, useEffect, useRef, useState } from "react";
import type { Variant } from "./Scene";
import { type Song, demoMeters } from "./song";
import game from "@/assets/stage/game.webp";
import heroTall from "@/assets/stage/hero-tall.webp";
import heroWide from "@/assets/stage/hero-wide.webp";
import heroWideSmall from "@/assets/stage/hero-wide-1400.webp";

const StageCanvas = dynamic(() => import("./StageCanvas"), { ssr: false });

/**
 * The live 3D stage. three.js loads only on the client, after the page is interactive;
 * until then (and if WebGL is unavailable) a still of the same stage shows, with CSS glows under it while it loads.
 */
export default function Stage({ variant, className = "" }: { variant: Variant; className?: string }) {
  const [ready, setReady] = useState(false);
  const [song, setSong] = useState<Song | null>(null);
  const onReady = useCallback(() => setReady(true), []);
  const onGone = useCallback(() => setReady(false), []);
  const onSong = useCallback((s: Song) => setSong(s), []);
  // Hidden with its page (see StageCanvas), the canvas is dropped: fade the fresh one in again when it's back.
  useEffect(() => () => setReady(false), []);

  return (
    <div className={`stage-poster absolute inset-0 overflow-hidden ${className}`}>
      <Still variant={variant} />
      <div data-ready={ready} className={`absolute inset-0 transition-opacity duration-[1400ms] ${ready ? "opacity-100" : "opacity-0"}`}>
        <StageCanvas variant={variant} onReady={onReady} onGone={onGone} onSong={onSong} />
      </div>
      {variant === "game" && song && <GameHud song={song} />}
    </div>
  );
}

/**
 * A frame of the stage itself (npm run posters), in the page's HTML so it's there before any script. The camera's vertical
 * angle is fixed, so a wide still cropped at the sides lines up with the live stage that fades in over it; held upright, the
 * hero uses another angle, so it has a still of its own.
 */
function Still({ variant }: { variant: Variant }) {
  const hero = variant === "hero";
  return (
    <picture>
      {hero && <source media="(orientation: portrait)" srcSet={heroTall.src} />}
      {hero && (
        <source
          srcSet={`${heroWideSmall.src} ${heroWideSmall.width}w, ${heroWide.src} ${heroWide.width}w`}
          sizes={`max(100vw, ${Math.round((heroWide.width / heroWide.height) * 100)}vh)`}
        />
      )}
      <img
        src={hero ? heroWide.src : game.src}
        alt=""
        loading={hero ? "eager" : "lazy"}
        fetchPriority={hero ? "high" : "auto"}
        decoding="async"
        className="absolute inset-0 size-full object-cover"
      />
    </picture>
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
 * centre banners: the streak box pops on every 25 notes with a "25 STREAK" tag beside it, and the
 * multiplier tile pops on each step up (Surge doubling it to 8× included, in Surge's blue).
 */
const LOOP_LEN = 150;
const AMBER = "var(--color-amber)";
const AMBER_HOT = "var(--color-amber-hot)";
const SURGE_BLUE = "#5cc8ff";
const clock = (s: number) => `${Math.floor(s / 60)}:${String(Math.floor(s % 60)).padStart(2, "0")}`;

function GameHud({ song }: { song: Song }) {
  const root = useRef<HTMLDivElement>(null);
  const score = useRef<HTMLSpanElement>(null);
  const streakBox = useRef<HTMLDivElement>(null);
  const streak = useRef<HTMLSpanElement>(null);
  const streakTag = useRef<HTMLSpanElement>(null);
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
    let lastMult = 1;
    let lastStreak = song.streak;
    let lastJudge = song.judgeSerial;
    const tick = () => {
      const now = performance.now() / 1000;
      const step = Math.min(4, 1 + Math.floor(song.streak / 10));
      const surge = demoMeters(song.time).surgeOn;
      const multiplier = step * (surge ? 2 : 1);
      if (multiplier > lastMult) at.step = now;
      lastMult = multiplier;
      // The game's Judge fires a streak milestone every 25 notes.
      if (Math.floor(song.streak / 25) > Math.floor(lastStreak / 25)) {
        at.streak = now;
        if (streakTag.current) streakTag.current.textContent = `${Math.floor(song.streak / 25) * 25} streak`;
      }
      lastStreak = song.streak;
      if (song.judgeSerial !== lastJudge) {
        lastJudge = song.judgeSerial;
        at.judge = now;
        if (judgeSub.current) judgeSub.current.textContent = song.judgeHopo ? "Hammer-on" : "";
      }

      if (score.current) score.current.textContent = song.score.toLocaleString("en-US").padStart(7, "0");
      if (streak.current) streak.current.textContent = String(song.streak);
      const ink = surge ? SURGE_BLUE : AMBER;
      if (mult.current) {
        mult.current.textContent = `${multiplier}×`;
        mult.current.style.color = ink;
      }
      if (notches.current) {
        const lit = step >= 4 ? 10 : song.streak % 10;
        const kids = notches.current.children;
        for (let i = 0; i < kids.length; i++) (kids[i] as HTMLElement).style.background = i < lit ? ink : "";
      }
      if (tile.current && tileBox.current) {
        const c = song.capLeft;
        tile.current.style.visibility = c.known ? "visible" : "hidden";
        tile.current.style.left = `calc(${(c.x * 100).toFixed(2)}% - 14px)`;
        tile.current.style.top = `calc(${(c.y * 100).toFixed(2)}% - 1px)`;
        const live = step >= 4 || surge; // the top step, or Surge doubling it
        tileBox.current.classList.toggle("cut-chip", live);
        tileBox.current.style.setProperty("--chip", ink);
        // A pop when the multiplier steps up (Hud.Rails.cs; it has no banner of its own): it grows, its fill and outline flash.
        const pt = Math.min(1, Math.max(0, (now - at.step) / 0.3));
        const f = (1 - pt) * (1 - pt);
        tileBox.current.style.transform = `scale(${(1 + 0.16 * f).toFixed(3)})`;
        tileBox.current.style.backgroundColor = `color-mix(in srgb, color-mix(in srgb, ${ink} 35%, transparent) ${(f * 60).toFixed(0)}%, rgb(0 0 0 / 0.7))`;
        const edge = live ? `color-mix(in srgb, ${ink} 70%, transparent)` : "rgb(255 255 255 / 0.15)";
        tileBox.current.style.borderColor = `color-mix(in srgb, ${ink} ${(f * 100).toFixed(0)}%, ${edge})`;
      }
      if (streakBox.current) {
        // A streak milestone (Hud.Players.cs, ProcessStreakPop): the box pops to about 1.12 and flashes
        // amber, easing back over a quarter second; its tag stays a little longer beside it, then fades.
        const k = 1 - Math.min(1, Math.max(0, (now - at.streak) / 0.25));
        const e = k * k;
        streakBox.current.style.transform = `scale(${1 + 0.12 * e})`;
        streakBox.current.style.borderColor = `color-mix(in srgb, ${AMBER_HOT} ${(e * 100).toFixed(0)}%, rgb(255 255 255 / 0.15))`;
        if (streak.current) streak.current.style.color = `color-mix(in srgb, ${AMBER_HOT} ${(e * 100).toFixed(0)}%, white)`;
        if (streakTag.current) {
          const tt = Math.min(1, Math.max(0, (now - at.streak) / 1.1));
          streakTag.current.style.opacity = (tt < 1 ? Math.min(1, Math.max(0, 1.4 - tt * 1.4)) : 0).toFixed(3);
        }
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
        <span className="mt-0.5 block font-sans text-[10px] font-bold text-white/78">Riffover</span>
        <span ref={time} className="block text-[9px] tracking-[0.2em] text-white/78" />
      </div>
      <div className="absolute top-3 right-3 flex flex-col items-end gap-1.5">
        <div className="flex items-center gap-2 cut-sm border border-white/15 bg-black/55 px-2 py-1">
          <span className="text-[9px] uppercase tracking-[0.2em] text-white/78">Score</span>
          <span ref={score} className="text-sm tabular-nums tracking-wider text-amber" />
        </div>
        <div className="relative">
          <div ref={streakBox} className="flex items-center gap-2 cut-sm border border-white/15 bg-black/55 px-2 py-1">
            <span className="text-[9px] uppercase tracking-[0.2em] text-white/78">Streak</span>
            <span ref={streak} className="min-w-6 text-right text-sm tabular-nums" />
          </div>
          {/* Beside the box, outside the layout, so nothing shifts. */}
          <span
            ref={streakTag}
            style={{ opacity: 0 }}
            className="absolute top-1/2 right-full mr-3 -translate-y-1/2 text-[9px] whitespace-nowrap uppercase tracking-[0.2em] text-amber-hot [text-shadow:0_1px_4px_rgb(0_0_0/0.8)]"
          />
        </div>
        <span className="text-[8px] uppercase tracking-[0.2em] text-white/78 [text-shadow:0_1px_4px_rgb(0_0_0/0.8)]">100% accuracy</span>
      </div>
      <div ref={tile} style={{ visibility: "hidden" }} className="absolute flex -translate-x-full -translate-y-1/2 flex-col items-end gap-0.5">
        <div
          ref={tileBox}
          className="flex flex-col items-center gap-0.5 cut-sm border border-white/15 bg-black/70 px-1.5 pt-0.5 pb-1"
        >
          <span ref={mult} className="font-display text-base leading-none text-amber" />
          <span ref={notches} className="flex gap-px" aria-hidden="true">
            {Array.from({ length: 10 }, (_, i) => (
              <span key={i} className="block size-[3px] bg-white/16" />
            ))}
          </span>
        </div>
        <span className="text-[7px] uppercase tracking-[0.2em] text-white/78">No fail</span>
      </div>
      <div ref={judge} style={{ visibility: "hidden" }} className="absolute top-0 left-0 flex flex-col leading-none [text-shadow:0_1px_6px_rgb(0_0_0/0.8)]">
        <span className="font-display text-base uppercase text-amber-hot">Perfect</span>
        <span ref={judgeSub} className="pl-px text-[7px] uppercase tracking-[0.2em] text-white/78 empty:hidden" />
      </div>
    </div>
  );
}
