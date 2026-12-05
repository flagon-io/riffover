"use client";

import { useFrame } from "@react-three/fiber";
import { useEffect, useMemo, useRef, useState } from "react";
import * as THREE from "three";
import { laneColors } from "@/lib/site";
import { BEAT, LOOP, chart } from "./chart";
import {
  FOG_COLOR,
  FOG_DENSITY,
  boardFragment,
  boardVertex,
  coneFragment,
  coneVertex,
  flameFragment,
  flameVertex,
  ledFragment,
  ledVertex,
  pointsFragment,
  pointsVertex,
  railCapFragment,
  railFragment,
  railVertex,
} from "./shaders";
import { BAND_COLORS, BAND_SCALE, type Mesh, PALETTE, Role, bandMembers, buildFigure, buildMember, buildProps, layout, pack, packMember, scaleOf } from "./crowd";
import {
  bandFragment,
  bandOutlineVertex,
  bandVertex,
  crowdFragment,
  crowdOutlineVertex,
  crowdVertex,
  outlineFragment,
} from "./crowd-shaders";
import { type Song, demoMeters } from "./song";

/* World layout. The highway is a raised runway that leaves the stage and runs out over the crowd. */
const LANE_W = 0.56;
const BOARD_W = LANE_W * 5 + 0.5;
const DECK_Y = 0.9;
const STRIKE_Z = 3.0;
const NEAR_Z = 14;
const FAR_Z = -24;
const SPEED = 10;
const STAGE_FRONT_Z = -15;

const laneX = (l: number) => (l - 2) * LANE_W;

/* Scratch objects reused inside frame callbacks (never held across frames). */
const _o = new THREE.Object3D();
const _col = new THREE.Color();
const _look = new THREE.Vector3();
const WARM = new THREE.Color(3.2, 2.1, 1.1);
const CAP = new THREE.Color(0.92, 0.92, 0.95);
const SKIRT = new THREE.Color(0.012, 0.01, 0.016);
const DARK = new THREE.Color("#0b0a10");
const OPEN = new THREE.Color("#8b5cf6");

/**
 * Lit plastic for gems and frets (frets matte: gloss 0, so the middle one doesn't mirror the key
 * light into the camera): clearcoat highlights and shaded sides give them form,
 * with a little self-illumination and a fresnel rim instead of flat unlit glow. With instance
 * colors, emission follows each instance's color. Matches the game's gem.gdshader.
 */
function plastic({ emissive = 0.3, rim = 0.55, roughness = 0.22, gloss = 1 } = {}) {
  const m = new THREE.MeshPhysicalMaterial({
    color: new THREE.Color(0.75, 0.75, 0.75),
    roughness,
    metalness: 0,
    clearcoat: gloss,
    clearcoatRoughness: 0.16,
    emissive: new THREE.Color(emissive, emissive, emissive),
  });
  m.userData.rim = { value: rim };
  m.onBeforeCompile = (s) => {
    s.uniforms.uRim = m.userData.rim;
    s.fragmentShader = s.fragmentShader
      .replace("void main() {", "uniform float uRim;\nvoid main() {")
      .replace(
        "#include <emissivemap_fragment>",
        `#include <emissivemap_fragment>
        vec3 tint = vec3(1.0);
        #if defined( USE_COLOR ) || defined( USE_INSTANCING_COLOR )
          tint = vColor.rgb;
        #endif
        totalEmissiveRadiance *= tint;
        float fres = pow(clamp(1.0 - dot(normal, normalize(vViewPosition)), 0.0, 1.0), 3.0);
        totalEmissiveRadiance += min(tint * diffuse, vec3(1.0)) * uRim * fres;`,
      );
  };
  return m;
}

/** Seeded PRNG so every render and every visit lays the scene out the same way. */
function seeded(seed: number) {
  return () => ((seed = (seed * 16807) % 2147483647) - 1) / 2147483646;
}

/** Shader uniforms are mutated through the mesh that owns the material, so React state stays untouched. */
function uniformsOf(mesh: THREE.Mesh | THREE.Points | null | undefined) {
  return (mesh?.material as THREE.ShaderMaterial | undefined)?.uniforms;
}
const LANE_COLORS = laneColors.map((c) => new THREE.Color(c));

const fogUniforms = () => ({
  uFogColor: { value: new THREE.Color(FOG_COLOR) },
  uFogDensity: { value: FOG_DENSITY },
});

/** hero: the landing shot. game: the in-song camera the game uses (the How it works card). */
export type Variant = "hero" | "game";

export default function Scene({ song, variant, lite }: { song: Song; variant: Variant; lite: boolean }) {
  useFrame((_, dt) => song.advance(dt));

  return (
    <>
      <color attach="background" args={["#06040a"]} />
      <fogExp2 attach="fog" args={[FOG_COLOR, FOG_DENSITY]} />
      <CameraRig variant={variant} />

      <ambientLight intensity={0.25} color="#8a6cff" />
      <pointLight position={[-6, 7, -12]} intensity={120} distance={30} color="#ff2e88" />
      <pointLight position={[6, 7, -12]} intensity={120} distance={30} color="#ffb22e" />
      <pointLight position={[0, 4, 2]} intensity={25} distance={14} color="#b9a8ff" />
      {/* Key light from above and behind the camera: top highlights and shaded sides on gems and frets. */}
      <directionalLight position={[2, 9, 10]} intensity={1.6} color="#fff1e0" />
      <directionalLight position={[0, 3, -10]} intensity={0.5} color="#8a6cff" />

      <Venue />
      <LedWall song={song} />
      <Truss song={song} />
      <Spotlights song={song} />
      <Runway song={song} />
      <Rails song={song} />
      <Frets song={song} />
      <Gems song={song} />
      <Flames song={song} />
      <Sparks song={song} />
      <Crowd song={song} lite={lite} />
      <Band song={song} lite={lite} />
      <Dust count={lite ? 250 : 600} />
    </>
  );
}

/* ---------- Camera ---------- */

function CameraRig({ variant }: { variant: Variant }) {
  const pointer = useRef({ x: 0, y: 0 });

  useEffect(() => {
    const onMove = (e: PointerEvent) => {
      pointer.current.x = (e.clientX / window.innerWidth) * 2 - 1;
      pointer.current.y = (e.clientY / window.innerHeight) * 2 - 1;
    };
    window.addEventListener("pointermove", onMove, { passive: true });
    return () => window.removeEventListener("pointermove", onMove);
  }, []);

  useFrame((state) => {
    const cam = state.camera as THREE.PerspectiveCamera;
    const portrait = state.size.width / state.size.height < 1;
    const t = state.clock.elapsedTime;
    const p = pointer.current;

    if (variant === "hero") {
      cam.fov = portrait ? 68 : 48;
      const base = portrait ? [0, 4.9, 10.8] : [0, 4.6, 10.5];
      cam.position.x += (base[0] + Math.sin(t * 0.17) * 0.35 + p.x * 0.6 - cam.position.x) * 0.04;
      cam.position.y += (base[1] + Math.sin(t * 0.23) * 0.12 - p.y * 0.25 - cam.position.y) * 0.04;
      cam.position.z = base[2];
      _look.set(p.x * 0.4, portrait ? -3.4 : -1.5, -14);
    } else if (variant === "game") {
      // The game's in-song camera (StageScene.UpdateCamera, play framing), so this view matches it.
      cam.fov = 40;
      cam.position.x += (Math.sin(t * 0.17) * 0.12 - cam.position.x) * 0.04;
      cam.position.y += (3.4 + Math.sin(t * 0.23) * 0.05 - cam.position.y) * 0.04;
      cam.position.z = 9.5;
      _look.set(0, 0.2, -6);
    }
    cam.lookAt(_look);
    cam.updateProjectionMatrix();
  });

  return null;
}

