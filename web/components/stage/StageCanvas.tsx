"use client";

import { Canvas, useFrame } from "@react-three/fiber";
import * as Sentry from "@sentry/nextjs";
import { Bloom, EffectComposer, Noise, SMAA, ToneMapping, Vignette } from "@react-three/postprocessing";
import { BlendFunction, ToneMappingMode } from "postprocessing";
import { Component, type ReactNode, useCallback, useEffect, useRef, useState } from "react";
import Scene, { type Variant } from "./Scene";
import { useMediaQuery } from "./useMediaQuery";
import { Song } from "./song";

export type StageCanvasProps = {
  variant: Variant;
  /** Receives the song so an HTML overlay (the HUD) can read score and streak. */
  onSong?: (song: Song) => void;
  onReady?: () => void;
  /** The canvas went away (scrolled far off on a phone, or its WebGL context was lost): fade back to the poster. */
  onGone?: () => void;
};

// Development only: ?at=seconds starts the demo song there (Surge goes on at about 16.2 s), to compare with the game.
const devAtParam = process.env.NODE_ENV !== "production" && typeof window !== "undefined" ? new URLSearchParams(window.location.search).get("at") : null;
const devAt = devAtParam ? Number(devAtParam) : undefined;
// Development only: ?phone=1 runs the stage as it runs on a phone (lighter, and one live stage at a time).
const devPhone = process.env.NODE_ENV !== "production" && typeof window !== "undefined" && new URLSearchParams(window.location.search).has("phone");

/**
 * Whether this browser can make a WebGL context at all (some phones and locked-down browsers can't). Asked once,
 * and the test context is handed straight back so it doesn't count against the phone's few live contexts.
 */
let webgl: boolean | undefined;
function canWebGL() {
  if (webgl !== undefined) return webgl;
  try {
    const gl = document.createElement("canvas").getContext("webgl2") ?? document.createElement("canvas").getContext("webgl");
    gl?.getExtension("WEBGL_lose_context")?.loseContext();
    webgl = !!gl;
  } catch {
    webgl = false;
  }
  return webgl;
}

/**
 * The canvas failing to start (no WebGL context, say, when a phone has run out) stays on the poster instead of
 * reaching the page's error boundary, which swapped the whole homepage for the error page.
 */
class StageBoundary extends Component<{ onFail: () => void; children: ReactNode }, { failed: boolean }> {
  state = { failed: false };
  static getDerivedStateFromError() {
    return { failed: true };
  }
  componentDidCatch(error: Error) {
    this.props.onFail();
    // The browser saying no to WebGL is expected on some devices; anything else is a real bug.
    if (!/WebGL/i.test(error.message)) Sentry.captureException(error);
  }
  render() {
    return this.state.failed ? null : this.props.children;
  }
}

/**
 * A moment in the loop with plenty happening: the still frame for reduced motion, the picture that shows while the stage
 * loads (scripts/stage-posters.mjs), and where the live song starts, so the stage picks up from that picture.
 */
const STILL_AT = 9.35;

