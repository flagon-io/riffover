/*
 * The audience and the band, kept line for line with the game's CrowdModel.cs and BandModel.cs
 * (game/src/Stage): who stands where, what each person looks like, and the figure meshes. The
 * layout is all doubles from hash01, so both crowds come out identical (web/tests/crowd.test.ts
 * and the game's CrowdModelTests check the same fingerprint).
 *
 * Matrices are row-vector, as in System.Numerics: transform(v, a * b) applies a, then b.
 */

/* ---------- Palette (sRGB hex). Index ranges are fixed: the shader reads them by offset. ---------- */

export const SKINS = ["f1c7a5", "e0ac85", "c48a62", "9a6342", "6e4630", "4e3121"];
export const HAIRS = ["17110d", "2e2118", "5a3d24", "8f6334", "cfb27a", "7a1f2b", "26262e", "b8b2a8"];
export const TOPS = ["1b1b22", "272a36", "5c1f2c", "1d3a4c", "3a3a3e", "6d5a28", "2d482e", "e6e1d6", "6f2c80", "b04a2e", "c9a227", "14365c"];
export const JACKETS = ["1a1a1d", "3b2a20", "2a3550", "4a4a4a"];
export const BOTTOMS = ["1f2a44", "202329", "3a3a3a", "4a3b2a", "2b3d5e", "121214"];
export const SHOES = ["151515", "e8e6e1"];
export const BEANIES = ["8a2d2d", "2d3a5a", "d9c27a", "3a3a3a"];
export const EXTRAS = ["e6e1d6", "1d1d22", "111111", "d6e4ff"]; // cap crown, brim, phone, screen

export const PALETTE = [...SKINS, ...HAIRS, ...TOPS, ...JACKETS, ...BOTTOMS, ...SHOES, ...BEANIES, ...EXTRAS];

/** The band's instrument colours (BandModel.Colors). */
export const BAND_COLORS = ["b8262b", "d8d0bc", "4a3220", "9a9aa4", "6e1a28", "cfc8b8", "d2b98a", "141218", "2a2630"];

export type CrowdTier = "low" | "medium" | "high";

/* Slots (which colour a vertex takes), parts (optional pieces, shown by a mask) and rigs. */
const Slot = { Skin: 0, Hair: 1, Top: 2, Jacket: 3, Bottom: 4, Shoe: 5, Beanie: 6, CapCrown: 7, Brim: 8, SleeveUpper: 9, SleeveLower: 10, Phone: 11, Screen: 12 } as const;
const Part = { HairBuzz: 0, HairShort: 1, HairFull: 2, HairLong: 3, HairBun: 4, HairPony: 5, CapCrown: 6, BrimFront: 7, BrimBack: 8, Beanie: 9, Jacket: 10, Hood: 11, Phone: 12 } as const;
const ALWAYS = 255;
const Rig = { Body: 0, Head: 1, LeftArm: 2, RightArm: 3 } as const;

const Hair = { Short: 0, Long: 1, Bun: 2, Buzz: 3, Pony: 4 } as const;
const Hat = { None: 0, Cap: 1, CapBack: 2, Beanie: 3 } as const;
const Top = { Tee: 0, Hoodie: 1, Jacket: 2, Tank: 3 } as const;
const Move = { Jump: 0, Sway: 1, Nod: 2 } as const;

export const BASE_SW = 0.45;
export const ELBOW_Y = -0.29;
export const FOREARM_LEN = 0.25;
export const PHONE_BEND = 2.35;
export const HIP_Y = 0.86;
export const KNEE_Y = 0.47;
export const HALF_WIDTH = 0.33;

/* ---------- People ---------- */

export type Person = {
  id: number;
  x: number;
  z: number;
  yaw: number;
  height: number;
  build: number;
  skin: number;
  hairColor: number;
  hair: number;
  hat: number;
  top: number;
  topColor: number;
  jacketColor: number;
  bottomColor: number;
  shoe: number;
  beanieColor: number;
  belly: number;
  shoulderQ: number;
  keen: number;
  lag: number;
  move: number;
  phoneAt: number;
  fistAt: number;
  depth: number;
  room: number;
  turned: boolean;
};

/** Instance scale: x (build), y (height), z. */
export const scaleOf = (p: Person): [number, number, number] => [
  Math.fround((p.build * p.height) / 1.75),
  Math.fround(p.height / 1.75),
  Math.fround(((0.9 + p.build * 0.1) * p.height) / 1.75),
];