/* ---------- Floor, stage platform, runway body ---------- */

function Venue() {
  return (
    <group>
      <mesh rotation-x={-Math.PI / 2} position={[0, 0, -10]}>
        <planeGeometry args={[80, 60]} />
        <meshStandardMaterial color="#0a0810" roughness={0.55} metalness={0.3} />
      </mesh>
      {/* Stage platform */}
      <mesh position={[0, DECK_Y / 2, STAGE_FRONT_Z - 8]}>
        <boxGeometry args={[26, DECK_Y, 16]} />
        <meshStandardMaterial color="#121018" roughness={0.4} metalness={0.5} />
      </mesh>
      {/* Stage lip light strip */}
      <mesh position={[0, DECK_Y - 0.05, STAGE_FRONT_Z + 0.01]}>
        <boxGeometry args={[26, 0.06, 0.02]} />
        <meshBasicMaterial color={[2.4, 1.2, 2.2]} toneMapped={false} />
      </mesh>
      {/* Runway body under the board */}
      <mesh position={[0, DECK_Y / 2, (NEAR_Z + STAGE_FRONT_Z) / 2]}>
        <boxGeometry args={[BOARD_W + 0.1, DECK_Y, NEAR_Z - STAGE_FRONT_Z]} />
        <meshStandardMaterial color="#0d0b12" roughness={0.35} metalness={0.6} />
      </mesh>
      {/* Underglow along the runway */}
      {[-1, 1].map((s) => (
        <mesh key={s} position={[s * (BOARD_W / 2 + 0.06), 0.06, (NEAR_Z + STAGE_FRONT_Z) / 2]}>
          <boxGeometry args={[0.03, 0.03, NEAR_Z - STAGE_FRONT_Z]} />
          <meshBasicMaterial color={s < 0 ? [2.2, 0.4, 1.2] : [0.4, 1.4, 2.4]} toneMapped={false} />
        </mesh>
      ))}
    </group>
  );
}

/* ---------- LED wall + side screens ---------- */

function LedWall({ song }: { song: Song }) {
  const mats = useMemo(
    () =>
      [0, 1, 2].map(
        (i) =>
          new THREE.ShaderMaterial({
            vertexShader: ledVertex,
            fragmentShader: ledFragment,
            uniforms: {
              uTime: { value: 0 },
              uBeat: { value: 0 },
              uEnergy: { value: 0 },
              uGrid: { value: i === 0 ? new THREE.Vector2(150, 56) : new THREE.Vector2(44, 52) },
              uSeed: { value: i * 13.7 },
            },
            fog: false,
          }),
      ),
    [],
  );

  const meshes = useRef<(THREE.Mesh | null)[]>([]);

  useFrame(() => {
    for (const m of meshes.current) {
      const u = uniformsOf(m);
      if (!u) continue;
      u.uTime.value = song.time;
      u.uBeat.value = song.beatPhase;
      u.uEnergy.value = Math.max(song.energy, song.crowdEnergy * 0.7);
    }
  });

  return (
    <group>
      <mesh ref={(el) => { meshes.current[0] = el; }} position={[0, DECK_Y + 6.2, -29]} material={mats[0]}>
        <planeGeometry args={[30, 11.2]} />
      </mesh>
      <mesh ref={(el) => { meshes.current[1] = el; }} position={[-13.5, DECK_Y + 5, -21]} rotation-y={0.55} material={mats[1]}>
        <planeGeometry args={[7, 8.3]} />
      </mesh>
      <mesh ref={(el) => { meshes.current[2] = el; }} position={[13.5, DECK_Y + 5, -21]} rotation-y={-0.55} material={mats[2]}>
        <planeGeometry args={[7, 8.3]} />
      </mesh>
    </group>
  );
}

/* ---------- Truss towers, top beam and marquee bulbs ---------- */

type Seg = [THREE.Vector3, THREE.Vector3];

function tower(x: number, z: number, h: number, w = 0.6): Seg[] {
  const segs: Seg[] = [];
  const corners = [
    [-w / 2, -w / 2],
    [w / 2, -w / 2],
    [w / 2, w / 2],
    [-w / 2, w / 2],
  ];
  for (const [cx, cz] of corners) {
    segs.push([new THREE.Vector3(x + cx, 0, z + cz), new THREE.Vector3(x + cx, h, z + cz)]);
  }
  const step = 0.7;
  for (let y = 0; y < h - step; y += step) {
    for (let i = 0; i < 4; i++) {
      const [ax, az] = corners[i];
      const [bx, bz] = corners[(i + 1) % 4];
      segs.push([new THREE.Vector3(x + ax, y, z + az), new THREE.Vector3(x + bx, y + step, z + bz)]);
    }
  }
  return segs;
}

function beam(x0: number, x1: number, y: number, z: number, w = 0.6): Seg[] {
  const segs: Seg[] = [];
  const rails = [
    [-w / 2, -w / 2],
    [w / 2, -w / 2],
    [w / 2, w / 2],
    [-w / 2, w / 2],
  ];
  for (const [dy, dz] of rails) {
    segs.push([new THREE.Vector3(x0, y + dy, z + dz), new THREE.Vector3(x1, y + dy, z + dz)]);
  }
  const step = 0.7;
  for (let x = x0; x < x1 - step; x += step) {
    for (let i = 0; i < 4; i++) {
      const [ay, az] = rails[i];
      const [by, bz] = rails[(i + 1) % 4];
      segs.push([new THREE.Vector3(x, y + ay, z + az), new THREE.Vector3(x + step, y + by, z + bz)]);
    }
  }
  return segs;
}

