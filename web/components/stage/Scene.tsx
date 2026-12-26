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
  surgeCurtainFragment,
  surgeCurtainVertex,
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
import { FRET, GEM, GEM_COLORS, OPEN_BAR, TAP_BASE_GLOW, TAP_CAP_SCALE, instancedPlastic, mattePlastic } from "./playfield";
import { type Song, demoMeters } from "./song";
import * as look from "./surge";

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

/** Where a canvas's camera rests: its framing without the sway (or the pointer's parallax). Kept on the camera, one per canvas. */
type RestPose = { pos: THREE.Vector3; look: THREE.Vector3; known: boolean };
function restPose(cam: THREE.Camera): RestPose {
  const rest = (cam.userData.rest ??= { pos: new THREE.Vector3(), look: new THREE.Vector3(), known: false }) as RestPose;
  rest.known = true; // the camera rig sets it this frame
  return rest;
}

/**
 * A copy of the camera at its rest pose, never rendered: HUD pieces pinned beside the highway are placed from it. The
 * live camera when the rig keeps no rest pose for this view.
 */
const _restCam = new THREE.PerspectiveCamera();
function restCamera(cam: THREE.PerspectiveCamera): THREE.PerspectiveCamera {
  const rest = cam.userData.rest as RestPose | undefined;
  if (!rest?.known) return cam;
  _restCam.copy(cam);
  _restCam.position.copy(rest.pos);
  _restCam.lookAt(rest.look);
  _restCam.updateMatrixWorld();
  return _restCam;
}
const WARM = new THREE.Color(3.2, 2.1, 1.1);
const CAP = new THREE.Color(...GEM_COLORS.cap);
const TAP_CAP = new THREE.Color(...GEM_COLORS.tapCap);
const HOPO_CAP = new THREE.Color(...GEM_COLORS.hopoCap);
const SKIRT = new THREE.Color(...GEM_COLORS.skirt);
const DARK = new THREE.Color(FRET.inner.color);
const OPEN = new THREE.Color("#8b5cf6");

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

/**
 * lite: the game's LOW crowd (phones and the small game card). phone: phones, where Surge draws its
 * lighter look (the game's REDUCED highway effects).
 */
export default function Scene({ song, variant, lite, phone }: { song: Song; variant: Variant; lite: boolean; phone: boolean }) {
  useFrame((_, dt) => song.advance(dt));
  const [sparks] = useState(() => new SparkPool());
  const surge = useMemo(() => new SurgeFx(phone ? 1 : 2), [phone]);

  return (
    <>
      <color attach="background" args={["#06040a"]} />
      <fogExp2 attach="fog" args={[FOG_COLOR, FOG_DENSITY]} />
      <CameraRig variant={variant} />

      <ambientLight intensity={0.25} color="#8a6cff" />
      <pointLight position={[-6, 7, -12]} intensity={120} distance={30} color="#ff2e88" />
      <pointLight position={[6, 7, -12]} intensity={120} distance={30} color="#ffb22e" />
      <pointLight position={[0, 4, 2]} intensity={25} distance={14} color="#b9a8ff" />
      {/* The playfield's key and fill lights are in its own material (playfield.ts), like the game's, which light only the gems and frets. */}

      <Venue />
      <LedWall song={song} />
      <Truss song={song} />
      <Spotlights song={song} />
      <Runway song={song} surge={surge} />
      <SurgeEdges song={song} surge={surge} sparks={sparks} />
      {/* The hero's buttons sit over the strike line, right where the meters' icon caps stand: the hero keeps the meters, not the caps. */}
      <Rails song={song} caps={variant !== "hero"} />
      <Frets song={song} />
      <Gems song={song} />
      <Flames song={song} />
      <Sparks song={song} pool={sparks} />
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
    const rest = restPose(cam);
    rest.known = variant === "hero" || variant === "game" || (process.env.NODE_ENV !== "production" && !!devCam);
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
      rest.pos.set(base[0], base[1], base[2]);
      rest.look.set(0, portrait ? -3.4 : -1.5, -14);
    } else if (variant === "game") {
      // The game's in-song camera (StageScene.UpdateCamera, play framing), so this view matches it.
      cam.fov = 40;
      cam.position.x += (Math.sin(t * 0.17) * 0.12 - cam.position.x) * 0.04;
      cam.position.y += (3.4 + Math.sin(t * 0.23) * 0.05 - cam.position.y) * 0.04;
      cam.position.z = 9.5;
      _look.set(0, 0.2, -6);
      rest.pos.set(0, 3.4, 9.5);
      rest.look.set(0, 0.2, -6);
    }
    // Development only: ?cam=x,y,z,lookx,looky,lookz fixes the camera, like the game's --cam, to compare the two.
    if (process.env.NODE_ENV !== "production" && devCam) {
      cam.fov = 48;
      cam.position.set(devCam[0], devCam[1], devCam[2]);
      _look.set(devCam[3], devCam[4], devCam[5]);
      rest.pos.copy(cam.position);
      rest.look.copy(_look);
    }
    cam.lookAt(_look);
    cam.updateProjectionMatrix();
  });

  return null;
}