const bit = (p: number) => 1 << p;

export function maskOf(p: Person) {
  let m = 0;
  if (p.hat === Hat.None || p.hat === Hat.Cap || p.hat === Hat.CapBack) {
    m |= bit(p.hair === Hair.Buzz ? Part.HairBuzz : p.hair === Hair.Short ? Part.HairShort : Part.HairFull);
  }
  m |= p.hair === Hair.Long ? bit(Part.HairLong) : p.hair === Hair.Bun ? bit(Part.HairBun) : p.hair === Hair.Pony ? bit(Part.HairPony) : 0;
  m |= p.hat === Hat.Cap ? bit(Part.CapCrown) | bit(Part.BrimFront) : p.hat === Hat.CapBack ? bit(Part.CapCrown) | bit(Part.BrimBack) : p.hat === Hat.Beanie ? bit(Part.Beanie) : 0;
  m |= p.top === Top.Jacket ? bit(Part.Jacket) : p.top === Top.Hoodie ? bit(Part.Hood) : 0;
  return m | bit(Part.Phone);
}

/** Integer hash to [0, 1). Bit-exact with Hash01 in the game. */
export function hash01(n: number) {
  let x = n >>> 0;
  x ^= x >>> 16;
  x = Math.imul(x, 0x7feb352d) >>> 0;
  x ^= x >>> 15;
  x = Math.imul(x, 0x846ca68b) >>> 0;
  x ^= x >>> 16;
  return (x >>> 8) / 16777216;
}

const pick = (count: number, u: number) => Math.min(count - 1, Math.floor(u * count));

const HAIR_PICKS = [Hair.Short, Hair.Long, Hair.Bun, Hair.Buzz, Hair.Pony, Hair.Short, Hair.Long];
const TOP_PICKS = [Top.Tee, Top.Tee, Top.Hoodie, Top.Jacket, Top.Tank, Top.Hoodie];
const MOVE_PICKS = [Move.Jump, Move.Sway, Move.Nod, Move.Jump, Move.Nod];

export const ROWS = 12;
export const SIDE_WIDTH = 8.0;
export const RUNWAY_EDGE = 1.65 + 0.7;
export const FRONT_Z = -12.6;
export const ROW_PITCH = 0.95;

/** Who's in at each tier (about 60, 120 and 200 people), thinning toward the back; each a subset of the one above. */
export function inTier(tier: CrowdTier, id: number, depth: number) {
  const keep = tier === "low" ? 0.46 - 0.3 * depth : tier === "medium" ? 0.76 - 0.28 * depth : 1.0;
  return hash01(id * 64 + 99) < keep;
}

/** Everyone, front row first (CrowdModel.Layout). */
export function layout(tier: CrowdTier): Person[] {
  const people: Person[] = [];
  let id = 0;
  for (let row = 0; row < ROWS; row++) {
    const z = FRONT_Z + row * ROW_PITCH + (row > 0 ? hash01(row * 7 + 3) * 0.1 : 0);
    const packed = Math.min(1.0, row / 10.0);
    for (let s = 0; s < 2; s++) {
      const side = s === 0 ? -1 : 1;
      let x = RUNWAY_EDGE + hash01(row * 13 + s * 5 + 1) * 0.3;
      let prevGap = 0.4;
      for (;;) {
        const p = spec(id, 0, 0, 0, 0);
        const w = (2 * HALF_WIDTH * p.build * p.height) / 1.75;
        if (x + w > RUNWAY_EDGE + SIDE_WIDTH) break;
        const r = (k: number) => hash01(id * 64 + k + 5000);
        const gap = 0.05 + packed * 0.24 + (r(1) < 0.06 + packed * 0.14 ? 0.4 : 0);
        const room = Math.max(0, Math.min(prevGap, gap) / 2 - 0.02);
        const pz = z + (r(2) - 0.5) * 0.08;
        if (inTier(tier, id, row / 10.0)) people.push(spec(id, side * (x + w / 2), pz, row / 10.0, room));
        id++;
        prevGap = gap;
        x += w + gap;
      }
    }
  }
  return people;
}