function Truss({ song }: { song: Song }) {
  const TOP = 10.5;
  const { segs, bulbs } = useMemo(() => {
    const segs = [
      ...tower(-10, STAGE_FRONT_Z - 1, TOP),
      ...tower(10, STAGE_FRONT_Z - 1, TOP),
      ...tower(-14.5, -7, 8.5),
      ...tower(14.5, -7, 8.5),
      ...beam(-10, 10, TOP, STAGE_FRONT_Z - 1),
    ];
    const bulbs: THREE.Vector3[] = [];
    // Marquee frames: bulbs up the inner face of each tower and across the top beam.
    for (const [x, z, h] of [
      [-10, STAGE_FRONT_Z - 0.6, TOP],
      [10, STAGE_FRONT_Z - 0.6, TOP],
      [-14.5, -6.6, 8.5],
      [14.5, -6.6, 8.5],
    ] as const) {
      for (let y = 0.6; y < h; y += 0.42) {
        bulbs.push(new THREE.Vector3(x - 0.36, y, z), new THREE.Vector3(x + 0.36, y, z));
      }
    }
    for (let x = -9.4; x <= 9.4; x += 0.42) bulbs.push(new THREE.Vector3(x, TOP - 0.42, STAGE_FRONT_Z - 0.6));
    return { segs, bulbs };
  }, []);

  const trussRef = useRef<THREE.InstancedMesh>(null);
  const bulbRef = useRef<THREE.InstancedMesh>(null);

  useEffect(() => {
    const m = trussRef.current;
    if (!m) return;
    const o = _o;
    const up = new THREE.Vector3(0, 1, 0);
    segs.forEach(([a, b], i) => {
      const dir = b.clone().sub(a);
      o.position.copy(a).addScaledVector(dir, 0.5);
      o.quaternion.setFromUnitVectors(up, dir.clone().normalize());
      o.scale.set(1, dir.length(), 1);
      o.updateMatrix();
      m.setMatrixAt(i, o.matrix);
    });
    m.instanceMatrix.needsUpdate = true;

    const bm = bulbRef.current;
    if (!bm) return;
    bulbs.forEach((p, i) => {
      o.position.copy(p);
      o.quaternion.identity();
      o.scale.setScalar(1);
      o.updateMatrix();
      bm.setMatrixAt(i, o.matrix);
      bm.setColorAt(i, new THREE.Color(0, 0, 0));
    });
    bm.instanceMatrix.needsUpdate = true;
  }, [segs, bulbs]);

  useFrame(() => {
    const bm = bulbRef.current;
    if (!bm) return;
    // Chase pattern that speeds up with crowd energy, plus a full flash on the downbeat of each bar.
    const t = song.time;
    const bar = 1 - ((t / BEAT) % 4) / 0.5;
    for (let i = 0; i < bulbs.length; i++) {
      const chase = 0.25 + 0.75 * Math.pow(0.5 + 0.5 * Math.sin(i * 0.9 - t * 9), 6);
      const k = Math.max(chase, bar > 0 ? bar : 0) * (0.65 + song.energy * 0.5);
      bm.setColorAt(i, _col.copy(WARM).multiplyScalar(k));
    }
    if (bm.instanceColor) bm.instanceColor.needsUpdate = true;
  });

  return (
    <group>
      <instancedMesh ref={trussRef} args={[undefined, undefined, segs.length]} frustumCulled={false}>
        <cylinderGeometry args={[0.035, 0.035, 1, 5]} />
        <meshStandardMaterial color="#5b5866" metalness={0.9} roughness={0.35} />
      </instancedMesh>
      <instancedMesh ref={bulbRef} args={[undefined, undefined, bulbs.length]} frustumCulled={false}>
        <sphereGeometry args={[0.07, 10, 8]} />
        <meshBasicMaterial toneMapped={false} />
      </instancedMesh>
    </group>
  );
}

/* ---------- Moving-head light cones ---------- */

const SPOT_COLORS = ["#ff2e88", "#8b5cf6", "#ffb22e", "#4dd8ff", "#8b5cf6", "#ff2e88"];
const CONE_LEN = 15;

function Spotlights({ song }: { song: Song }) {
  const groups = useRef<(THREE.Group | null)[]>([]);
  const cones = useRef<(THREE.Mesh | null)[]>([]);
  const geom = useMemo(() => {
    const g = new THREE.ConeGeometry(2.3, CONE_LEN, 40, 1, true);
    g.translate(0, -CONE_LEN / 2, 0);
    return g;
  }, []);
  const mats = useMemo(
    () =>
      SPOT_COLORS.map(
        (c) =>
          new THREE.ShaderMaterial({
            vertexShader: coneVertex,
            fragmentShader: coneFragment,
            uniforms: {
              uColor: { value: new THREE.Color(c) },
              uIntensity: { value: 0.5 },
              uLength: { value: CONE_LEN },
            },
            transparent: true,
            depthWrite: false,
            blending: THREE.AdditiveBlending,
            side: THREE.DoubleSide,
          }),
      ),
    [],
  );

  useFrame(() => {
    const t = song.time;
    groups.current.forEach((g, i) => {
      if (!g) return;
      const dir = i < 3 ? 1 : -1;
      // They sweep harder (and quicker) the more the room is going.
      const swing = 0.7 + song.crowdEnergy * 0.6;
      const tt = t * (0.8 + song.crowdEnergy * 0.5);
      g.rotation.x = -0.45 - Math.sin(tt * 0.5 + i * 0.8) * 0.3 * swing;
      g.rotation.z = dir * (0.25 + Math.sin(tt * 0.35 + i * 1.7) * 0.4 * swing);
      const u = uniformsOf(cones.current[i]);
      if (u) u.uIntensity.value = 0.75 + song.energy * 0.4 + (1 - song.beatPhase) * 0.12;
    });
  });

  return (
    <group>
      {SPOT_COLORS.map((c, i) => (
        <group
          key={i}
          position={[-8 + i * 3.2, 10.1, STAGE_FRONT_Z - 0.4]}
          ref={(el) => {
            groups.current[i] = el;
          }}
        >
          <mesh
            geometry={geom}
            material={mats[i]}
            ref={(el) => {
              cones.current[i] = el;
            }}
          />
          <mesh>
            <sphereGeometry args={[0.18, 12, 10]} />
            <meshBasicMaterial color={new THREE.Color(c).multiplyScalar(4)} toneMapped={false} />
          </mesh>
        </group>
      ))}
    </group>
  );
}

/* ---------- Highway board ---------- */

function Runway({ song }: { song: Song }) {
  const mat = useMemo(
    () =>
      new THREE.ShaderMaterial({
        vertexShader: boardVertex,
        fragmentShader: boardFragment,
        uniforms: {
          ...fogUniforms(),
          uTime: { value: 0 },
          uSpeed: { value: SPEED },
          uBeatLen: { value: SPEED * BEAT },
          uLaneW: { value: LANE_W },
          uStrikeZ: { value: STRIKE_Z },
          uFarZ: { value: FAR_Z },
          uEnergy: { value: 0 },
        },
        transparent: true,
      }),
    [],
  );

  const ref = useRef<THREE.Mesh>(null);
  useFrame(() => {
    const u = uniformsOf(ref.current);
    if (!u) return;
    u.uTime.value = song.time;
    u.uEnergy.value = song.energy;
  });

  const len = NEAR_Z - FAR_Z;
  return (
    <mesh ref={ref} rotation-x={-Math.PI / 2} position={[0, DECK_Y + 0.01, (NEAR_Z + FAR_Z) / 2]} material={mat}>
      <planeGeometry args={[BOARD_W, len]} />
    </mesh>
  );
}