const devCam =
  process.env.NODE_ENV !== "production" && typeof window !== "undefined"
    ? new URLSearchParams(window.location.search).get("cam")?.split(",").map(Number)
    : undefined;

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

function Runway({ song, surge }: { song: Song; surge: SurgeFx }) {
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
          uSurge: { value: 0 },
          uSurgeQuality: { value: 2 },
          uSurgeTime: { value: 0 },
          uSurgeArcs: { value: 1 },
          uSurgeWave: { value: -1 },
          uSurgeWaveK: { value: 0 },
          uSurgeFlash: { value: 0 },
          uStrikeL: { value: 0 },
          uStrikeR: { value: 0 },
          uHitX: { value: [0, 1, 2, 3, 4].map(laneX) },
          uHitK: { value: [0, 0, 0, 0, 0] },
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
    u.uSurge.value = surge.strength;
    u.uSurgeQuality.value = surge.quality;
    u.uSurgeTime.value = surge.time;
    u.uSurgeArcs.value = surge.arcs;
    u.uSurgeWave.value = surge.wave;
    u.uSurgeWaveK.value = surge.waveK;
    u.uSurgeFlash.value = surge.flash;
    u.uStrikeL.value = surge.strikeK[0];
    u.uStrikeR.value = surge.strikeK[1];
    u.uHitK.value = surge.hitK;
  });

  const len = NEAR_Z - FAR_Z;
  return (
    <mesh ref={ref} rotation-x={-Math.PI / 2} position={[0, DECK_Y + 0.01, (NEAR_Z + FAR_Z) / 2]} material={mat}>
      <planeGeometry args={[BOARD_W, len]} />
    </mesh>
  );
}

/* ---------- Surge ---------- */

/*
 * Surge on the highway: power with depth, not a tint (the game's StageScene.Surge.cs), in layers that
 * sit around and under the notes, never over them:
 *   - the board (boardFragment, surgeLayers): it darkens and cools; plasma rushes at the player under
 *     the glass, seen with parallax; comets of light run down the lane dividers; the lane edges burn
 *     white-hot; a hit bursts a ring from its fret and fires a beam back up its lane;
 *   - curtains (surgeCurtainFragment) standing on both lane edges, leaning out over the crowd: blue fire
 *     blown back off the rails, and on the beat a forked bolt that leaps along one rail, then the other,
 *     holding its shape as it burns out (surge.ts, strikes: at most 2.5 a second);
 *   - spill: the light Surge throws on the floor beside the runway;
 *   - activation: a front races up the board, the fire leaping as it goes by, bolts strike both rails,
 *     the strike line flashes white, and sparks burst off every fret;
 *   - drain: as the meter empties the fire sinks and the whole effect weakens, then falters
 *     (surge.ts: at most 2.5 soft dips a second, never dark).
 * Phones get the game's REDUCED look: no parallax, none of the finest detail, and bolts without forks.
 * The demo's meters (demoMeters) say when it's on.
 */