/** What person `id` looks like and how they move (CrowdModel.Spec). */
function spec(id: number, x: number, z: number, depth: number, room: number): Person {
  const R = (k: number) => hash01(id * 64 + k + 1000);
  const turned = R(22) < 0.05;
  const yaw = (R(21) - 0.5) * 0.3 + (turned ? (R(23) < 0.5 ? 1.2 : -1.2) : 0);
  const phoneAt = R(19);
  return {
    id,
    x,
    z,
    yaw,
    height: 1.6 + R(1) * 0.32,
    build: 0.86 + R(2) * 0.36,
    skin: pick(SKINS.length, R(6)),
    hairColor: pick(HAIRS.length, R(7)),
    hair: HAIR_PICKS[pick(HAIR_PICKS.length, R(8))],
    hat: R(9) < 0.22 ? 1 + pick(3, R(10)) : Hat.None,
    top: TOP_PICKS[pick(TOP_PICKS.length, R(11))],
    topColor: pick(TOPS.length, R(12)),
    jacketColor: pick(JACKETS.length, R(13)),
    bottomColor: pick(BOTTOMS.length, R(14)),
    shoe: R(15) < 0.4 ? 1 : 0,
    beanieColor: pick(BEANIES.length, phoneAt),
    belly: R(3) < 0.25 ? pick(16, R(4)) : 0,
    shoulderQ: pick(8, R(5)),
    keen: 0.3 + R(16) * 0.7,
    lag: R(17) * 0.2,
    move: MOVE_PICKS[pick(MOVE_PICKS.length, R(18))],
    phoneAt: turned ? 2 : phoneAt,
    fistAt: turned ? 2 : R(20),
    depth,
    room,
    turned,
  };
}

/** C#'s Math.Round (halves to even). */
function roundEven(v: number) {
  const f = Math.floor(v);
  const d = v - f;
  return d > 0.5 ? f + 1 : d < 0.5 ? f : f % 2 === 0 ? f : f + 1;
}
const q = (v: number, max: number) => Math.min(max, Math.max(0, roundEven(v * max)));

/** The four exact integers of per-instance data the shader decodes (CrowdModel.Pack). */
export function pack(p: Person): [number, number, number, number] {
  const x = p.skin | (p.hairColor << 3) | (p.topColor << 6) | (p.jacketColor << 10) | (p.bottomColor << 12) | (p.shoe << 15) | (p.beanieColor << 16);
  const y = maskOf(p) | (p.move << 13) | (p.top << 15) | (p.belly << 17);
  const z = q(p.keen, 63) | (q(p.lag / 0.2, 31) << 6) | (q(p.phoneAt, 63) << 11) | (q(p.fistAt, 63) << 17);
  const w = q(p.depth, 127) | (Math.min(63, Math.floor(p.room / 0.005)) << 7) | (p.shoulderQ << 13);
  return [x, y, z, w];
}

/* ---------- Math (row vectors, like System.Numerics) ---------- */

type V3 = [number, number, number];
type M4 = number[]; // 16, row-major; v' = v * M

const ident = (): M4 => [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
function mul(a: M4, b: M4): M4 {
  const o = new Array(16).fill(0);
  for (let i = 0; i < 4; i++) for (let j = 0; j < 4; j++) for (let k = 0; k < 4; k++) o[i * 4 + j] += a[i * 4 + k] * b[k * 4 + j];
  return o;
}
const translation = (x: number, y: number, z: number): M4 => [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, x, y, z, 1];
const scaling = (x: number, y: number, z: number): M4 => [x, 0, 0, 0, 0, y, 0, 0, 0, 0, z, 0, 0, 0, 0, 1];
const rotX = (a: number): M4 => {
  const c = Math.cos(a), s = Math.sin(a);
  return [1, 0, 0, 0, 0, c, s, 0, 0, -s, c, 0, 0, 0, 0, 1];
};
const rotY = (a: number): M4 => {
  const c = Math.cos(a), s = Math.sin(a);
  return [c, 0, -s, 0, 0, 1, 0, 0, s, 0, c, 0, 0, 0, 0, 1];
};
const rotZ = (a: number): M4 => {
  const c = Math.cos(a), s = Math.sin(a);
  return [c, s, 0, 0, -s, c, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1];
};
function axisAngle(ax: V3, a: number): M4 {
  const [x, y, z] = ax;
  const c = Math.cos(a), s = Math.sin(a), t = 1 - c;
  // System.Numerics CreateFromAxisAngle (row-vector form).
  return [
    t * x * x + c, t * x * y + s * z, t * x * z - s * y, 0,
    t * x * y - s * z, t * y * y + c, t * y * z + s * x, 0,
    t * x * z + s * y, t * y * z - s * x, t * z * z + c, 0,
    0, 0, 0, 1,
  ];
}
const transform = (v: V3, m: M4): V3 => [
  v[0] * m[0] + v[1] * m[4] + v[2] * m[8] + m[12],
  v[0] * m[1] + v[1] * m[5] + v[2] * m[9] + m[13],
  v[0] * m[2] + v[1] * m[6] + v[2] * m[10] + m[14],
];
const transformNormal = (v: V3, m: M4): V3 => [
  v[0] * m[0] + v[1] * m[4] + v[2] * m[8],
  v[0] * m[1] + v[1] * m[5] + v[2] * m[9],
  v[0] * m[2] + v[1] * m[6] + v[2] * m[10],
];
/** transpose(inverse(m)) of the 3x3 part: for normals. */
function normalMatrix(m: M4): M4 {
  const [a, b, c, , d, e, f, , g, h, i] = m;
  const A = e * i - f * h, B = -(d * i - f * g), C = d * h - e * g;
  const det = a * A + b * B + c * C;
  const inv = [
    A / det, -(b * i - c * h) / det, (b * f - c * e) / det,
    B / det, (a * i - c * g) / det, -(a * f - c * d) / det,
    C / det, -(a * h - b * g) / det, (a * e - b * d) / det,
  ];
  return [inv[0], inv[3], inv[6], 0, inv[1], inv[4], inv[7], 0, inv[2], inv[5], inv[8], 0, 0, 0, 0, 1];
}
const add = (a: V3, b: V3): V3 => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
const sub = (a: V3, b: V3): V3 => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const scale = (a: V3, k: number): V3 => [a[0] * k, a[1] * k, a[2] * k];
const dot = (a: V3, b: V3) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const len = (a: V3) => Math.sqrt(dot(a, a));
const norm = (a: V3): V3 => scale(a, 1 / (len(a) || 1));
const cross = (a: V3, b: V3): V3 => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];

