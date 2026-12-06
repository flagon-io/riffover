"use client";

import { useEffect, useRef } from "react";
import { fretColors } from "@/components/sections/GameScreen";

/*
 * Surge on the Features page: the game's electric highway (game/src/Stage/StageScene.Surge.cs) drawn on a small 2D
 * canvas, so it costs a few hundred path strokes a frame and nothing to download. It loops: Surge goes on (a jagged
 * charge front races up the highway, the strike line flashes, sparks fly off the frets), runs with lightning
 * crawling along both edges, arcs jumping between the lanes and an energy grid moving under the board, falters as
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

/** As the game: full until half the meter, easing to 55% as it empties, and faltering in the last 15%. */
function strength(meter: number, t: number) {
  const s = Math.min(1, Math.max(0, meter / 0.3));
  let k = 0.55 + 0.45 * s * s * (3 - 2 * s);
  if (meter < 0.15 && meter > 0) {
    const slot = Math.floor(t * 2.5);
    const phase = t * 2.5 - slot;
    const near = 1 - meter / 0.15;
    if (hash(slot, 9) < 0.35 + 0.6 * near && phase < 1 / 3) {
      k *= 1 - 0.55 * near * Math.sin(Math.PI * phase * 3) ** 2;
    }
  }
  return k;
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
  const k = (on ? Math.min(1, cyc * 6) * strength(meter, t) : 0.55 * fadeOut);
  const age = cyc;
  const shape = Math.floor(t * 14);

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

  ctx.globalCompositeOperation = "lighter";
  const scroll = (t * SPEED) % 1.4;
  if (k > 0) {
    // The energy grid under the board: drawn from a camera a little higher (so it sits deeper), moving with the notes.
    const deep = (x: number, z: number) => {
      const d = z + 2.2;
      return [W / 2 + (x * F * XK) / d, HORIZON + (1.32 * F) / d] as const;
    };
    ctx.lineWidth = 1;
    for (let i = -5; i <= 5; i++) {
      const x = i * 0.56 + 0.28;
      const [ax, ay] = deep(x, -0.9);
      const [bx, by] = deep(x, FAR);
      ctx.strokeStyle = `rgba(${DEEP},${0.32 * k})`;
      ctx.beginPath();
      ctx.moveTo(ax, ay);
      ctx.lineTo(bx, by);
      ctx.stroke();
    }
    for (let z = -scroll - 0.4; z < FAR; z += 1.4) {
      const fade = 1 - z / FAR;
      const [ax, ay] = deep(-3, z);
      const [bx] = deep(3, z);
      ctx.strokeStyle = `rgba(${DEEP},${0.32 * k * fade})`;
      ctx.beginPath();
      ctx.moveTo(ax, ay);
      ctx.lineTo(bx, ay);
      ctx.stroke();
      for (let i = -5; i <= 5; i += 2) {
        const [nx, ny] = deep(i * 0.56 + 0.28, z);
        ctx.fillStyle = `rgba(${GLOW},${0.5 * k * fade * (0.4 + 0.6 * hash(i, Math.floor(z + t * SPEED)))})`;
        ctx.fillRect(nx - 1, ny - 0.6, 2, 1.2);
      }
    }
  }

  // Beat lines and lane dividers on the surface.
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

    // Arcs between nodes along the lane dividers, creeping toward the player, each fading in and out on its own.
    const creep = t * 3;
    for (let i = 1; i <= 4; i++) {
      const x0 = -HALF + i * 0.56;
      for (let seg = Math.floor(creep / 2.4) - 1; seg * 2.4 - creep < FAR * 0.85; seg++) {
        const id = i * 17 + seg * 3.1;
        const phase = t * 1.1 + hash(id, 1) * 7;
        const life = phase - Math.floor(phase);
        const alive = hash(id, Math.floor(phase)) < 0.42 * (0.3 + 0.7 * Math.min(1, meter / 0.4 || 0)) ? Math.sin(Math.PI * life) : 0;
        if (alive <= 0 || !on) continue;
        const sd = id + shape * 7.3;
        const pts: [number, number][] = [];
        for (let u = 0; u <= 1.0001; u += 1 / 16) {
          const zc = seg * 2.4 + u * 2.4;
          const z = zc - creep;
          if (z < -0.5) continue; // behind the near end
          const off = (jag(zc * 2.6, sd) * 0.09 + jag(zc * 8, sd + 5) * 0.035) * Math.sin(Math.PI * u);
          pts.push([...proj(x0 + off, z)] as [number, number]);
        }
        bolt(pts, alive * k * (1 - Math.max(0, seg * 2.4 - creep) / FAR), 0.7);
      }
    }
  }
  ctx.restore();

  ctx.globalCompositeOperation = "lighter";
  if (k > 0 && on) {
    // Lightning crawling along both edges toward the strike line, on curtains leaning out over the crowd.
    for (const s of [-1, 1]) {
      for (let i = 0; i < 3; i++) {
        const seed = i * 7.31 + s * 3.7;
        const run = 4 + 3 * hash(seed, 4);
        const c = t * (0.22 + 0.12 * hash(seed, 5)) + hash(seed, 6);
        const head = (1 - (c - Math.floor(c))) * (FAR * 0.8 + run) - run * 0.5;
        const sd = seed + Math.floor(t * 12) * 5.1;
        const main: [number, number][] = [];
        const branch: [number, number][] = [];
        for (let u = 0; u <= 1.0001; u += 1 / 28) {
          const d = head + u * run;
          if (d < 0.3 || d > FAR * 0.8) continue;
          const taper = Math.sin(Math.PI * u);
          const h = (0.12 + 0.2 * (0.5 + 0.5 * jag(d * 1.4, sd)) + jag(d * 5.5, sd + 1) * 0.06) * taper * 0.4; // the game's heights, for a camera 2.5 up
          main.push([...proj(s * (EDGE + h * 1.4), d, h)] as [number, number]);
          const fork = Math.max(0, Math.min(1, (jag(d * 0.9, sd + 3) - 0.35) / 0.4));
          if (fork > 0) {
            const hb = h + fork * (0.16 + 0.12 * jag(d * 3, sd + 4)) * taper * 0.4;
            branch.push([...proj(s * (EDGE + hb * 1.4), d, hb)] as [number, number]);
          } else if (branch.length) {
            bolt(branch.splice(0), 0.6 * k, 0.7);
          }
        }
        bolt(main, k, 1.2);
        bolt(branch, 0.6 * k, 0.7);
      }
    }
  }

  // The activation front: a jagged wall of charge racing up the highway, and the strike line's flash.
  if (age < 0.7) {
    const dist = age * 34;
    const wk = 1 - Math.max(0, Math.min(1, (age - 0.15) / 0.55));
    const pts: [number, number][] = [];
    for (let x = -EDGE; x <= EDGE + 0.001; x += 0.1) {
      pts.push([...proj(x, dist + jag(x * 6, Math.floor(t * 24)) * 0.18)] as [number, number]);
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
  const flash = Math.exp(-age * 9);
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

/** Surge from behind the strike line: the electric highway, its meter draining, then going on again. */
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