/* ---------- Meters on the rails ---------- */

/*
 * The player's live meters, built into the highway's raised edges beside the strike line (the game's
 * StageScene.Rails.cs, same sizes, colors and shader): the crowd on the left rail, Surge on the right,
 * each from the strike line up the lower part of the highway, with an upright icon cap in the cut.
 * Neither relies on color alone: the segment count and how high it's lit carry the level, a notch marks
 * the line that matters, and the caps carry icons. The demo song drives them (demoMeters).
 */
const RAIL_LEN = 4.2;
const RAIL_W = 0.2;
const RAIL_H = 0.08;
const SEG_NEAR = STRIKE_Z + 0.1;
const CAP_RUN = 0.95;
const CAP_SIZE = 0.3;
const RAIL_X = LANE_W * 2.5 + 0.13;
const CROWD_DANGER = 0.25;
const SEGMENTS = 8;
const CAP_Z = SEG_NEAR + CAP_RUN - 0.16;
const CAP_Y = DECK_Y + RAIL_H + CAP_SIZE / 2 + 0.01;

// Linear and above 1 where they should bloom (THREE.Color reads hex as sRGB, like the game's SrgbToLinear).
const hdr = (hex: string, k: number) => new THREE.Color(hex).multiplyScalar(k);
const CROWD_GREEN = new THREE.Color("#3ddc84");
const CROWD_AMBER = new THREE.Color("#ffb22e");
const CROWD_RED = new THREE.Color("#ff4d5e");
const SURGE_CHARGING = hdr("#5cc8ff", 1.6);
const SURGE_READY = hdr("#bfe9ff", 2.1);
const SURGE_ON = hdr("#bfe9ff", 2.6);
const MARK_LIT = hdr("#bfe9ff", 2.2);
const MARK_DIM = new THREE.Color(0.3, 0.5, 0.7);
const ICON_OFF = new THREE.Color(0.3, 0.3, 0.34);
const _capPos = new THREE.Vector3();

function railMaterial(inner: number, mark: number) {
  return new THREE.ShaderMaterial({
    vertexShader: railVertex,
    fragmentShader: railFragment,
    uniforms: {
      ...fogUniforms(),
      uSize: { value: new THREE.Vector3(RAIL_W, RAIL_H, RAIL_LEN + CAP_RUN) },
      uInner: { value: inner },
      uSegStart: { value: CAP_RUN },
      uSegments: { value: SEGMENTS },
      uFill: { value: 0 },
      uLit: { value: new THREE.Color(1, 1, 1) },
      uPulse: { value: 1 },
      uZone: { value: 0 },
      uZoneColor: { value: new THREE.Color(0.11, 0.014, 0.024) },
      uMark: { value: mark },
      uMarkColor: { value: new THREE.Color(1, 1, 1) },
      uFlashLo: { value: 0 },
      uFlashHi: { value: 0 },
      uFlash: { value: 0 },
      uHot: { value: 0 },
      uHotColor: { value: new THREE.Color(0.25, 0.75, 1.5) },
      uTime: { value: 0 },
    },
  });
}

function capMaterial(icon: number) {
  return new THREE.ShaderMaterial({
    vertexShader: railVertex,
    fragmentShader: railCapFragment,
    uniforms: {
      ...fogUniforms(),
      uSize: { value: new THREE.Vector2(CAP_SIZE, CAP_SIZE) },
      uLit: { value: new THREE.Color(1, 1, 1) },
      uIcon: { value: icon },
      uIconColor: { value: new THREE.Color(1, 1, 1) },
      uLive: { value: 0 },
    },
    transparent: true,
    side: THREE.DoubleSide,
  });
}

function Rails({ song }: { song: Song }) {
  const mats = useMemo(
    () => ({ crowd: railMaterial(1, -1), surge: railMaterial(-1, 0.5), crowdCap: capMaterial(0), surgeCap: capMaterial(1) }),
    [],
  );
  const rails = useRef<(THREE.Mesh | null)[]>([]);
  const caps = useRef<(THREE.Mesh | null)[]>([]);
  const st = useRef({ crowd: -1, surge: -1, last: -1, flash: 0, lo: 0, hi: 0 });

  useFrame((state, dt) => {
    const cu = uniformsOf(rails.current[0]);
    const su = uniformsOf(rails.current[1]);
    const ccu = uniformsOf(caps.current[0]);
    const scu = uniformsOf(caps.current[1]);
    if (!cu || !su || !ccu || !scu) return;
    const m = demoMeters(song.time);
    const s = st.current;
    const t = state.clock.elapsedTime;
    // Ease the levels (the first frame lands on them: the reduced-motion still is a single frame).
    s.crowd = s.crowd < 0 ? m.crowd : s.crowd + (m.crowd - s.crowd) * (1 - Math.exp(-dt * 9));
    s.surge = s.surge < 0 ? m.surge : s.surge + (m.surge - s.surge) * (1 - Math.exp(-dt * 12));

    // The crowd: lit in the color of how they feel (the demo plays with fail off, so no danger zone).
    const c = s.crowd;
    const lit = c < CROWD_DANGER ? CROWD_RED : c < 0.5 ? CROWD_AMBER : CROWD_GREEN;
    cu.uFill.value = c;
    (cu.uLit.value as THREE.Color).copy(lit).multiplyScalar(1.7);
    (ccu.uLit.value as THREE.Color).copy(lit).multiplyScalar(1.4);
    (ccu.uIconColor.value as THREE.Color).copy(lit).multiplyScalar(1.1);

    // Surge: flash the stretch just earned (a completed phrase, or the whammy topping it up).
    if (s.last >= 0 && m.surge > s.last + 0.0005 && !m.surgeOn) {
      const lo = Math.floor(s.last * SEGMENTS + 0.001) / SEGMENTS;
      s.lo = s.flash > 0.05 ? Math.min(s.lo, lo) : lo;
      s.hi = m.surge;
      s.flash = Math.max(s.flash, m.surge - s.last > 0.1 ? 1 : 0.55);
    }
    s.last = m.surge;
    s.flash *= Math.exp(-dt * 3);

    const ready = m.surge >= 0.5 && !m.surgeOn;
    const breathe = ready ? 0.88 + 0.12 * Math.sin(t * 4) : 1;
    const surgeLit = m.surgeOn ? SURGE_ON : ready ? SURGE_READY : SURGE_CHARGING;
    su.uFill.value = s.surge;
    (su.uLit.value as THREE.Color).copy(surgeLit);
    su.uPulse.value = breathe;
    (su.uMarkColor.value as THREE.Color).copy(ready || m.surgeOn ? MARK_LIT : MARK_DIM);
    su.uFlash.value = s.flash;
    su.uFlashLo.value = s.lo;
    su.uFlashHi.value = s.hi;
    su.uHot.value += ((m.surgeOn ? 1 : 0) - su.uHot.value) * Math.min(1, dt * 3);
    su.uTime.value = t;
    (scu.uLit.value as THREE.Color).copy(surgeLit);
    const icon = scu.uIconColor.value as THREE.Color;
    if (m.surge <= 0.001) icon.copy(ICON_OFF);
    else icon.copy(surgeLit).multiplyScalar(breathe);
    scu.uLive.value = ready || m.surgeOn ? breathe : 0;

    // The caps stand upright, tipped back to face the camera; the HUD's multiplier follows the left one.
    const cam = state.camera;
    for (const cap of caps.current) {
      if (!cap) continue;
      const dy = cam.position.y - cap.position.y;
      const dz = cam.position.z - cap.position.z;
      cap.rotation.x = -Math.atan2(dy, Math.abs(dz));
    }
    _capPos.set(-RAIL_X, CAP_Y, CAP_Z).project(cam);
    song.placeCap((_capPos.x + 1) / 2, (1 - _capPos.y) / 2, _capPos.z < 1);
  });

  const z = SEG_NEAR + (CAP_RUN - RAIL_LEN) / 2;
  return (
    <group>
      {[-1, 1].map((side, i) => (
        <mesh
          key={side}
          position={[side * RAIL_X, DECK_Y + RAIL_H / 2, z]}
          material={side < 0 ? mats.crowd : mats.surge}
          ref={(el) => {
            rails.current[i] = el;
          }}
        >
          <boxGeometry args={[RAIL_W, RAIL_H, RAIL_LEN + CAP_RUN]} />
        </mesh>
      ))}
      {[-1, 1].map((side, i) => (
        <mesh
          key={side}
          position={[side * RAIL_X, CAP_Y, CAP_Z]}
          material={side < 0 ? mats.crowdCap : mats.surgeCap}
          ref={(el) => {
            caps.current[i] = el;
          }}
        >
          <planeGeometry args={[CAP_SIZE, CAP_SIZE]} />
        </mesh>
      ))}
    </group>
  );
}