const CURTAIN_H = 1.5;
const CURTAIN_LEAN = 0.5; // radians outward from upright, so the camera sees it, over the crowd
const CURTAIN_NEAR = 0.8; // the curtains start this far in front of the strike line
const SPILL_W = 2.6;
const CURTAIN_LEN = STRIKE_Z + CURTAIN_NEAR - (FAR_Z + 2);
const CURTAIN_X = BOARD_W / 2 + 0.005; // the runway's outer edge, beyond the meters on the rails
const CURTAIN_MID = STRIKE_Z + CURTAIN_NEAR - CURTAIN_LEN / 2;
const SURGE_SPARK = new THREE.Color("#bfe9ff");

/** Surge's state for this frame, shared by the board, the curtains and the sparks. */
class SurgeFx {
  strength = 0;
  arcs = 1;
  wave = -1;
  waveK = 0;
  flash = 0;
  time = 0;
  readonly hitK = [0, 0, 0, 0, 0];
  /** The bolt on each rail (left, right): how bright it still is, and its shape. */
  readonly strikeK = [0, 0];
  readonly strikeSeed = [0, 0];
  private readonly strikeAge = [99, 99];
  private strikes = 0;
  private beat = 0;
  on = false;
  private started = false;
  private shown = 0;
  private age = 99;

  constructor(readonly quality: number) {}

  /** Advances to the song's time; true on the frame Surge goes on. */
  update(song: Song, dt: number) {
    const m = demoMeters(song.time);
    const was = this.on;
    this.on = m.surgeOn;
    // The first frame lands where the song is (a page opened mid-Surge doesn't replay its activation).
    const activated = this.started && this.on && !was;
    if (!this.started) {
      this.started = true;
      this.shown = this.on ? 1 : 0;
    }
    this.strikeAge[0] += dt;
    this.strikeAge[1] += dt;
    const beat = song.time / BEAT;
    if (activated) {
      this.age = 0;
      this.strike(0);
      this.strike(1);
    } else if (this.on && look.strikes(this.beat, beat, Math.min(...this.strikeAge))) {
      this.strike(this.strikes % 2); // on the beat, one rail and then the other
    }
    this.beat = beat;
    this.age += dt;
    this.shown = look.ease(this.shown, this.on, dt);
    const decay = Math.exp(-dt * 9);
    for (let l = 0; l < 5; l++) this.hitK[l] *= decay;

    this.time = song.time % 3600;
    this.strength = look.strength(this.shown, m.surge, song.time, this.quality);
    [this.wave, this.waveK] = look.wave(this.age);
    this.flash = look.flash(this.age);
    this.arcs = look.arcs(m.surge);
    for (let r = 0; r < 2; r++) this.strikeK[r] = look.strike(this.strikeAge[r]) * (0.45 + 0.55 * this.arcs);
    return activated;
  }

  private strike(rail: number) {
    this.strikeAge[rail] = 0;
    this.strikeSeed[rail] = (++this.strikes * 1.7) % 97;
  }
}

function curtainMaterial(mode: number, size: [number, number], side: number) {
  return new THREE.ShaderMaterial({
    vertexShader: surgeCurtainVertex,
    fragmentShader: surgeCurtainFragment,
    uniforms: {
      uMode: { value: mode },
      uSize: { value: new THREE.Vector2(...size) },
      uSide: { value: side },
      uSurge: { value: 0 },
      uQuality: { value: 2 },
      uSurgeTime: { value: 0 },
      uArcs: { value: 1 },
      uWave: { value: -1 },
      uWaveK: { value: 0 },
      uStrikeK: { value: 0 },
      uStrikeSeed: { value: 0 },
    },
    transparent: true,
    depthWrite: false,
    blending: THREE.AdditiveBlending,
    side: THREE.DoubleSide,
  });
}