export default function StageCanvas({ variant, onSong, onReady, onGone }: StageCanvasProps) {
  const wrap = useRef<HTMLDivElement>(null);
  const [song] = useState(() => new Song(devAt ?? STILL_AT));
  const [visible, setVisible] = useState(false);
  // three.js builds the scene and compiles its shaders on mount, which holds the main thread for a
  // while on a phone. Mount only once the stage is near the viewport, and then when the browser is
  // idle, so it doesn't land on top of the hero's intro or a scroll.
  const [mounted, setMounted] = useState(false);
  const [slow, setSlow] = useState(false);
  // The browser took the WebGL context back (phones do under memory pressure): stay on the poster rather than
  // blinking between a blank canvas and a restored one.
  const [lost, setLost] = useState(false);
  // Set while we drop the canvas ourselves, whose context loss is expected, not a failure.
  const leaving = useRef(false);
  const onSlow = useCallback(() => setSlow(true), []);
  const reduced = useMediaQuery("(prefers-reduced-motion: reduce)");
  const small = useMediaQuery("(max-width: 768px), (pointer: coarse)") || devPhone;
  // The in-card game view is small: a lighter crowd and resolution keep it cheap next to the hero.
  const lite = small || variant === "game";

  useEffect(() => {
    onSong?.(song);
  }, [onSong, song]);

  useEffect(() => {
    if (reduced) song.seek(STILL_AT);
  }, [reduced, song]);

  useEffect(() => {
    const el = wrap.current;
    if (!el) return;
    const drop = () => {
      leaving.current = true;
      setMounted(false);
      onGone?.();
    };
    const io = new IntersectionObserver(([e]) => setVisible(e.isIntersecting), { rootMargin: "100px" });
    io.observe(el);
    let idle = 0;
    // Phones keep one stage alive at a time: each WebGL context holds a crowd, bloom targets and compiled shaders,
    // and with all three of the homepage's stages kept, phones reclaimed contexts and the stages blinked out and
    // back. So on a phone a stage scrolled well away is dropped (its context freed) and built again on the way back.
    const near = new IntersectionObserver(
      ([e]) => {
        if (!e.isIntersecting) {
          if (small) {
            if (typeof cancelIdleCallback === "function") cancelIdleCallback(idle);
            else window.clearTimeout(idle);
            drop();
          }
          return;
        }
        if (!small) near.disconnect();
        const mount = () => {
          leaving.current = false;
          setMounted(true);
        };
        idle = typeof requestIdleCallback === "function" ? requestIdleCallback(mount, { timeout: 1200 }) : window.setTimeout(mount, 200);
      },
      { rootMargin: small ? "50% 0px" : "75% 0px" },
    );
    near.observe(el);
    const onVis = () => {
      const r = el.getBoundingClientRect();
      setVisible(!document.hidden && r.bottom > 0 && r.top < window.innerHeight);
    };
    document.addEventListener("visibilitychange", onVis);
    return () => {
      io.disconnect();
      near.disconnect();
      if (typeof cancelIdleCallback === "function") cancelIdleCallback(idle);
      else window.clearTimeout(idle);
      document.removeEventListener("visibilitychange", onVis);
      // Next keeps a page you navigate away from alive but hidden (display: none), and runs this cleanup.
      // Drop the canvas there: shown again, a kept canvas came back at a stale size (a small picture in
      // the top-left corner). The effect runs again when the page is shown, and mounts a fresh one.
      leaving.current = true;
      setMounted(false);
      setVisible(false);
    };
  }, [small, onGone]);

  return (
    <div ref={wrap} className="absolute inset-0" aria-hidden="true">
      {mounted && !lost && canWebGL() && (
      <StageBoundary
        onFail={() => {
          setLost(true);
          onGone?.();
        }}
      >
      <Canvas
        onCreated={({ gl }) => {
          gl.domElement.addEventListener("webglcontextlost", () => {
            if (leaving.current) return;
            setLost(true);
            onGone?.();
            Sentry.captureMessage("Stage WebGL context lost", { level: "warning", tags: { stage: variant, phone: small ? "yes" : "no" } });
          });
        }}
        frameloop={reduced ? "demand" : visible ? "always" : "never"}
        dpr={lite ? (slow ? 1 : [1, 1.25]) : [1, 1.75]}
        gl={{ antialias: false, powerPreference: "high-performance", alpha: false, stencil: false }}
        camera={{ position: [0, 4.3, 8.2], fov: 48, near: 0.1, far: 80 }}
      >
        <Scene song={song} variant={variant} lite={lite} phone={small} still={reduced} />
        {/* Fade in once frames are actually coming (shaders compiled), not when the context is created. */}
        <ReadyAfter frames={reduced ? 1 : 3} onReady={onReady} />
        {lite && !slow && <FrameRateWatch onSlow={onSlow} />}
        {/* No MSAA: mipmap bloom on a multisampled half-float target renders black on some GPUs. SMAA instead. */}
        <EffectComposer multisampling={0}>
          <Bloom mipmapBlur intensity={0.75} luminanceThreshold={1.0} luminanceSmoothing={0.2} radius={0.65} />
          <Vignette offset={0.22} darkness={0.85} />
          <Noise opacity={0.05} blendFunction={BlendFunction.OVERLAY} />
          <ToneMapping mode={ToneMappingMode.ACES_FILMIC} />
          <SMAA />
        </EffectComposer>
      </Canvas>
      </StageBoundary>
      )}
    </div>
  );
}

/**
 * Fires onReady after `frames` frames drawn at the canvas's real size. Right after mounting, the canvas
 * draws at the browser's default 300x150 until it has measured its box; counting those frames faded in
 * a small picture stuck in the top-left corner.
 */
function ReadyAfter({ frames, onReady }: { frames: number; onReady?: () => void }) {
  const n = useRef(0);
  useFrame(({ gl, size }) => {
    if (n.current >= frames) return;
    const box = gl.domElement.parentElement;
    const sized = !!box && size.width > 0 && Math.abs(size.width - box.clientWidth) <= 1 && Math.abs(size.height - box.clientHeight) <= 1;
    if (!sized) {
      n.current = 0;
      return;
    }
    if (++n.current === frames) onReady?.();
  });
  return null;
}

/** Phones: if the stage can't hold ~40fps at its pixel ratio, StageCanvas drops it to 1x. */
function FrameRateWatch({ onSlow }: { onSlow: () => void }) {
  const t = useRef({ frames: 0, sum: 0, done: false });
  useFrame((_, dt) => {
    const s = t.current;
    if (s.done || dt > 0.25) return; // skip the first frame after a pause
    if (++s.frames <= 30) return; // let shader compilation and warm-up pass
    s.sum += dt;
    if (s.frames < 150) return;
    s.done = true;
    if (s.sum / (s.frames - 30) > 1 / 40) onSlow();
  });
  return null;
}