/* ---------- Frets at the strike line ---------- */

function Frets({ song }: { song: Song }) {
  const inner = useRef<(THREE.Mesh | null)[]>([]);
  const rings = useRef<(THREE.Mesh | null)[]>([]);
  const innerMats = useMemo(() => LANE_COLORS.map(() => plastic({ emissive: 0, rim: 0.2, roughness: 0.6, gloss: 0 })), []);
  const ringMats = useMemo(
    () =>
      LANE_COLORS.map((c) => {
        const m = plastic({ emissive: 0.25, rim: 0.5, roughness: 0.6, gloss: 0 });
        m.color.copy(c).multiplyScalar(0.75);
        m.emissive.copy(c).multiplyScalar(0.25);
        return m;
      }),
    [],
  );

  useFrame(() => {
    for (let l = 0; l < 5; l++) {
      const f = song.flash[l];
      const m = inner.current[l];
      if (m) {
        const mat = m.material as THREE.MeshPhysicalMaterial;
        mat.color.copy(DARK).lerp(LANE_COLORS[l], Math.min(1, f * 1.2));
        mat.emissive.copy(LANE_COLORS[l]).multiplyScalar(f * 2.2);
        m.position.y = DECK_Y + 0.05 - f * 0.02;
      }
      const r = rings.current[l];
      if (r) {
        const mat = r.material as THREE.MeshPhysicalMaterial;
        mat.emissive.copy(LANE_COLORS[l]).multiplyScalar(0.25 + f * 1.6);
      }
    }
  });

  return (
    <group>
      {LANE_COLORS.map((_c, l) => (
        <group key={l} position={[laneX(l), 0, STRIKE_Z]}>
          <mesh position-y={DECK_Y + 0.03}>
            <cylinderGeometry args={[0.27, 0.29, 0.05, 40]} />
            <meshStandardMaterial color="#2a2833" metalness={0.9} roughness={0.25} />
          </mesh>
          <mesh
            position-y={DECK_Y + 0.05}
            ref={(el) => {
              inner.current[l] = el;
            }}
          >
            <cylinderGeometry args={[0.2, 0.2, 0.03, 40]} />
            <primitive object={innerMats[l]} attach="material" />
          </mesh>
          <mesh
            rotation-x={-Math.PI / 2}
            position-y={DECK_Y + 0.065}
            ref={(el) => {
              rings.current[l] = el;
            }}
          >
            <torusGeometry args={[0.24, 0.04, 16, 48]} />
            <primitive object={ringMats[l]} attach="material" />
          </mesh>
        </group>
      ))}
    </group>
  );
}

/* ---------- Gems and sustain tails ---------- */

const MAX_GEMS = 96;
const MAX_TAILS = 24;
const MAX_OPENS = 8;