function fromUp(d: V3): M4 {
  const dir = norm(d);
  const axis = cross([0, 1, 0], dir);
  const c = Math.min(1, Math.max(-1, dir[1]));
  if (dot(axis, axis) < 1e-10) return c > 0 ? ident() : rotX(Math.PI);
  return axisAngle(norm(axis), Math.acos(c));
}

const xf = (x: number, y: number, z: number, sx = 1, sy = 1, sz = 1, rx = 0) => mul(mul(scaling(sx, sy, sz), rotX(rx)), translation(x, y, z));

/* ---------- Meshes ---------- */

/** One mesh with per-vertex slot, part, rig, forearm (bytes) and deform (belly, shoulder). */
export class Mesh {
  positions: number[] = [];
  normals: number[] = [];
  attrs: number[] = [];
  deform: number[] = [];
  indices: number[] = [];
  private slot = 0;
  private part = ALWAYS;
  private rig = 0;
  private forearm = 0;
  private deformFn: ((p: V3) => [number, number]) | null = null;

  get triangles() {
    return this.indices.length / 3;
  }
  get vertexCount() {
    return this.positions.length / 3;
  }

  with(slot: number, part: number | null = null, rig = 0, forearm = false, deform: ((p: V3) => [number, number]) | null = null) {
    this.slot = slot;
    this.part = part ?? ALWAYS;
    this.rig = rig;
    // 255: read normalized as 1.0, like the game's COLOR.a (the shader bends the forearm when it's over 0.5).
    this.forearm = forearm ? 255 : 0;
    this.deformFn = deform;
    return this;
  }

  private vert(p: V3, n: V3) {
    this.positions.push(...p);
    this.normals.push(...norm(n));
    this.attrs.push(this.slot, this.part, this.rig, this.forearm);
    this.deform.push(...(this.deformFn ? this.deformFn(p) : [0, 0]));
    return this.vertexCount - 1;
  }

  lathe(profile: [number, number][], seg: number, m: M4, phiStart = 0, phiLength = Math.PI * 2) {
    const nm = normalMatrix(m);
    const start = this.vertexCount;
    const closed = phiLength >= Math.PI * 2 - 1e-4;
    const cols = closed ? seg : seg + 1;
    for (let j = 0; j < profile.length; j++) {
      const a = profile[Math.max(0, j - 1)];
      const b = profile[Math.min(profile.length - 1, j + 1)];
      const dr = b[0] - a[0];
      const dy = b[1] - a[1];
      for (let i = 0; i < cols; i++) {
        const phi = phiStart + (phiLength * i) / seg;
        const s = Math.sin(phi), c = Math.cos(phi);
        const p: V3 = [profile[j][0] * s, profile[j][1], profile[j][0] * c];
        let n: V3 = [dy * s, -dr, dy * c];
        if (dot(n, n) < 1e-12) n = [0, profile[j][1] > 1 ? 1 : -1, 0];
        this.vert(transform(p, m), transformNormal(n, nm));
      }
    }
    for (let j = 0; j < profile.length - 1; j++) {
      for (let i = 0; i < seg; i++) {
        const i1 = closed ? (i + 1) % seg : i + 1;
        const a = start + j * cols + i;
        const b = start + j * cols + i1;
        const c = start + (j + 1) * cols + i;
        const d = start + (j + 1) * cols + i1;
        this.indices.push(a, b, c, b, d, c);
      }
    }
  }

