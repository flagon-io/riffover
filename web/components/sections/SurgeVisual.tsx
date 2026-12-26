"use client";

import { useEffect, useRef } from "react";
import { fretColors } from "@/components/sections/GameScreen";
import * as surge from "@/components/stage/surge";

/*
 * Surge on the Features page: the game's highway under power (game/src/Stage/StageScene.Surge.cs) drawn on a small 2D
 * canvas, so it costs a few hundred small draws a frame and nothing to download. It loops: Surge goes on (a front
 * races up the highway, the strike line flashes, sparks fly off the frets), runs with blue fire blown back off both
 * rails, light rushing down the lanes and a forked bolt leaping along a rail every half second, falters as
 * the meter runs out, goes off for a beat, and goes on again. With prefers-reduced-motion it's one still frame,
 * and it only animates while it's on screen.
 */

const W = 400;
const H = 300;
const CYCLE = 7.5; // seconds: on and draining until ON_FOR, then off until it goes on again
const ON_FOR = 6.6;
const SPEED = 7; // world units a second, as the notes come
const STRIKE_Y = 236;
const HORIZON = 44;
const F = (STRIKE_Y - HORIZON) * 2.2; // camera height 1, strike line 2.2 units ahead
const XK = 0.44;
const HALF = 1.4; // the lanes' half width
const EDGE = 1.62; // the runway's edge
const FAR = 24;

// Colors (linear values from the game, as display colors).
const CORE = "#eef9ff";
const GLOW = "92,200,255"; // 5cc8ff
const DEEP = "40,86,255";

function proj(x: number, z: number, h = 0) {
  const d = z + 2.2;
  return [W / 2 + (x * F * XK) / d, HORIZON + ((1 - h) * F) / d] as const;
}

function hash(a: number, b: number) {
  const s = Math.sin(a * 127.1 + b * 311.7) * 43758.5453;
  return s - Math.floor(s);
}

/** Jagged noise in -1..1: straight runs between random kinks, like a lightning bolt. */
function jag(x: number, seed: number) {
  const i = Math.floor(x);
  const f = x - i;
  return (hash(i, seed) * (1 - f) + hash(i + 1, seed) * f) * 2 - 1;
}

/** Smooth noise, 0..1. */
function noise(x: number, seed: number) {
  const i = Math.floor(x);
  const f = x - i;
  const e = f * f * (3 - 2 * f);
  return hash(i % 289, seed) * (1 - e) + hash((i + 1) % 289, seed) * e;
}

/** A round soft light in one color, drawn once and stretched wherever it's needed. */
const sprites = new Map<string, HTMLCanvasElement>();
function glowSprite(rgb: string) {
  let c = sprites.get(rgb);
  if (!c) {
    c = document.createElement("canvas");
    c.width = c.height = 64;
    const x = c.getContext("2d")!;
    const g = x.createRadialGradient(32, 32, 0, 32, 32, 32);
    g.addColorStop(0, `rgba(${rgb},1)`);
    g.addColorStop(0.4, `rgba(${rgb},0.45)`);
    g.addColorStop(1, `rgba(${rgb},0)`);
    x.fillStyle = g;
    x.fillRect(0, 0, 64, 64);
    sprites.set(rgb, c);
  }
  return c;
}

type Spark = { x: number; y: number; vx: number; vy: number; life: number; rgb: string };
type State = { sparks: Spark[]; hits: Set<string>; cycle: number };

const notes: { lane: number; at: number }[] = [
  { lane: 1, at: 0.4 },
  { lane: 3, at: 0.9 },
  { lane: 2, at: 1.4 },
  { lane: 0, at: 1.65 },
  { lane: 4, at: 2.1 },
  { lane: 1, at: 2.6 },
  { lane: 2, at: 2.6 },
  { lane: 3, at: 3.2 },
  { lane: 0, at: 3.7 },
];
const LOOP = 4;