function Gems({ song }: { song: Song }) {
  const skirt = useRef<THREE.InstancedMesh>(null);
  const base = useRef<THREE.InstancedMesh>(null);
  const cap = useRef<THREE.InstancedMesh>(null);
  const tails = useRef<THREE.InstancedMesh>(null);
  const opens = useRef<THREE.InstancedMesh>(null);
  const tapCaps = useRef<THREE.InstancedMesh>(null);
  const mats = useMemo(
    () => ({
      skirt: plastic({ emissive: 0, rim: 0.15, roughness: 0.4 }),
      base: plastic({ emissive: 0.28, rim: 0.55, roughness: 0.2 }),
      cap: plastic({ emissive: 0.35, rim: 0.3, roughness: 0.12 }),
      // The cap material glows on its own, so a tap's dark cap needs one that doesn't.
      tapCap: plastic({ emissive: 0, rim: 0.4, roughness: 0.18 }),
    }),
    [],
  );

  useFrame(() => {
    const s = skirt.current;
    const b = base.current;
    const c = cap.current;
    const tl = tails.current;
    const op = opens.current;
    const tc = tapCaps.current;
    if (!s || !b || !c || !tl || !op || !tc) return;
    const now = song.time;
    const k = Math.floor(now / LOOP);
    let gi = 0;
    let ti = 0;
    let oi = 0;
    let ci = 0;
    let tci = 0;

    for (let loop = k - 1; loop <= k + 1; loop++) {
      for (const n of chart) {
        const t = loop * LOOP + n.t;
        const end = t + n.len;
        const headZ = STRIKE_Z - (t - now) * SPEED;
        const endZ = STRIKE_Z - (end - now) * SPEED;
        if (headZ < FAR_Z + 1 || endZ > STRIKE_Z + 0.2) continue;

        const x = laneX(n.lane);
        const fadeIn = THREE.MathUtils.smoothstep(headZ, FAR_Z + 1, FAR_Z + 7);

        if (n.len > 0 && ti < MAX_TAILS) {
          const z0 = Math.min(headZ, STRIKE_Z);
          const len = z0 - endZ;
          if (len > 0.05) {
            _o.position.set(x, DECK_Y + 0.04, (z0 + endZ) / 2);
            _o.quaternion.identity();
            _o.scale.set(1, 1, len);
            _o.updateMatrix();
            tl.setMatrixAt(ti, _o.matrix);
            const held = song.isHeld(n.lane) && headZ >= STRIKE_Z;
            tl.setColorAt(ti, _col.copy(n.open ? OPEN : LANE_COLORS[n.lane]).multiplyScalar(held ? 2.2 : 0.8));
            ti++;
          }
        }

        if (n.open) {
          // An open note (strum with no frets held) is one violet bar across every lane.
          if (t > now && oi < MAX_OPENS) {
            const f = Math.max(0.001, fadeIn);
            _o.position.set(0, DECK_Y + 0.07, headZ);
            _o.quaternion.identity();
            _o.scale.set(f, f, f);
            _o.updateMatrix();
            op.setMatrixAt(oi, _o.matrix);
            op.setColorAt(oi, OPEN);
            oi++;
          }
          continue;
        }

        if (t > now && gi < MAX_GEMS) {
          // A near-black skirt under each gem separates it from the board like a drop shadow.
          _o.position.set(x, DECK_Y + 0.035, headZ);
          _o.quaternion.identity();
          _o.scale.setScalar(Math.max(0.001, fadeIn));
          _o.updateMatrix();
          s.setMatrixAt(gi, _o.matrix);
          s.setColorAt(gi, SKIRT);
          _o.position.y = DECK_Y + 0.085;
          _o.updateMatrix();
          b.setMatrixAt(gi, _o.matrix);
          // A tap (played by fretting alone) swaps the white cap for a wide dark one over a brighter base.
          b.setColorAt(gi, n.tap ? _col.copy(LANE_COLORS[n.lane]).multiplyScalar(1.6) : LANE_COLORS[n.lane]);
          _o.position.y = DECK_Y + 0.155;
          if (n.tap) {
            _o.scale.set(_o.scale.x * 1.45, _o.scale.y, _o.scale.z * 1.45);
            _o.updateMatrix();
            tc.setMatrixAt(tci, _o.matrix);
            tc.setColorAt(tci, DARK);
            tci++;
          } else {
            _o.updateMatrix();
            c.setMatrixAt(ci, _o.matrix);
            c.setColorAt(ci, CAP);
            ci++;
          }
          gi++;
        }
      }
    }

    s.count = gi;
    b.count = gi;
    c.count = ci;
    tc.count = tci;
    tl.count = ti;
    op.count = oi;
    for (const m of [s, b, c, tc, tl, op]) {
      m.instanceMatrix.needsUpdate = true;
      if (m.instanceColor) m.instanceColor.needsUpdate = true;
    }
  });

  return (
    <group>
      <instancedMesh ref={skirt} args={[undefined, mats.skirt, MAX_GEMS]} frustumCulled={false}>
        <cylinderGeometry args={[0.265, 0.275, 0.05, 36]} />
      </instancedMesh>
      <instancedMesh ref={base} args={[undefined, mats.base, MAX_GEMS]} frustumCulled={false}>
        <cylinderGeometry args={[0.215, 0.25, 0.1, 36, 2]} />
      </instancedMesh>
      <instancedMesh ref={cap} args={[undefined, mats.cap, MAX_GEMS]} frustumCulled={false}>
        <cylinderGeometry args={[0.11, 0.15, 0.05, 28]} />
      </instancedMesh>
      <instancedMesh ref={tapCaps} args={[undefined, mats.tapCap, MAX_GEMS]} frustumCulled={false}>
        <cylinderGeometry args={[0.11, 0.15, 0.05, 28]} />
      </instancedMesh>
      <instancedMesh ref={opens} args={[undefined, mats.base, MAX_OPENS]} frustumCulled={false}>
        <boxGeometry args={[LANE_W * 5 - 0.12, 0.1, 0.26]} />
      </instancedMesh>
      <instancedMesh ref={tails} args={[undefined, undefined, MAX_TAILS]} frustumCulled={false}>
        <boxGeometry args={[0.09, 0.02, 1]} />
        <meshBasicMaterial toneMapped={false} />
      </instancedMesh>
    </group>
  );
}

/* ---------- Hit flames ---------- */

function Flames({ song }: { song: Song }) {
  const mats = useMemo(
    () =>
      LANE_COLORS.map(
        (c) =>
          new THREE.ShaderMaterial({
            vertexShader: flameVertex,
            fragmentShader: flameFragment,
            uniforms: { uColor: { value: c.clone() }, uFlash: { value: 0 }, uTime: { value: 0 } },
            transparent: true,
            depthWrite: false,
            blending: THREE.AdditiveBlending,
          }),
      ),
    [],
  );
  const geom = useMemo(() => {
    // Short: a tall flame hides the notes coming down the lane.
    const g = new THREE.PlaneGeometry(0.8, 1.0);
    g.translate(0, 0.5, 0);
    return g;
  }, []);

  const meshes = useRef<(THREE.Mesh | null)[]>([]);
  useFrame(() => {
    meshes.current.forEach((m, l) => {
      const u = uniformsOf(m);
      if (!u) return;
      u.uFlash.value = song.flash[l];
      u.uTime.value = song.time + l * 3.1;
    });
  });

  return (
    <group>
      {mats.map((m, l) => (
        <mesh
          key={l}
          geometry={geom}
          material={m}
          position={[laneX(l), DECK_Y + 0.04, STRIKE_Z]}
          ref={(el) => {
            meshes.current[l] = el;
          }}
        />
      ))}
    </group>
  );
}

/* ---------- Sparks ---------- */

function pointsMaterial() {
  return new THREE.ShaderMaterial({
    vertexShader: pointsVertex,
    fragmentShader: pointsFragment,
    uniforms: { uPixelRatio: { value: 1 } },
    transparent: true,
    depthWrite: false,
    blending: THREE.AdditiveBlending,
  });
}

/** A fixed pool of additive points: each hit recycles the oldest sparks. */
class SparkPool {
  static readonly SIZE = 420;
  readonly points: THREE.Points;
  private pos: Float32Array;
  private color: Float32Array;
  private size: Float32Array;
  private alpha: Float32Array;
  private vel = new Float32Array(SparkPool.SIZE * 3);
  private life = new Float32Array(SparkPool.SIZE);
  private next = 0;

  constructor() {
    const n = SparkPool.SIZE;
    this.pos = new Float32Array(n * 3);
    this.color = new Float32Array(n * 3);
    this.size = new Float32Array(n);
    this.alpha = new Float32Array(n);
    const geo = new THREE.BufferGeometry();
    geo.setAttribute("position", new THREE.BufferAttribute(this.pos, 3));
    geo.setAttribute("aColor", new THREE.BufferAttribute(this.color, 3));
    geo.setAttribute("aSize", new THREE.BufferAttribute(this.size, 1));
    geo.setAttribute("aAlpha", new THREE.BufferAttribute(this.alpha, 1));
    this.points = new THREE.Points(geo, pointsMaterial());
    this.points.frustumCulled = false;
  }