  sphere(r: number, seg: number, rings: number, m: M4, top = 1) {
    const profile: [number, number][] = [];
    for (let j = 0; j <= rings; j++) {
      const theta = (Math.PI * top * (rings - j)) / rings;
      profile.push([r * Math.sin(theta), r * Math.cos(theta)]);
    }
    profile[rings][0] = 0;
    if (top >= 1) profile[0][0] = 0;
    this.lathe(profile, seg, m);
  }

  limb(a: V3, b: V3, ra: number, rb: number, seg: number, t?: number, rm?: number) {
    const d = sub(b, a);
    const l = len(d);
    const profile: [number, number][] = t === undefined ? [[ra, 0], [rb, l]] : [[ra, 0], [rm!, l * t], [rb, l]];
    this.lathe(profile, seg, mul(fromUp(d), translation(...a)));
  }

  drum(a: V3, b: V3, r: number, seg: number) {
    const d = sub(b, a);
    const l = len(d);
    this.lathe([[0.0001, 0], [r, 0], [r, l], [0.0001, l]], seg, mul(fromUp(d), translation(...a)));
  }

  box(size: V3, m: M4) {
    const nm = normalMatrix(m);
    const h = scale(size, 0.5);
    const axes: V3[] = [[1, 0, 0], [-1, 0, 0], [0, 1, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1]];
    for (const n of axes) {
      const u: V3 = Math.abs(n[1]) > 0.5 ? [1, 0, 0] : [0, 1, 0];
      const v = cross(n, u);
      const start = this.vertexCount;
      for (const [su, sv] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) {
        const p = add(add(n, scale(u, su)), scale(v, sv));
        this.vert(transform([p[0] * h[0], p[1] * h[1], p[2] * h[2]], m), transformNormal(n, nm));
      }
      this.indices.push(start, start + 1, start + 2, start, start + 2, start + 3);
    }
  }

  quad(w: number, h: number, m: M4) {
    const nm = normalMatrix(m);
    const start = this.vertexCount;
    for (const [sx, sy] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) this.vert(transform([(sx * w) / 2, (sy * h) / 2, 0], m), transformNormal([0, 0, 1], nm));
    this.indices.push(start, start + 1, start + 2, start, start + 2, start + 3);
  }
}