/** Where a curtain stands (leaning out from its edge) and where the spill lies on the floor beside it. */
function edgePlacement(side: number) {
  const along = new THREE.Vector3(0, 0, -1);
  const up = new THREE.Vector3(side * Math.sin(CURTAIN_LEAN), Math.cos(CURTAIN_LEAN), 0);
  const curtain = new THREE.Quaternion().setFromRotationMatrix(new THREE.Matrix4().makeBasis(along, up, along.clone().cross(up)));
  const curtainAt = new THREE.Vector3(side * CURTAIN_X, DECK_Y + 0.012, CURTAIN_MID).addScaledVector(up, CURTAIN_H / 2);
  // The spill: its x up the highway, its y outward.
  const spill = new THREE.Quaternion().setFromRotationMatrix(
    new THREE.Matrix4().makeBasis(along, new THREE.Vector3(side, 0, 0), new THREE.Vector3(0, -side, 0)),
  );
  const spillAt = new THREE.Vector3(side * (BOARD_W / 2 + 0.05 + SPILL_W / 2), 0.02, CURTAIN_MID);
  return { curtain, curtainAt, spill, spillAt };
}

function SurgeEdges({ song, surge, sparks }: { song: Song; surge: SurgeFx; sparks: SparkPool }) {
  const parts = useMemo(
    () =>
      [-1, 1].map((side) => ({
        side,
        ...edgePlacement(side),
        curtainMat: curtainMaterial(0, [CURTAIN_LEN, CURTAIN_H], side),
        spillMat: curtainMaterial(1, [CURTAIN_LEN, SPILL_W], side),
      })),
    [],
  );
  const meshes = useRef<(THREE.Mesh | null)[]>([]);

  // Hits while Surge is on crackle at the fret and throw Surge-white sparks.
  useEffect(
    () =>
      song.onHit((lane) => {
        if (!surge.on) return;
        surge.hitK[lane] = 1;
        sparks.burst(laneX(lane), SURGE_SPARK, 6);
      }),
    [song, surge, sparks],
  );

  useFrame((_, dt) => {
    // Surge just went on: sparks fly off every fret as the front starts its run.
    if (surge.update(song, dt)) for (let l = 0; l < 5; l++) sparks.burst(laneX(l), SURGE_SPARK, 18);
    const visible = surge.strength > 0.002 || surge.waveK > 0.002;
    for (const [i, m] of meshes.current.entries()) {
      if (!m) continue;
      m.visible = visible;
      const u = uniformsOf(m);
      if (!visible || !u) continue;
      u.uSurge.value = Math.max(surge.strength, surge.waveK);
      u.uQuality.value = surge.quality;
      u.uSurgeTime.value = surge.time;
      u.uArcs.value = surge.arcs;
      u.uWave.value = surge.wave < 0 ? -1 : surge.wave + CURTAIN_NEAR;
      u.uWaveK.value = surge.waveK;
      const rail = i < 2 ? 0 : 1; // two meshes a side, left first
      u.uStrikeK.value = surge.strikeK[rail];
      u.uStrikeSeed.value = surge.strikeSeed[rail];
    }
  });

  return (
    <group>
      {parts.map((p, i) => (
        <group key={p.side}>
          <mesh
            position={p.curtainAt}
            quaternion={p.curtain}
            material={p.curtainMat}
            renderOrder={2}
            visible={false}
            ref={(el) => {
              meshes.current[i * 2] = el;
            }}
          >
            <planeGeometry args={[CURTAIN_LEN, CURTAIN_H]} />
          </mesh>
          <mesh
            position={p.spillAt}
            quaternion={p.spill}
            material={p.spillMat}
            renderOrder={2}
            visible={false}
            ref={(el) => {
              meshes.current[i * 2 + 1] = el;
            }}
          >
            <planeGeometry args={[CURTAIN_LEN, SPILL_W]} />
          </mesh>
        </group>
      ))}
    </group>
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

function Rails({ song, caps: showCaps = true }: { song: Song; caps?: boolean }) {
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
    // The multiplier is placed from the camera's rest framing, so it holds still while the camera sways (StageScene.HudCamera).
    _capPos.set(-RAIL_X, CAP_Y, CAP_Z).project(restCamera(cam as THREE.PerspectiveCamera));
    song.placeCap((_capPos.x + 1) / 2, (1 - _capPos.y) / 2, _capPos.z < 1);
    // And where the highway is (StageScene.HighwayOnScreen), for the HUD's judgements.
    _capPos.set(BOARD_W / 2, DECK_Y, STRIKE_Z).project(cam);
    const sr: [number, number] = [(_capPos.x + 1) / 2, (1 - _capPos.y) / 2];
    const front = _capPos.z < 1;
    _capPos.set(0, DECK_Y, FAR_Z + 4).project(cam);
    song.placeHighway(sr, [(_capPos.x + 1) / 2, (1 - _capPos.y) / 2], front && _capPos.z < 1);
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
          visible={showCaps}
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
  const mats = useMemo(
    () =>
      LANE_COLORS.map((c) => ({
        inner: mattePlastic(DARK.clone(), FRET.inner.emission, FRET.inner.rim),
        ring: mattePlastic(c.clone(), FRET.ring.emission, FRET.ring.rim),
      })),
    [],
  );
  const ringGeo = useMemo(() => {
    const [r0, r1] = FRET.ring.torus;
    return new THREE.TorusGeometry((r0 + r1) / 2, (r1 - r0) / 2, 16, 48).rotateX(-Math.PI / 2);
  }, []);

  useFrame(() => {
    for (let l = 0; l < 5; l++) {
      // The game's UpdateFrets: the disc takes the lane's color and glows on a hit, and sinks a little.
      const f = song.flash[l];
      const m = inner.current[l];
      const u = uniformsOf(m);
      if (m && u) {
        (u.tint.value as THREE.Color).copy(DARK).lerp(LANE_COLORS[l], Math.min(1, f * 1.2));
        u.emission.value = f * 2.2;
        m.position.y = DECK_Y + FRET.inner.y - f * 0.02;
      }
      const ru = uniformsOf(rings.current[l]);
      if (ru) ru.emission.value = FRET.ring.emission + f * 1.6;
    }
  });

  const [br0, br1, bh, bs] = FRET.base.mesh;
  const [ir0, ir1, ih, is] = FRET.inner.mesh;
  return (
    <group>
      {LANE_COLORS.map((_c, l) => (
        <group key={l} position={[laneX(l), 0, STRIKE_Z]}>
          <mesh position-y={DECK_Y + FRET.base.y}>
            <cylinderGeometry args={[br0, br1, bh, bs]} />
            <meshStandardMaterial color={FRET.base.color} metalness={FRET.base.metallic} roughness={FRET.base.roughness} />
          </mesh>
          <mesh
            position-y={DECK_Y + FRET.inner.y}
            material={mats[l].inner}
            ref={(el) => {
              inner.current[l] = el;
            }}
          >
            <cylinderGeometry args={[ir0, ir1, ih, is]} />
          </mesh>
          <mesh
            position-y={DECK_Y + FRET.ring.y}
            geometry={ringGeo}
            material={mats[l].ring}
            ref={(el) => {
              rings.current[l] = el;
            }}
          />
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
  const mats = useMemo(
    () => ({
      skirt: instancedPlastic(GEM.skirt.plastic),
      base: instancedPlastic(GEM.base.plastic),
      cap: instancedPlastic(GEM.cap.plastic),
      open: instancedPlastic(OPEN_BAR.plastic),
    }),
    [],
  );

  useFrame(() => {
    const s = skirt.current;
    const b = base.current;
    const c = cap.current;
    const tl = tails.current;
    const op = opens.current;
    if (!s || !b || !c || !tl || !op) return;
    const now = song.time;
    const k = Math.floor(now / LOOP);
    let gi = 0;
    let ti = 0;
    let oi = 0;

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
            _o.position.set(0, DECK_Y + OPEN_BAR.y, headZ);
            _o.quaternion.identity();
            _o.scale.set(f, 1, 1);
            _o.updateMatrix();
            op.setMatrixAt(oi, _o.matrix);
            op.setColorAt(oi, OPEN);
            oi++;
          }
          continue;
        }

        if (t > now && gi < MAX_GEMS) {
          // The game's UpdateGems: a near-black skirt under each gem (like a drop shadow), the body in
          // the lane's color, and a white cap. A tap (played by fretting alone) has a wide dark cap over
          // a glowing body instead, so it reads as a hollow ring of its color.
          const f = Math.max(0.001, fadeIn);
          _o.position.set(x, DECK_Y + GEM.skirt.y, headZ);
          _o.quaternion.identity();
          _o.scale.setScalar(f);
          _o.updateMatrix();
          s.setMatrixAt(gi, _o.matrix);
          s.setColorAt(gi, SKIRT);
          _o.position.y = DECK_Y + GEM.base.y;
          _o.updateMatrix();
          b.setMatrixAt(gi, _o.matrix);
          b.setColorAt(gi, n.tap ? _col.copy(LANE_COLORS[n.lane]).multiplyScalar(TAP_BASE_GLOW) : LANE_COLORS[n.lane]);
          const capScale = n.hopo || n.tap ? TAP_CAP_SCALE : 1;
          _o.position.y = DECK_Y + GEM.cap.y;
          _o.scale.set(f * capScale, f, f * capScale);
          _o.updateMatrix();
          c.setMatrixAt(gi, _o.matrix);
          c.setColorAt(gi, n.tap ? TAP_CAP : n.hopo ? HOPO_CAP : CAP);
          gi++;
        }
      }
    }

    s.count = gi;
    b.count = gi;
    c.count = gi;
    tl.count = ti;
    op.count = oi;
    for (const m of [s, b, c, tl, op]) {
      m.instanceMatrix.needsUpdate = true;
      if (m.instanceColor) m.instanceColor.needsUpdate = true;
    }
  });

  return (
    <group>
      <instancedMesh ref={skirt} args={[undefined, mats.skirt, MAX_GEMS]} frustumCulled={false}>
        <cylinderGeometry args={[...GEM.skirt.mesh]} />
      </instancedMesh>
      <instancedMesh ref={base} args={[undefined, mats.base, MAX_GEMS]} frustumCulled={false}>
        <cylinderGeometry args={[...GEM.base.mesh, 2]} />
      </instancedMesh>
      <instancedMesh ref={cap} args={[undefined, mats.cap, MAX_GEMS]} frustumCulled={false}>
        <cylinderGeometry args={[...GEM.cap.mesh]} />
      </instancedMesh>
      <instancedMesh ref={opens} args={[undefined, mats.open, MAX_OPENS]} frustumCulled={false}>
        <boxGeometry args={[...OPEN_BAR.size]} />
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
    uniforms: { uPointScale: { value: 220 } },
    transparent: true,
    depthWrite: false,
    blending: THREE.AdditiveBlending,
  });
}

/**
 * Pixels per unit of point size at a depth of 1. The game draws sparks and dust as world-space quads
 * PointScale (0.22) units across per unit of size, so they keep their size against the scene at any
 * canvas height and field of view; a fixed pixel size made them huge in the small cards.
 */
function pointScale({ camera, size, gl }: { camera: THREE.Camera; size: { height: number }; gl: THREE.WebGLRenderer }) {
  const fov = (camera as THREE.PerspectiveCamera).fov ?? 48;
  return (0.22 * size.height * gl.getPixelRatio()) / 2 / Math.tan(THREE.MathUtils.degToRad(fov) / 2);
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

  burst(x: number, c: THREE.Color, count = 16) {
    for (let n = 0; n < count; n++) {
      const i = this.next;
      this.next = (this.next + 1) % SparkPool.SIZE;
      this.pos[i * 3] = x + (Math.random() - 0.5) * 0.3;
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

  update(dt: number, pointScale: number) {
    (this.points.material as THREE.ShaderMaterial).uniforms.uPointScale.value = pointScale;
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

function Sparks({ song, pool }: { song: Song; pool: SparkPool }) {
  useEffect(() => song.onHit((lane) => pool.burst(laneX(lane), LANE_COLORS[lane])), [pool, song]);
  useFrame((state, dt) => pool.update(dt, pointScale(state)));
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
    if (u) u.uPointScale.value = pointScale(state);
    p.position.y = Math.sin(state.clock.elapsedTime * 0.1) * 0.4;
    p.rotation.y = Math.sin(state.clock.elapsedTime * 0.05) * 0.05;
  });

  return <points ref={ref} geometry={geo} material={mat} frustumCulled={false} />;
}