  burst(lane: number) {
    const c = LANE_COLORS[lane];
    for (let n = 0; n < 16; n++) {
      const i = this.next;
      this.next = (this.next + 1) % SparkPool.SIZE;
      this.pos[i * 3] = laneX(lane) + (Math.random() - 0.5) * 0.3;
      this.pos[i * 3 + 1] = DECK_Y + 0.1;
      this.pos[i * 3 + 2] = STRIKE_Z + (Math.random() - 0.5) * 0.2;
      const a = Math.random() * Math.PI * 2;
      const s = 1 + Math.random() * 2.2;
      this.vel[i * 3] = Math.cos(a) * s * 0.6;
      this.vel[i * 3 + 1] = 2.5 + Math.random() * 3.5;
      this.vel[i * 3 + 2] = Math.sin(a) * s * 0.6 + 0.8;
      const w = Math.random() < 0.35 ? 1 : 0;
      this.color[i * 3] = (c.r + w) * 2.2;
      this.color[i * 3 + 1] = (c.g + w) * 2.2;
      this.color[i * 3 + 2] = (c.b + w) * 2.2;
      this.size[i] = 0.18 + Math.random() * 0.32;
      this.life[i] = 0.5 + Math.random() * 0.5;
    }
    const attrs = this.points.geometry.attributes;
    attrs.aColor.needsUpdate = true;
    attrs.aSize.needsUpdate = true;
  }

  update(dt: number, pixelRatio: number) {
    (this.points.material as THREE.ShaderMaterial).uniforms.uPixelRatio.value = pixelRatio;
    const step = Math.min(dt, 1 / 20);
    for (let i = 0; i < SparkPool.SIZE; i++) {
      if (this.life[i] <= 0) {
        this.alpha[i] = 0;
        continue;
      }
      this.life[i] -= step;
      this.vel[i * 3 + 1] -= 9 * step;
      this.pos[i * 3] += this.vel[i * 3] * step;
      this.pos[i * 3 + 1] += this.vel[i * 3 + 1] * step;
      this.pos[i * 3 + 2] += this.vel[i * 3 + 2] * step;
      this.alpha[i] = Math.max(0, Math.min(1, this.life[i] * 2));
    }
    const attrs = this.points.geometry.attributes;
    attrs.position.needsUpdate = true;
    attrs.aAlpha.needsUpdate = true;
  }
}

function Sparks({ song }: { song: Song }) {
  const [pool] = useState(() => new SparkPool());
  useEffect(() => song.onHit((lane) => pool.burst(lane)), [pool, song]);
  useFrame((state, dt) => pool.update(dt, state.gl.getPixelRatio()));
  return <primitive object={pool.points} />;
}

/* ---------- Crowd and band ---------- */

/*
 * The audience and the band: the game's (CrowdModel.cs, BandModel.cs; see crowd.ts), drawn the
 * same way: one figure mesh per crowd, every person an instance whose look and behaviour live in
 * aCustom, posed and animated in the vertex shader (crowd-shaders.ts). Ink outlines are the same
 * instances again, inside out. lite (phones, the game card) is the game's LOW preset: about 60
 * people, no outlines, the band holding its poses; otherwise HIGH.
 */

function toGeometry(mesh: Mesh) {
  const g = new THREE.BufferGeometry();
  g.setAttribute("position", new THREE.Float32BufferAttribute(mesh.positions, 3));
  g.setAttribute("normal", new THREE.Float32BufferAttribute(mesh.normals, 3));
  g.setAttribute("aAttr", new THREE.Uint8BufferAttribute(mesh.attrs, 4, true));
  g.setAttribute("aDeform", new THREE.Float32BufferAttribute(mesh.deform, 2));
  g.setIndex(mesh.indices);
  return g;
}

const at = (x: number, y: number, z: number, sx = 1, sy = 1, sz = 1, rot?: THREE.Euler) =>
  new THREE.Matrix4().compose(
    new THREE.Vector3(x, y, z),
    new THREE.Quaternion().setFromEuler(rot ?? new THREE.Euler()),
    new THREE.Vector3(sx, sy, sz),
  );

const linear = (hex: string) => {
  const c = new THREE.Color(`#${hex}`);
  return new THREE.Vector3(c.r, c.g, c.b);
};

function figureMaterial(vertexShader: string, fragmentShader: string, uniforms: Record<string, THREE.IUniform>, outline: boolean) {
  return new THREE.ShaderMaterial({
    vertexShader,
    fragmentShader,
    side: outline ? THREE.BackSide : THREE.FrontSide,
    uniforms: {
      palette: { value: PALETTE.map(linear) },
      fog_color: { value: new THREE.Color(FOG_COLOR) },
      fog_density: { value: FOG_DENSITY },
      fog_on: { value: true },
      width: { value: 0.012 },
      ...uniforms,
    },
  });
}

/** An instanced mesh of `count` figures with per-instance data, drawn once, plus its outline pass. */
function Figures({
  geo,
  mats,
  matrices,
  custom,
}: {
  geo: THREE.BufferGeometry;
  mats: THREE.ShaderMaterial[];
  matrices: THREE.Matrix4[];
  custom: Float32Array;
}) {
  const refs = useRef<(THREE.InstancedMesh | null)[]>([]);
  const g = useMemo(() => {
    const c = geo.clone();
    c.setAttribute("aCustom", new THREE.InstancedBufferAttribute(custom, 4));
    return c;
  }, [geo, custom]);
  useEffect(() => {
    for (const mesh of refs.current) {
      if (!mesh) continue;
      matrices.forEach((m, i) => mesh.setMatrixAt(i, m));
      mesh.instanceMatrix.needsUpdate = true;
    }
    return () => g.dispose();
  }, [matrices, g]);
  return (
    <>
      {mats.map((mat, i) => (
        <instancedMesh
          key={i}
          ref={(el) => {
            refs.current[i] = el;
          }}
          args={[g, mat, matrices.length]}
          frustumCulled={false}
        />
      ))}
    </>
  );
}