/** One person with every optional part, facing -Z (CrowdModel.BuildFigure). */
export function buildFigure(): Mesh {
  const seg = 6;
  const m = new Mesh();
  for (const x of [-1, 1]) {
    m.with(Slot.Bottom).limb([x * 0.088, 0.07, 0], [x * 0.1, HIP_Y, 0], 0.052, 0.078, seg, (KNEE_Y - 0.07) / (HIP_Y - 0.07), 0.06);
    m.with(Slot.Shoe).box([0.1, 0.07, 0.24], xf(x * 0.09, 0.035, -0.045));
  }
  m.with(Slot.Bottom).sphere(0.168, seg, 4, xf(0, 0.88, 0, 1, 0.62, 0.72));

  const near = (a: number, b: number) => Math.abs(a - b) < 0.005;
  const torsoDeform = (p: V3): [number, number] =>
    near(p[1], 0.98) ? [0.04, 0] : near(p[1], 1.12) ? [0.025, 0] : near(p[1], 1.365) ? [0, 0.5] : near(p[1], 1.43) ? [0, 0.38] : [0, 0];
  const torso: [number, number][] = [[0.152, 0.84], [0.148, 0.98], [0.156, 1.12], [0.172, 1.26], [BASE_SW * 0.5, 1.365], [BASE_SW * 0.38, 1.43], [0.075, 1.465], [0.001, 1.47]];
  m.with(Slot.Top, null, Rig.Body, false, torsoDeform).lathe(torso, seg + 4, xf(0, 0, 0, 1, 1, 0.62));

  const jacketDeform = (p: V3): [number, number] => (near(p[1], 1.0) ? [0.04, 0] : near(p[1], 1.37) ? [0, 0.52] : near(p[1], 1.44) ? [0, 0.4] : [0, 0]);
  const jacket: [number, number][] = [[0.19, 0.86], [0.175, 1.0], [0.18, 1.2], [BASE_SW * 0.52, 1.37], [BASE_SW * 0.4, 1.44], [0.11, 1.47]];
  m.with(Slot.Jacket, Part.Jacket, Rig.Body, false, jacketDeform).lathe(jacket, seg + 4, xf(0, 0, 0, 1, 1, 0.68), Math.PI * 0.62, Math.PI * 1.76);
  m.with(Slot.Top, Part.Hood).sphere(0.12, seg, 4, xf(0, 1.47, 0.085, 1.35, 0.72, 0.95));
  m.with(Slot.Skin).limb([0, 1.42, 0], [0, 1.56, 0.005], 0.052, 0.046, seg);

  const hr = 0.112;
  m.with(Slot.Skin, null, Rig.Head).sphere(hr, seg + 4, seg, xf(0, 0.1, 0, 0.92, 1.08, 1));
  const cap = (slot: number, part: number, r: number, top: number, y: number, z: number, sy = 1.05) =>
    m.with(slot, part, Rig.Head).sphere(r, seg + 4, 3, xf(0, y, z, 0.96, sy, 1.06), top);
  cap(Slot.Hair, Part.HairBuzz, hr * 1.012, 0.5, 0.105, 0.004);
  cap(Slot.Hair, Part.HairShort, hr * 1.07, 0.58, 0.112, 0.012);
  cap(Slot.Hair, Part.HairFull, hr * 1.07, 0.66, 0.112, 0.012);
  m.with(Slot.Hair, Part.HairLong, Rig.Head).limb([0, 0.11, 0.045], [0, -0.13, 0.075], hr * 0.95, hr * 0.78, seg);
  m.with(Slot.Hair, Part.HairBun, Rig.Head).sphere(0.052, seg, 4, xf(0, 0.235, 0.05));
  m.with(Slot.Hair, Part.HairPony, Rig.Head).limb([0, 0.13, 0.105], [0, -0.07, 0.15], 0.034, 0.018, seg);
  cap(Slot.CapCrown, Part.CapCrown, hr * 1.1, 0.5, 0.13, 0, 0.9);
  m.with(Slot.Brim, Part.BrimFront, Rig.Head).box([0.19, 0.014, 0.12], xf(0, 0.135, -0.13));
  m.with(Slot.Brim, Part.BrimBack, Rig.Head).box([0.19, 0.014, 0.12], xf(0, 0.135, 0.13));
  cap(Slot.Beanie, Part.Beanie, hr * 1.13, 0.6, 0.12, 0.005, 1.2);

  for (const rig of [Rig.LeftArm, Rig.RightArm]) {
    m.with(Slot.SleeveUpper, null, rig).limb([0, 0.01, 0], [0, -0.13, 0], 0.062, 0.058, seg);
    m.with(Slot.SleeveLower, null, rig).limb([0, -0.13, 0], [0, ELBOW_Y, 0], 0.05, 0.046, seg);
    m.with(Slot.SleeveLower, null, rig).sphere(0.047, seg, 3, xf(0, ELBOW_Y, 0));
    m.with(Slot.SleeveLower, null, rig, true).limb([0, ELBOW_Y, 0], [0, ELBOW_Y - FOREARM_LEN, 0], 0.046, 0.036, seg);
    m.with(Slot.Skin, null, rig, true).sphere(0.043, seg, 3, xf(0, ELBOW_Y - FOREARM_LEN - 0.035, 0, 1, 1.15, 0.9));
  }

  const elbow: V3 = [0, ELBOW_Y, 0];
  const dir: V3 = [0, -Math.cos(PHONE_BEND), -Math.sin(PHONE_BEND)];
  const hand = add(elbow, scale(dir, FOREARM_LEN + 0.035));
  const phoneXf = mul(rotX(-0.5), translation(...add(hand, [0, 0.07, 0.01])));
  const unbend = mul(mul(translation(...scale(elbow, -1)), rotX(-PHONE_BEND)), translation(...elbow));
  m.with(Slot.Phone, Part.Phone, Rig.RightArm, true).box([0.075, 0.15, 0.012], mul(phoneXf, unbend));
  m.with(Slot.Screen, Part.Phone, Rig.RightArm, true).quad(0.065, 0.135, mul(mul(translation(0, 0, 0.007), phoneXf), unbend));
  return m;
}