function draw(ctx: CanvasRenderingContext2D, t: number, state: State, dt: number) {
  const { sparks, hits } = state;
  const cyc = t % CYCLE;
  const on = cyc < ON_FOR;
  const meter = on ? 1 - cyc / ON_FOR : 0;
  const fadeOut = on ? 1 : Math.max(0, 1 - (cyc - ON_FOR) / 0.35);
  // Surge's timing is the game's (stage/surge.ts, shared with the 3D stage).
  const k = on ? surge.strength(Math.min(1, cyc * 6), meter, t, 2) : 0.55 * fadeOut;
  const age = cyc;

  ctx.globalCompositeOperation = "source-over";
  ctx.clearRect(0, 0, W, H);

  // The board: near-black navy, darker toward the far end.
  const [nlx, nly] = proj(-EDGE, -0.5);
  const [nrx] = proj(EDGE, -0.5);
  const [flx, fly] = proj(-EDGE, FAR);
  const [frx] = proj(EDGE, FAR);
  const board = ctx.createLinearGradient(0, fly, 0, nly);
  board.addColorStop(0, "#05060f");
  board.addColorStop(1, k > 0 ? "#0a1534" : "#14121c");
  ctx.fillStyle = board;
  ctx.beginPath();
  ctx.moveTo(nlx, nly);
  ctx.lineTo(nrx, nly);
  ctx.lineTo(frx, fly);
  ctx.lineTo(flx, fly);
  ctx.closePath();
  ctx.fill();
  ctx.save();
  ctx.clip();

  /** A soft light: an ellipse that fades to nothing at its edge. */
  const light = (x: number, y: number, rx: number, ry: number, turn: number, rgb: string, a: number) => {
    if (a <= 0.01) return;
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(turn);
    ctx.globalAlpha = Math.min(1, a);
    ctx.drawImage(glowSprite(rgb), -rx, -ry, rx * 2, ry * 2);
    ctx.restore();
  };

  ctx.globalCompositeOperation = "lighter";
  const scroll = (t * SPEED) % 1.4;
  if (k > 0) {
    // Plasma under the board: soft streaks rushing at the player, from a camera a little higher (so they sit deeper).
    const deep = (x: number, z: number) => {
      const d = z + 2.2;
      return [W / 2 + (x * F * XK) / d, HORIZON + (1.32 * F) / d] as const;
    };
    for (let i = 0; i < 26; i++) {
      const run = t * (0.45 + 0.35 * hash(i, 1)) + hash(i, 2);
      const x = (hash(i, 3 + Math.floor(run)) - 0.5) * 4;
      const z = (1 - (run - Math.floor(run))) * FAR - 1.4;
      const [ax, ay] = deep(x, Math.max(-1.2, z));
      const [bx, by] = deep(x, Math.max(-1.2, z) + 3.5 + 3 * hash(i, 4));
      const near = 1 - Math.max(0, z) / FAR;
      const long = Math.hypot(ax - bx, ay - by);
      light((ax + bx) / 2, (ay + by) / 2, 4 + 20 * near * near, long * 0.7, Math.atan2(bx - ax, ay - by), i % 3 ? DEEP : GLOW, (i % 3 ? 0.75 : 0.35) * k * near);
    }
  }

  // Beat lines and lane dividers on the surface.
  ctx.lineWidth = 1;
  for (let z = (1.4 - scroll) % 1.4; z < FAR; z += 1.4) {
    const [ax, ay] = proj(-HALF, z);
    const [bx] = proj(HALF, z);
    ctx.strokeStyle = `rgba(255,255,255,${0.09 * (1 - z / FAR)})`;
    ctx.beginPath();
    ctx.moveTo(ax, ay);
    ctx.lineTo(bx, ay);
    ctx.stroke();
  }
  for (let i = 1; i <= 4; i++) {
    const x = -HALF + i * 0.56;
    const [ax, ay] = proj(x, -0.9);
    const [bx, by] = proj(x, FAR);
    ctx.strokeStyle = "rgba(255,255,255,0.06)";
    ctx.beginPath();
    ctx.moveTo(ax, ay);
    ctx.lineTo(bx, by);
    ctx.stroke();
  }

  const bolt = (pts: [number, number][], a: number, width = 1.3) => {
    if (a <= 0.01 || pts.length < 2) return;
    ctx.beginPath();
    ctx.moveTo(pts[0][0], pts[0][1]);
    for (const p of pts) ctx.lineTo(p[0], p[1]);
    ctx.strokeStyle = `rgba(${GLOW},${0.16 * a})`;
    ctx.lineWidth = width * 9;
    ctx.stroke();
    ctx.strokeStyle = `rgba(${GLOW},${0.22 * a})`;
    ctx.lineWidth = width * 5;
    ctx.stroke();
    ctx.strokeStyle = `rgba(${GLOW},${0.5 * a})`;
    ctx.lineWidth = width * 2.2;
    ctx.stroke();
    ctx.strokeStyle = CORE;
    ctx.globalAlpha = Math.min(1, a);
    ctx.lineWidth = width;
    ctx.stroke();
    ctx.globalAlpha = 1;
  };

  if (k > 0) {
    // Lane edges glow.
    for (const s of [-1, 1]) {
      const [ax, ay] = proj(s * HALF, -0.9);
      const [bx, by] = proj(s * HALF, FAR * 0.8);
      const g = ctx.createLinearGradient(0, by, 0, ay);
      g.addColorStop(0, `rgba(${GLOW},0)`);
      g.addColorStop(1, `rgba(${GLOW},${0.7 * k})`);
      ctx.strokeStyle = g;
      ctx.lineWidth = 3;
      ctx.beginPath();
      ctx.moveTo(ax, ay);
      ctx.lineTo(bx, by);
      ctx.stroke();
    }

    // Comets of light running down the lane dividers.
    for (let i = 1; i <= 4 && on; i++) {
      const x = -HALF + i * 0.56;
      for (let c = 0; c < 3; c++) {
        const run = t * 0.75 + hash(i, 7) + c / 3;
        const z = (1 - (run - Math.floor(run))) * (FAR + 3) - 2;
        const [ax, ay] = proj(x, Math.max(-0.9, z));
        const [bx, by] = proj(x, Math.max(-0.9, z) + 3);
        const a = surge.arcs(meter) * k * Math.min(1, (FAR - z) / 8);
        if (a <= 0) continue;
        for (const [width, rgb, alpha] of [[5, GLOW, 0.35], [1.5, "238,249,255", 1]] as const) {
          const g = ctx.createLinearGradient(0, by, 0, ay + 0.01);
          g.addColorStop(0, `rgba(${rgb},0)`);
          g.addColorStop(1, `rgba(${rgb},${alpha * a})`);
          ctx.strokeStyle = g;
          ctx.lineWidth = width;
          ctx.beginPath();
          ctx.moveTo(ax, ay);
          ctx.lineTo(bx, by);
          ctx.stroke();
        }
      }
    }
  }
  ctx.restore();

  ctx.globalCompositeOperation = "lighter";
  if (k > 0 && on) {
    const power = surge.arcs(meter);
    for (const s of [-1, 1]) {
      // The rail itself burns.
      const [rx, ry] = proj(s * EDGE, 0.1);
      const [qx, qy] = proj(s * EDGE, FAR * 0.8);
      for (const [width, rgb, alpha] of [[7, DEEP, 0.5], [3, GLOW, 0.5], [1.2, "238,249,255", 0.9]] as const) {
        const g = ctx.createLinearGradient(0, qy, 0, ry);
        g.addColorStop(0, `rgba(${rgb},0)`);
        g.addColorStop(0.75, `rgba(${rgb},${alpha * k})`);
        g.addColorStop(1, `rgba(${rgb},0)`);
        ctx.strokeStyle = g;
        ctx.lineWidth = width;
        ctx.beginPath();
        ctx.moveTo(rx, ry);
        ctx.lineTo(qx, qy);
        ctx.stroke();
      }

      // Blue fire blown back off the rail: soft lights that rise, shrink and stream toward the player.
      for (let i = 0; i < 240; i++) {
        const run = t * (1.5 + 1.1 * hash(i, 11)) + hash(i, 12);
        const life = run - Math.floor(run); // 0 at the rail, 1 gone
        const seed = i + 131 * (Math.floor(run) % 97);
        const u = hash(seed, s + 13);
        const from = 0.5 + u * u * FAR * 0.7; // more of them near the player, where it's big
        const d = from - life * 1.1;
        const gust = 0.45 + 0.9 * noise(from * 0.9 + t * 3, s * 5);
        const h = life * 0.42 * gust * (0.45 + 0.55 * power);
        const [x, y] = proj(s * (EDGE + 0.02 + h * 1.1), d, h);
        const r = (40 / (d + 2.2)) * (1 - life * 0.75) * (0.6 + 0.6 * hash(seed, 14));
        light(x, y, r, r * 2.4, s * 0.75, life < 0.22 ? "96,176,255" : DEEP, 0.62 * k * (1 - life) * Math.min(1, 0.3 + life * 6));
      }

      // A forked bolt on the beat, one rail and then the other: it holds its shape and burns out.
      const beats = cyc / 0.5;
      const mine = Math.floor(beats) % 2 === (s < 0 ? 0 : 1) ? Math.floor(beats) : Math.floor(beats) - 1;
      const a = mine < 0 ? 0 : surge.strike((beats - mine) * 0.5) * k * (0.45 + 0.55 * power);
      if (a > 0.02) {
        const seed = (mine + 1) * 1.7 + Math.floor(t / CYCLE) * 13;
        const start = 0.8 + hash(seed, 1);
        const len = 6 + 4 * hash(seed, 2);
        const height = (d: number) => {
          const env = Math.max(0, Math.sin((Math.PI * (d - start)) / len));
          const j = jag(d * 0.8, seed) * 0.26 + jag(d * 2.1, seed + 1) * 0.13 + jag(d * 5.7, seed + 2) * 0.06;
          return Math.max(0, 0.5 * Math.sqrt(env) + j * Math.min(1, env * 2.5)) * 0.55;
        };
        const at = (d: number, h: number) => [...proj(s * (EDGE + h * 1.2), d, h)] as [number, number];
        const main: [number, number][] = [];
        for (let u = 0; u <= 1.0001; u += 1 / 60) main.push(at(start + u * len, height(start + u * len)));
        bolt(main, a, 1.3);
        for (let b = 0; b < 3; b++) {
          const from = start + len * (0.15 + 0.25 * b);
          const run = 0.8 + hash(seed, 5 + b);
          const fork: [number, number][] = [];
          for (let u = 0; u <= 1.0001; u += 1 / 10) {
            const d = from + u * run;
            fork.push(at(d, height(from) + (0.3 * u + jag(d * 4, seed + b + 9) * 0.08 * Math.min(1, u * 4)) * 0.55));
          }
          bolt(fork, a * 0.6, 0.6);
        }
      }
    }
  }

  // The activation front: a wall of charge racing up the highway, and the strike line's flash.
  const [front, wk] = surge.wave(age);
  if (front >= 0) {
    const dist = front * (34 / surge.WAVE_SPEED); // this camera's highway is shorter

    const pts: [number, number][] = [];
    for (let x = -EDGE; x <= EDGE + 0.001; x += 0.1) {
      pts.push([...proj(x, dist + (noise(x * 5 + 20, Math.floor(t * 24)) - 0.5) * 0.5)] as [number, number]);
    }
    const [, ty] = proj(0, dist);
    const trail = ctx.createLinearGradient(0, ty, 0, STRIKE_Y);
    trail.addColorStop(0, `rgba(${GLOW},${0.5 * wk})`);
    trail.addColorStop(1, `rgba(${GLOW},0)`);
    ctx.fillStyle = trail;
    const [alx, aly] = proj(-HALF, dist);
    const [arx] = proj(HALF, dist);
    const [slx] = proj(-HALF, 0);
    const [srx] = proj(HALF, 0);
    ctx.beginPath();
    ctx.moveTo(alx, aly);
    ctx.lineTo(arx, aly);
    ctx.lineTo(srx, STRIKE_Y);
    ctx.lineTo(slx, STRIKE_Y);
    ctx.fill();
    bolt(pts, 1.6 * wk, 2);
  }

  // Notes: Surge pearls with a hint of their lane's color while it's on.
  ctx.globalCompositeOperation = "source-over";
  const nt = t % LOOP;
  const gems = notes
    .flatMap((n) => [n, { ...n, at: n.at + LOOP }])
    .map((n) => ({ ...n, z: (n.at - nt) * SPEED }))
    .filter((n) => n.z > -0.3 && n.z < FAR * 0.8)
    .sort((a, b) => b.z - a.z);
  for (const n of gems) {
    const x = -HALF + 0.28 + n.lane * 0.56;
    const [gx, gy] = proj(x, n.z);
    const r = (0.25 * F * XK) / (n.z + 2.2);
    const fade = Math.min(1, (FAR * 0.8 - n.z) / 5);
    ctx.globalAlpha = fade;
    if (k > 0.2) {
      ctx.globalCompositeOperation = "lighter";
      ctx.fillStyle = `rgba(${GLOW},0.35)`;
      ctx.beginPath();
      ctx.ellipse(gx, gy, r * 1.45, r * 0.62, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.globalCompositeOperation = "source-over";
    }
    ctx.fillStyle = "#050409";
    ctx.beginPath();
    ctx.ellipse(gx, gy + r * 0.14, r * 1.08, r * 0.5, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = k > 0.2 ? mix(fretColors[n.lane], "#dff4ff", 0.7) : fretColors[n.lane];
    ctx.beginPath();
    ctx.ellipse(gx, gy, r, r * 0.45, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = k > 0.2 ? fretColors[n.lane] : "#f2f2f6";
    ctx.beginPath();
    ctx.ellipse(gx, gy - r * 0.12, r * 0.48, r * 0.2, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.globalAlpha = 1;
    const id = `${n.lane}:${n.at}:${Math.floor(t / LOOP)}`;
    if (n.z < 0.12 && dt > 0 && !hits.has(id)) {
      if (hits.size > 40) hits.clear();
      hits.add(id);
      burst(sparks, gx, STRIKE_Y, k > 0.2 ? GLOW : hexRgb(fretColors[n.lane]), 7);
    }
  }

  // The strike line and the frets.
  ctx.globalCompositeOperation = "lighter";
  const flash = surge.flash(age);
  ctx.strokeStyle = `rgba(255,255,255,${0.55 + flash * 0.45})`;
  ctx.lineWidth = 2 + flash * 4;
  ctx.beginPath();
  ctx.moveTo(proj(-HALF, 0)[0], STRIKE_Y);
  ctx.lineTo(proj(HALF, 0)[0], STRIKE_Y);
  ctx.stroke();
  ctx.globalCompositeOperation = "source-over";
  fretColors.forEach((c, i) => {
    const [fx] = proj(-HALF + 0.28 + i * 0.56, 0);
    const r = (0.27 * F * XK) / 2.2;
    ctx.strokeStyle = c;
    ctx.lineWidth = 4.5;
    ctx.fillStyle = "rgba(10,9,16,0.75)";
    ctx.beginPath();
    ctx.ellipse(fx, STRIKE_Y, r, r * 0.42, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
  });
  const cycle = Math.floor(t / CYCLE);
  if (cycle !== state.cycle && dt > 0) {
    state.cycle = cycle;
    for (let i = 0; i < 5; i++) burst(sparks, proj(-HALF + 0.28 + i * 0.56, 0)[0], STRIKE_Y, GLOW, 12);
  }

  // Sparks.
  ctx.globalCompositeOperation = "lighter";
  for (let i = sparks.length - 1; i >= 0; i--) {
    const s = sparks[i];
    s.life -= dt;
    if (s.life <= 0) {
      sparks.splice(i, 1);
      continue;
    }
    s.vy += 260 * dt;
    s.x += s.vx * dt;
    s.y += s.vy * dt;
    ctx.fillStyle = `rgba(${s.rgb},${Math.min(1, s.life * 2.5)})`;
    ctx.beginPath();
    ctx.arc(s.x, s.y, 1.6, 0, Math.PI * 2);
    ctx.fill();
  }
  ctx.globalCompositeOperation = "source-over";
  return meter;
}

function burst(sparks: Spark[], x: number, y: number, rgb: string, n: number) {
  for (let i = 0; i < n && sparks.length < 160; i++) {
    const a = Math.random() * Math.PI;
    const s = 50 + Math.random() * 90;
    sparks.push({ x, y, vx: Math.cos(a) * s * 0.7, vy: -Math.sin(a) * s - 40, life: 0.45 + Math.random() * 0.4, rgb });
  }
}

function hexRgb(hex: string) {
  const n = parseInt(hex.slice(1), 16);
  return `${(n >> 16) & 255},${(n >> 8) & 255},${n & 255}`;
}

function mix(a: string, b: string, t: number) {
  const [ar, ag, ab] = hexRgb(a).split(",").map(Number);
  const [br, bg, bb] = hexRgb(b).split(",").map(Number);
  return `rgb(${Math.round(ar + (br - ar) * t)},${Math.round(ag + (bg - ag) * t)},${Math.round(ab + (bb - ab) * t)})`;
}

/** Surge from behind the strike line: the highway under power, its meter draining, then going on again. */
export default function SurgeVisual() {
  const canvas = useRef<HTMLCanvasElement>(null);
  const meterRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const el = canvas.current;
    const ctx = el?.getContext("2d");
    if (!el || !ctx) return;
    const state: State = { sparks: [], hits: new Set(), cycle: -1 };
    const size = () => {
      const dpr = Math.min(2, window.devicePixelRatio || 1);
      el.width = Math.round(el.clientWidth * dpr);
      el.height = Math.round(el.clientHeight * dpr);
      ctx.setTransform(el.width / W, 0, 0, el.height / H, 0, 0);
    };
    const setMeter = (m: number) => meterRef.current?.style.setProperty("--meter", String(m));
    size();

    const still = window.matchMedia("(prefers-reduced-motion: reduce)");
    if (still.matches) {
      setMeter(draw(ctx, 2.2, state, 0));
      const onResize = () => {
        size();
        draw(ctx, 2.2, state, 0);
      };
      window.addEventListener("resize", onResize);
      return () => window.removeEventListener("resize", onResize);
    }

    let raf = 0;
    let visible = false;
    let last = 0;
    let t = 0.4; // start just after it goes on, the front already running
    const frame = (now: number) => {
      const dt = last ? Math.min(0.05, (now - last) / 1000) : 0;
      last = now;
      t += dt;
      setMeter(draw(ctx, t, state, dt));
      raf = visible ? requestAnimationFrame(frame) : 0;
    };
    const io = new IntersectionObserver(([e]) => {
      visible = e.isIntersecting && !document.hidden;
      if (visible && !raf) {
        last = 0;
        raf = requestAnimationFrame(frame);
      }
    });
    io.observe(el);
    const onResize = () => size();
    window.addEventListener("resize", onResize);
    setMeter(draw(ctx, t, state, 0));
    return () => {
      cancelAnimationFrame(raf);
      io.disconnect();
      window.removeEventListener("resize", onResize);
    };
  }, []);

  return (
    <div
      aria-hidden="true"
      className="relative aspect-[4/3] overflow-hidden cut-xl border border-white/10 bg-[radial-gradient(90%_70%_at_50%_100%,#0d2350,#07060d_70%)] select-none"
    >
      <canvas ref={canvas} className="absolute inset-0 size-full" />
      <div className="absolute inset-x-5 top-5 flex items-start justify-between gap-4 sm:inset-x-7 sm:top-6">
        <div className="w-1/2 max-w-48">
          <p className="text-[10px] font-bold uppercase tracking-[0.24em] text-lane-blue">Surge</p>
          <div ref={meterRef} className="mt-2 flex h-2 gap-1 [--meter:0.9]">
            {Array.from({ length: 8 }, (_, i) => (
              <span
                key={i}
                className="h-2 flex-1 cut-xs bg-white/12"
                style={{
                  background: `linear-gradient(to right, #bfe9ff calc(clamp(0, (var(--meter) * 8 - ${i}), 1) * 100%), rgb(255 255 255 / 0.12) 0)`,
                }}
              />
            ))}
          </div>
          <p className="mt-2 whitespace-nowrap font-mono text-[10px] uppercase tracking-widest text-white/60">Tilt up · Select · Shift</p>
        </div>
        <p className="font-display text-4xl leading-none text-white sm:text-5xl">
          8<span className="text-lane-blue">×</span>
        </p>
      </div>
    </div>
  );
}