function Crowd({ song, lite }: { song: Song; lite: boolean }) {
  const uniforms = useMemo(
    () => ({
      beat: { value: 0 },
      crowd_time: { value: 0 },
      energy: { value: 0.5 },
      perf: { value: 0.5 },
      burst: { value: 0 },
      mode: { value: 0 },
      beat_len: { value: BEAT },
      back_boost: { value: 0 },
    }),
    [],
  );
  const mats = useMemo(() => {
    const body = figureMaterial(crowdVertex, crowdFragment, uniforms, false);
    const outline = figureMaterial(crowdOutlineVertex, outlineFragment, uniforms, true);
    return lite ? [body] : [body, outline];
  }, [uniforms, lite]);
  const geo = useMemo(() => toGeometry(buildFigure()), []);
  const { matrices, custom } = useMemo(() => {
    const people = layout(lite ? "low" : "high");
    const custom = new Float32Array(people.length * 4);
    const matrices = people.map((p, i) => {
      custom.set(pack(p), i * 4);
      const [sx, sy, sz] = scaleOf(p);
      return at(p.x, 0, p.z, sx, sy, sz, new THREE.Euler(0, p.yaw, 0));
    });
    return { matrices, custom };
  }, [lite]);

  // A few uniform writes a frame (the body and outline share them); bounces, sways, fists and
  // phones happen in the shader.
  const group = useRef<THREE.Group>(null);
  useFrame(() => {
    const u = uniformsOf(group.current?.children[0] as THREE.Mesh | undefined);
    if (!u) return;
    u.beat.value = song.time / BEAT;
    u.crowd_time.value = song.time;
    u.energy.value = song.crowdEnergy;
    u.perf.value = song.crowdPerf;
    u.burst.value = song.crowdBurst;
    u.back_boost.value = Math.pow(1 - song.beatPhase, 3) * 0.3 * song.crowdEnergy;
  });

  return (
    <group ref={group}>
      <Figures geo={geo} mats={mats} matrices={matrices} custom={custom} />
    </group>
  );
}

function Band({ song, lite }: { song: Song; lite: boolean }) {
  const uniforms = useMemo(
    () => ({
      band_palette: { value: BAND_COLORS.map(linear) },
      beat: { value: 0 },
      energy: { value: 0.5 },
      anim: { value: 1 },
      burst_age: { value: 100 },
      back_boost: { value: 0 },
      spot: { value: 0 },
    }),
    [],
  );
  const mats = useMemo(() => {
    const body = figureMaterial(bandVertex, bandFragment, uniforms, false);
    const outline = figureMaterial(bandOutlineVertex, outlineFragment, { ...uniforms, width: { value: 0.014 } }, true);
    return lite ? [body] : [body, outline];
  }, [uniforms, lite]);
  const band = useMemo(() => {
    const members = bandMembers(DECK_Y);
    const custom = new Float32Array(members.length * 4);
    const matrices = members.map((b, i) => {
      custom.set(packMember(b, i), i * 4);
      const [sx, sy, sz] = scaleOf(b.look).map((v) => v * BAND_SCALE);
      return at(b.pos[0], b.pos[1], b.pos[2], sx, sy, sz, new THREE.Euler(0, b.yaw, 0));
    });
    return { members, matrices, custom, geo: toGeometry(buildMember()) };
  }, []);
  const props = useMemo(() => ({ geo: toGeometry(buildProps(DECK_Y)), matrices: [new THREE.Matrix4()], custom: new Float32Array([0, 0, Role.Props, 0]) }), []);

  // Spot hits: a narrow white cone from the rig onto each member at big moments (not on lite).
  const cones = useRef<(THREE.Mesh | null)[]>([]);
  const coneMat = useMemo(
    () =>
      new THREE.ShaderMaterial({
        vertexShader: coneVertex,
        fragmentShader: coneFragment,
        uniforms: { uColor: { value: new THREE.Color(1, 0.93, 0.85) }, uIntensity: { value: 0 }, uLength: { value: 8 } },
        transparent: true,
        depthWrite: false,
        blending: THREE.AdditiveBlending,
        side: THREE.DoubleSide,
      }),
    [],
  );

  const group = useRef<THREE.Group>(null);
  useFrame(() => {
    const u = uniformsOf(group.current?.children[0] as THREE.Mesh | undefined);
    if (!u) return;
    u.anim.value = lite ? 0 : 1;
    u.beat.value = song.time / BEAT;
    u.energy.value = song.crowdEnergy;
    u.burst_age.value = song.burstAge;
    const spot = song.burstAge < 3 ? Math.exp(-song.burstAge * 1.6) * 1.6 : 0;
    u.spot.value = spot;
    u.back_boost.value = Math.pow(1 - song.beatPhase, 3) * 0.3 * song.crowdEnergy;
    const cu = uniformsOf(cones.current[0]);
    if (cu) cu.uIntensity.value = spot * 0.8;
    for (const c of cones.current) if (c) c.visible = !lite && spot > 0.02;
  });

  return (
    <group ref={group}>
      <Figures geo={band.geo} mats={mats} matrices={band.matrices} custom={band.custom} />
      <Figures geo={props.geo} mats={mats} matrices={props.matrices} custom={props.custom} />
      {band.members.map((b, i) => {
        const h = 10.1 - b.pos[1];
        return (
          <mesh
            key={i}
            position={[b.pos[0], 10.1, b.pos[2]]}
            material={coneMat}
            visible={false}
            ref={(el) => {
              cones.current[i] = el;
            }}
          >
            <coneGeometry args={[1.0, h, 24, 1, true]} onUpdate={(g) => g.translate(0, -h / 2, 0)} />
          </mesh>
        );
      })}
    </group>
  );
}

/* ---------- Haze dust drifting through the beams ---------- */

function makeDust(count: number) {
  const rand = seeded(7);
  const pos = new Float32Array(count * 3);
  const color = new Float32Array(count * 3);
  const size = new Float32Array(count);
  const alpha = new Float32Array(count);
  for (let i = 0; i < count; i++) {
    pos[i * 3] = (rand() - 0.5) * 30;
    pos[i * 3 + 1] = rand() * 11;
    pos[i * 3 + 2] = -26 + rand() * 22;
    const warm = rand();
    color[i * 3] = 0.9;
    color[i * 3 + 1] = 0.7 + warm * 0.2;
    color[i * 3 + 2] = 0.9 - warm * 0.3;
    size[i] = 0.15 + rand() * 0.35;
    alpha[i] = 0.15 + rand() * 0.35;
  }
  const geo = new THREE.BufferGeometry();
  geo.setAttribute("position", new THREE.BufferAttribute(pos, 3));
  geo.setAttribute("aColor", new THREE.BufferAttribute(color, 3));
  geo.setAttribute("aSize", new THREE.BufferAttribute(size, 1));
  geo.setAttribute("aAlpha", new THREE.BufferAttribute(alpha, 1));
  return geo;
}

function Dust({ count }: { count: number }) {
  const geo = useMemo(() => makeDust(count), [count]);
  const mat = useMemo(() => pointsMaterial(), []);
  const ref = useRef<THREE.Points>(null);

  useFrame((state) => {
    const p = ref.current;
    if (!p) return;
    const u = uniformsOf(p);
    if (u) u.uPixelRatio.value = state.gl.getPixelRatio();
    p.position.y = Math.sin(state.clock.elapsedTime * 0.1) * 0.4;
    p.rotation.y = Math.sin(state.clock.elapsedTime * 0.05) * 0.05;
  });

  return <points ref={ref} geometry={geo} material={mat} frustumCulled={false} />;
}