/* ---------- The band (BandModel.cs) ---------- */

export const Role = { Guitar: 0, Bass: 1, Drums: 2, Singer: 3, Props: 4 } as const;
const SLOT_GUITAR_BODY = 13, SLOT_NECK = 14, SLOT_METAL = 15, SLOT_SHELL = 16, SLOT_HEAD = 17, SLOT_STICK = 18, SLOT_RISER = 19, SLOT_GRILLE = 20;
const PART_GUITAR = 13, PART_STICKS = 14;
const RIG_PROPS = 4;
export const NECK_ANGLE = 0.45;
export const RISER_H = 0.9;
export const BAND_SCALE = 1.15;

export type Member = { role: number; pos: V3; yaw: number; look: Person; riser: number };

export function bandMembers(deckY: number): Member[] {
  const P = (id: number, h: number, build: number, skin: number, hairC: number, hair: number, hat: number, top: number, topC: number, jacketC: number, bottomC: number, shoe: number, sq: number): Person => ({
    id, x: 0, z: 0, yaw: 0, height: h, build, skin, hairColor: hairC, hair, hat, top, topColor: topC, jacketColor: jacketC, bottomColor: bottomC, shoe,
    beanieColor: 1, belly: 2, shoulderQ: sq, keen: 1, lag: 0, move: Move.Nod, phoneAt: 2, fistAt: 2, depth: 0, room: 0.3, turned: false,
  });
  const f = Math.fround;
  return [
    { role: Role.Guitar, pos: [-5.2, f(deckY + 0.6), -17.6], yaw: Math.PI + 0.35, look: P(9001, 1.86, 0.95, 1, 0, Hair.Long, Hat.None, Top.Tank, 0, 0, 5, 0, 4), riser: 0.6 },
    { role: Role.Singer, pos: [-2.65, f(deckY + 0.5), -16.3], yaw: Math.PI + 0.12, look: P(9002, 1.78, 0.98, 4, 1, Hair.Short, Hat.None, Top.Jacket, 7, 0, 1, 1, 5), riser: 0.5 },
    { role: Role.Bass, pos: [4.9, f(deckY + 0.6), -17.9], yaw: Math.PI - 0.3, look: P(9003, 1.9, 1.05, 3, 6, Hair.Short, Hat.Beanie, Top.Hoodie, 1, 0, 1, 0, 6), riser: 0.6 },
    { role: Role.Drums, pos: [0, f(deckY + RISER_H), -26.0], yaw: Math.PI, look: P(9004, 1.82, 1.1, 2, 0, Hair.Buzz, Hat.CapBack, Top.Tee, 9, 0, 5, 0, 7), riser: RISER_H },
  ];
}

export function packMember(m: Member, index: number): [number, number, number, number] {
  const [x, y, , w] = pack(m.look);
  return [x, y, m.role | (index << 3), w];
}

/** A crowd figure with a guitar (also the bass) and drumsticks. */
export function buildMember(): Mesh {
  const m = buildFigure();
  const seg = 6;
  const u: V3 = [-Math.cos(NECK_ANGLE), Math.sin(NECK_ANGLE), 0];
  const o: V3 = [0.08, 0.96, -0.17];
  const tilt = rotZ(-NECK_ANGLE);
  const at = (p: V3) => mul(tilt, translation(...p));
  m.with(SLOT_GUITAR_BODY, PART_GUITAR).sphere(0.17, seg + 2, 4, mul(scaling(1, 1, 0.3), at(sub(o, scale(u, 0.05)))));
  m.with(SLOT_GUITAR_BODY, PART_GUITAR).sphere(0.125, seg + 2, 4, mul(scaling(1, 1, 0.3), at(add(o, scale(u, 0.13)))));
  const along = (p: V3): [number, number] => [Math.min(1, Math.max(0, (dot(sub(p, o), u) - 0.22) / 0.6)), 0];
  m.with(SLOT_NECK, PART_GUITAR, Rig.Body, false, along).box([0.6, 0.05, 0.03], at(add(add(o, scale(u, 0.52)), [0, 0, -0.01])));
  m.with(SLOT_NECK, PART_GUITAR, Rig.Body, false, along).box([0.14, 0.075, 0.035], at(add(add(o, scale(u, 0.88)), [0, 0, -0.01])));
  for (const rig of [Rig.LeftArm, Rig.RightArm]) {
    const side = rig === Rig.LeftArm ? -1 : 1;
    const d = norm([0.241 * side, -0.945, 0.22]);
    const hand: V3 = [0, ELBOW_Y - FOREARM_LEN - 0.035, 0];
    m.with(SLOT_STICK, PART_STICKS, rig, true).limb(sub(hand, scale(d, 0.04)), add(hand, scale(d, 0.4)), 0.012, 0.009, 4);
  }
  return m;
}

