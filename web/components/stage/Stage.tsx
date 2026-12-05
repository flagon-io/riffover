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

  return (
    <div className={`stage-poster absolute inset-0 overflow-hidden ${className}`}>
      <div className={`absolute inset-0 transition-opacity duration-[1400ms] ${ready ? "opacity-100" : "opacity-0"}`}>
        <StageCanvas variant={variant} onReady={onReady} onSong={onSong} />
      </div>
      {variant === "closeup" && song && <Hud song={song} />}
      {variant === "game" && song && <GameHud song={song} />}
    </div>
  );
}

// The HUD numbers change every frame, so they're written straight to the DOM. Those spans have no
// React children: React never owns the text nodes being replaced, so it can't trip over them later
// (the "removeChild: not a child of this node" class of error).
function Hud({ song }: { song: Song }) {
  const score = useRef<HTMLSpanElement>(null);
  const streak = useRef<HTMLSpanElement>(null);
  const mult = useRef<HTMLSpanElement>(null);

  useEffect(() => {
    let raf = 0;
    const tick = () => {
      if (score.current) score.current.textContent = song.score.toLocaleString("en-US").padStart(7, "0");
      if (streak.current) streak.current.textContent = String(song.streak);
      if (mult.current) mult.current.textContent = `${Math.min(4, 1 + Math.floor(song.streak / 10))}×`;
      raf = requestAnimationFrame(tick);
    };
    tick();
    return () => cancelAnimationFrame(raf);
  }, [song]);

  return (
    <div className="pointer-events-none absolute top-[16%] right-[5%] hidden flex-col items-end gap-2 font-mono text-white md:flex">
      <div className="flex items-center gap-3 rounded-md border border-white/15 bg-black/55 px-3 py-1.5 backdrop-blur-sm">
        <span className="text-[10px] uppercase tracking-[0.2em] text-white/50">Score</span>
        <span ref={score} className="text-lg tabular-nums tracking-wider text-amber" />
      </div>
      <div className="flex items-center gap-2">
        <span
          ref={mult}
          className="grid size-14 place-items-center rounded-full border-2 border-amber bg-black/60 font-display text-2xl text-amber shadow-[0_0_24px_rgba(255,178,46,0.45)]"
        />
        <div className="rounded-md border border-white/15 bg-black/55 px-3 py-1.5 backdrop-blur-sm">
          <span className="block text-[10px] uppercase tracking-[0.2em] text-white/50">Streak</span>
          <span ref={streak} className="text-lg tabular-nums" />
        </div>
      </div>
    </div>
  );
}

/** The game's in-song HUD (Hud.Play.cs), scaled to a card: progress bar, score, multiplier ring, streak. */
function GameHud({ song }: { song: Song }) {
  const score = useRef<HTMLSpanElement>(null);
  const streak = useRef<HTMLSpanElement>(null);
  const mult = useRef<HTMLSpanElement>(null);
  const bar = useRef<HTMLDivElement>(null);

  useEffect(() => {
    let raf = 0;
    const tick = () => {
      if (score.current) score.current.textContent = song.score.toLocaleString("en-US").padStart(7, "0");
      if (streak.current) streak.current.textContent = String(song.streak);
      if (mult.current) mult.current.textContent = `${Math.min(4, 1 + Math.floor(song.streak / 10))}×`;
      if (bar.current) bar.current.style.width = `${((song.time % 150) / 150) * 100}%`;
      raf = requestAnimationFrame(tick);
    };
    tick();
    return () => cancelAnimationFrame(raf);
  }, [song]);

  return (
    <div className="pointer-events-none absolute inset-0 font-mono text-white">
      <div className="absolute inset-x-0 top-0 h-[3px] bg-white/10">
        <div ref={bar} className="h-full bg-amber" />
      </div>
      <div className="absolute top-3 left-3.5 leading-tight">
        <span className="block font-display text-lg uppercase">Riffover</span>
        <span className="block text-[9px] uppercase tracking-[0.2em] text-white/50">Demo song</span>
      </div>
      <div className="absolute top-3 right-3 flex flex-col items-end gap-1.5">
        <div className="flex items-center gap-2 rounded-md border border-white/15 bg-black/55 px-2 py-1">
          <span className="text-[8px] uppercase tracking-[0.2em] text-white/50">Score</span>
          <span ref={score} className="text-sm tabular-nums tracking-wider text-amber" />
        </div>
        <div className="flex items-center gap-1.5">
          <span
            ref={mult}
            className="grid size-9 place-items-center rounded-full border-2 border-amber bg-black/60 font-display text-base text-amber"
          />
          <div className="rounded-md border border-white/15 bg-black/55 px-2 py-0.5">
            <span className="block text-[8px] uppercase tracking-[0.2em] text-white/50">Streak</span>
            <span ref={streak} className="block text-sm tabular-nums" />
          </div>
        </div>
      </div>
    </div>
  );
}