/** The riser, drum kit, mic stand and amps, in world space (BandModel.BuildProps). */
export function buildProps(deckY: number): Mesh {
  const m = new Mesh();
  const seg = 10;
  for (const b of bandMembers(deckY)) {
    const [sx, sy, sz] = scaleOf(b.look).map((v) => v * BAND_SCALE);
    const w = mul(mul(scaling(sx, sy, sz), rotY(b.yaw)), translation(...b.pos));
    const W = (x: number, y: number, z: number) => transform([x, y, z], w);
    const [rw, rd] = b.role === Role.Drums ? [3.4, 2.6] : b.role === Role.Singer ? [1.3, 1.1] : [1.7, 1.4];
    m.with(SLOT_RISER, null, RIG_PROPS).box([rw, b.riser, rd], translation(b.pos[0], deckY + b.riser / 2, b.pos[2]));
    if (b.role === Role.Drums) {
      m.with(SLOT_SHELL, null, RIG_PROPS).drum(W(0, 0.27, -0.82), W(0, 0.27, -1.14), 0.27, seg);
      m.with(SLOT_HEAD, null, RIG_PROPS).drum(W(0, 0.27, -1.14), W(0, 0.27, -1.15), 0.25, seg);
      for (const [x, z, r, h] of [[-0.22, -0.62, 0.16, 0.14], [0.26, -0.6, 0.18, 0.3], [0, -0.86, 0.13, 0.12]]) {
        const top = z === -0.86 ? 0.68 : 0.4;
        m.with(SLOT_SHELL, null, RIG_PROPS).drum(W(x, top - h, z), W(x, top, z), r, seg);
        m.with(SLOT_HEAD, null, RIG_PROPS).drum(W(x, top, z), W(x, top + 0.008, z), r * 0.96, seg);
        if (z !== -0.86) m.with(SLOT_METAL, null, RIG_PROPS).limb(W(x, 0, z), W(x, top - h, z), 0.012, 0.012, 4);
      }
      for (const [x, y, z, r] of [[-0.55, 0.82, -0.52, 0.17], [-0.48, 1.22, -0.95, 0.23], [0.58, 1.02, -0.82, 0.25]]) {
        m.with(SLOT_METAL, null, RIG_PROPS).limb(W(x, 0, z), W(x, y, z), 0.012, 0.012, 4);
        m.with(SLOT_METAL, null, RIG_PROPS).lathe([[0.0001, 0.025], [r * 0.2, 0.02], [r, 0]], seg, mul(rotX(x < 0 ? 0.12 : -0.12), translation(...W(x, y, z))));
      }
    } else if (b.role === Role.Singer) {
      m.with(SLOT_METAL, null, RIG_PROPS).drum(W(0, 0, -0.36), W(0, 0.02, -0.36), 0.13, seg);
      m.with(SLOT_METAL, null, RIG_PROPS).limb(W(0, 0.02, -0.36), W(0, 1.4, -0.3), 0.012, 0.012, 4);
      m.with(SLOT_METAL, null, RIG_PROPS).limb(W(0, 1.4, -0.3), W(0, 1.5, -0.22), 0.01, 0.01, 4);
      m.with(SLOT_RISER, null, RIG_PROPS).limb(W(0, 1.5, -0.22), W(0, 1.53, -0.17), 0.02, 0.024, 6);
    } else {
      const a = mul(rotY(b.yaw), translation(...add([b.pos[0], deckY, b.pos[2]], transform([0, 0, 1.3], rotY(b.yaw)))));
      m.with(SLOT_RISER, null, RIG_PROPS).box([0.9, 1.0, 0.45], mul(translation(0, 0.5, 0), a));
      m.with(SLOT_RISER, null, RIG_PROPS).box([0.9, 0.32, 0.4], mul(translation(0, 1.17, 0), a));
      m.with(SLOT_GRILLE, null, RIG_PROPS).quad(0.8, 0.9, mul(mul(rotY(Math.PI), translation(0, 0.5, -0.228)), a));
    }
  }
  return m;
}
