import type { ReactNode } from "react";
import type { Product } from "@/lib/shop";
import { laneColors, lanes } from "@/lib/site";

/*
 * Our own low-poly drawings of each shop product, shown behind a card's text so shoppers can see what
 * they'd be clicking into. Hand-built shapes (never traced from a store photo), faceted and lit from the
 * top left like gems on the stage, on the site's night backdrop. No maker logos or wordmarks.
 *
 * Every drawing shares one 400×300 frame and sits the way a store photo would show it: a guitar whole,
 * body low on the right, neck rising to the upper left. That leaves the bottom left for the card's text,
 * set over a scrim.
 */

type Pt = readonly [number, number];

const W = 400;
const H = 300;

// ---------------------------------------------------------------- color

function rgb(c: string): [number, number, number] {
  const n = parseInt(c.slice(1), 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255];
}

function mix(a: string, b: string, t: number) {
  const x = rgb(a);
  const y = rgb(b);
  const v = x.map((ch, i) => Math.round(ch + (y[i] - ch) * Math.min(1, Math.max(0, t))));
  return `#${v.map((ch) => ch.toString(16).padStart(2, "0")).join("")}`;
}

/** Lit (k > 0, toward a warm white) or shadowed (k < 0, toward black). */
function shade(c: string, k: number) {
  return k >= 0 ? mix(c, "#fff1d8", k * 0.36) : mix(c, "#000000", -k * 0.55);
}

/** A stable pseudo-random number in [-1, 1], so server and client draw the same facets. */
function noise(seed: string, i: number) {
  let h = 2166136261 ^ i;
  for (let j = 0; j < seed.length; j++) h = Math.imul(h ^ seed.charCodeAt(j), 16777619);
  h = Math.imul(h ^ (h >>> 13), 0x5bd1e995);
  return (((h ^ (h >>> 15)) >>> 0) / 0xffffffff) * 2 - 1;
}

// ---------------------------------------------------------------- shapes

const pts = (p: readonly Pt[]) => p.map(([x, y]) => `${x.toFixed(1)},${y.toFixed(1)}`).join(" ");

const rect = (x: number, y: number, w: number, h: number): Pt[] => [
  [x, y],
  [x + w, y],
  [x + w, y + h],
  [x, y + h],
];

/** A rectangle with its corners cut: the low-poly stand-in for a rounded one. */
const chamfer = (x: number, y: number, w: number, h: number, c: number): Pt[] => [
  [x + c, y],
  [x + w - c, y],
  [x + w, y + c],
  [x + w, y + h - c],
  [x + w - c, y + h],
  [x + c, y + h],
  [x, y + h - c],
  [x, y + c],
];

const ngon = (cx: number, cy: number, rx: number, n: number, ry = rx, rot = 0): Pt[] =>
  Array.from({ length: n }, (_, i) => {
    const a = rot + (i / n) * Math.PI * 2;
    return [cx + Math.cos(a) * rx, cy + Math.sin(a) * ry] as Pt;
  });

// ---------------------------------------------------------------- faceting

type PartOptions = {
  /** How far in the bevel ring sits (1 = no bevel). */
  inset?: number;
  /** How strongly the light shapes it. */
  gloss?: number;
  /** Outline color; defaults to a darker shade of the fill. */
  edge?: string;
  edgeWidth?: number;
  opacity?: number;
  /** A warm rim light along the edges facing the light, so dark parts stand off the night backdrop. */
  rim?: boolean;
};

/**
 * Builds one drawing out of faceted parts. Each part is a polygon split into a bevel ring and a fan of
 * triangles, each shaded by which way it faces the light. `angle` is how far the drawing will be turned,
 * so the light stays at the top left of the card whatever the product's tilt.
 */
class Kit {
  private n = 0;
  readonly nodes: ReactNode[] = [];
  private light: Pt;

  constructor(
    private id: string,
    angle = 0,
  ) {
    const a = (-angle * Math.PI) / 180;
    const [lx, ly] = [-0.5, -0.866];
    this.light = [lx * Math.cos(a) - ly * Math.sin(a), lx * Math.sin(a) + ly * Math.cos(a)];
  }

  part(outline: readonly Pt[], color: string, o: PartOptions = {}) {
    const { inset = 0.6, gloss = 1, edgeWidth = 0.8, opacity = 1 } = o;
    const key = `${this.id}-${this.n++}`;
    const cx = outline.reduce((s, p) => s + p[0], 0) / outline.length;
    const cy = outline.reduce((s, p) => s + p[1], 0) / outline.length;
    const inner = outline.map(([x, y]) => [cx + (x - cx) * inset, cy + (y - cy) * inset] as Pt);
    const tris: [Pt[], string][] = [];
    const rims: [Pt, Pt, number][] = [];
    const count = outline.length;
    for (let i = 0; i < count; i++) {
      const a = outline[i];
      const b = outline[(i + 1) % count];
      const a2 = inner[i];
      const b2 = inner[(i + 1) % count];
      let nx = b[1] - a[1];
      let ny = -(b[0] - a[0]);
      const len = Math.hypot(nx, ny) || 1;
      nx /= len;
      ny /= len;
      if (nx * ((a[0] + b[0]) / 2 - cx) + ny * ((a[1] + b[1]) / 2 - cy) < 0) {
        nx = -nx;
        ny = -ny;
      }
      const k = (nx * this.light[0] + ny * this.light[1]) * gloss;
      const j = noise(key, i) * 0.08;
      if (o.rim && k > 0.15) rims.push([a, b, Math.min(1, k)]);
      tris.push([[a, b, b2], shade(color, k * 0.9 + j)]);
      tris.push([[a, b2, a2], shade(color, k * 0.65 + j * 0.5)]);
      tris.push([[[cx, cy], a2, b2], shade(color, k * 0.16 + noise(key, i + 99) * 0.07 + 0.04 * gloss)]);
    }
    this.nodes.push(
      <g key={key} opacity={opacity}>
        <clipPath id={`${key}c`}>
          <polygon points={pts(outline)} />
        </clipPath>
        <g clipPath={`url(#${key}c)`}>
          {tris.map(([t, fill], i) => (
            <polygon key={i} points={pts(t)} fill={fill} stroke={fill} strokeWidth={0.6} strokeLinejoin="round" />
          ))}
        </g>
        {edgeWidth > 0 && (
          <polygon
            points={pts(outline)}
            fill="none"
            stroke={o.edge ?? shade(color, -0.6)}
            strokeWidth={edgeWidth}
            strokeLinejoin="round"
          />
        )}
        {rims.map(([a, b, t], i) => (
          <line
            key={`r${i}`}
            x1={a[0]}
            y1={a[1]}
            x2={b[0]}
            y2={b[1]}
            stroke="#ffc98a"
            strokeOpacity={t * 0.7}
            strokeWidth={1.3}
            strokeLinecap="round"
          />
        ))}
      </g>,
    );
    return this;
  }

  raw(node: ReactNode) {
    this.nodes.push(<g key={`${this.id}-${this.n++}`}>{node}</g>);
    return this;
  }
}

// ---------------------------------------------------------------- guitars
//
// Guitars are drawn lying flat, headstock to the left, body to the right, strings along y = 0. The nut
// is at x = 0, the neck meets the body near x = 160, the body ends near x = 320.

type Head = "gibson" | "strat" | "riff";
type Frets = "color" | "marked";

type GuitarSpec = {
  body: Pt[];
  color: string;
  head: Head;
  neck?: string;
  board?: string;
  frets?: Frets;
  guard?: { pts: Pt[]; color: string };
  /** Cream edge binding (Les Paul). */
  binding?: string;
  strum?: { x: number; color: string };
  knobs?: Pt[];
  hardware?: string;
  whammy?: boolean;
  /** Five small buttons up by the body (Riffmaster). */
  solo?: boolean;
  extra?: (k: Kit) => void;
};

const fretColors = laneColors;

const heads: Record<Head, Pt[]> = {
  // Open-book headstock, three tuners a side.
  gibson: [
    [2, -9],
    [-8, -15],
    [-46, -20],
    [-56, -15],
    [-51, -5],
    [-55, 0],
    [-51, 5],
    [-56, 15],
    [-46, 20],
    [-8, 15],
    [2, 9],
  ],
  // Six in a line along the top.
  strat: [
    [2, -9],
    [-10, -17],
    [-30, -21],
    [-52, -18],
    [-64, -10],
    [-62, -2],
    [-40, 2],
    [-14, 9],
    [2, 9],
  ],
  // Angular and swept back.
  riff: [
    [2, -9],
    [-12, -19],
    [-54, -24],
    [-62, -13],
    [-46, 4],
    [-12, 10],
    [2, 9],
  ],
};

/** Controllers mostly have plain headstocks; CRKD's Gibsons carry three tuners a side. */
function tuners(head: Head): Pt[] {
  return head === "gibson" ? [-16, -28, -40].flatMap((x) => [[x, -21] as Pt, [x, 21] as Pt]) : [];
}

/** Neck, fretboard, headstock and fret buttons: shared by the guitars and the spare neck. */
function drawNeck(k: Kit, s: { head: Head; neck: string; board: string; frets: Frets; hardware: string; to?: number }) {
  const to = s.to ?? 172;
  for (const [x, y] of tuners(s.head)) k.part(ngon(x, y, 3.4, 6), s.hardware, { inset: 0.4, edgeWidth: 0.5 });
  k.part(heads[s.head], s.neck, { inset: 0.55, rim: true });
  k.part(
    [
      [-1, -9.5],
      [to, -11],
      [to, 11],
      [-1, 9.5],
    ],
    s.neck,
    { inset: 0.7, gloss: 0.6 },
  );
  k.part(
    [
      [0, -8],
      [to, -9.5],
      [to, 9.5],
      [0, 8],
    ],
    s.board,
    { inset: 0.75, gloss: 0.4, edgeWidth: 0.4 },
  );
  // The nut.
  k.part(rect(-1.5, -8.5, 3, 17), "#e8e2d4", { inset: 0.5, edgeWidth: 0 });
  fretColors.forEach((c, i) => {
    const x = 6 + i * 12;
    if (s.frets === "color") {
      k.part(chamfer(x, -7, 10, 14, 1.6), c, { inset: 0.55, gloss: 1.2, edgeWidth: 0.6 });
    } else {
      k.part(chamfer(x, -7, 10, 14, 1.6), s.board === "#111114" ? "#26262c" : shade(s.board, 0.2), {
        inset: 0.55,
        gloss: 1.1,
        edgeWidth: 0.6,
      });
      k.part(rect(x + 1, -7.4, 8, 2.2), c, { inset: 0.6, gloss: 0.4, edgeWidth: 0 });
    }
  });
}

function drawGuitar(k: Kit, s: GuitarSpec) {
  const hardware = s.hardware ?? "#c9ccd4";
  // Body first so the neck sits on it.
  k.part(s.body, s.color, { inset: 0.74, gloss: 1, rim: !s.binding, edge: s.binding, edgeWidth: s.binding ? 2.2 : 0.9 });
  s.extra?.(k);
  if (s.guard) k.part(s.guard.pts, s.guard.color, { inset: 0.7, gloss: 0.8 });
  drawNeck(k, {
    head: s.head,
    neck: s.neck ?? s.color,
    board: s.board ?? "#111114",
    frets: s.frets ?? "color",
    hardware,
  });
  if (s.solo) {
    fretColors.forEach((c, i) => {
      const x = 108 + i * 10;
      k.part(chamfer(x, -6, 8, 12, 1.4), "#222228", { inset: 0.55, edgeWidth: 0.5 });
      k.part(rect(x + 1, -6.3, 6, 1.6), c, { inset: 0.6, edgeWidth: 0 });
    });
  }
  if (s.strum) {
    const x = s.strum.x;
    // The strum bar lies along the strings, a long rocker in a slot in the middle of the body, flicked
    // up and down across them.
    k.part(chamfer(x - 35, -9.5, 70, 19, 6), "#08080b", { inset: 0.75, gloss: 0.6 });
    k.part(chamfer(x - 31, -6, 62, 12, 5), s.strum.color, { inset: 0.55, gloss: 1.4 });
  }
  for (const [x, y] of s.knobs ?? []) k.part(ngon(x, y, 5.5, 7), hardware, { inset: 0.45, gloss: 1.3, edgeWidth: 0.6 });
  if (s.whammy) {
    // The whammy rises from behind the strum bar, toward the tail, and swings out toward the player.
    const x = (s.strum?.x ?? 236) + 44;
    k.raw(
      <polyline
        points={pts([
          [x, 12],
          [x + 10, 34],
          [x + 6, 62],
        ])}
        fill="none"
        stroke={hardware}
        strokeWidth={3.2}
        strokeLinecap="round"
        strokeLinejoin="round"
      />,
    );
    k.part(ngon(x, 12, 4.5, 7), hardware, { inset: 0.4, gloss: 1.3, edgeWidth: 0.5 });
  }
}

const bodies = {
  // Single cut: a round shoulder on top, one horn at the bottom.
  lesPaul: [
    [166, -11],
    [168, -36],
    [182, -56],
    [206, -64],
    [232, -60],
    [250, -53],
    [272, -60],
    [298, -57],
    [316, -40],
    [323, -12],
    [321, 18],
    [311, 45],
    [291, 63],
    [262, 69],
    [234, 63],
    [216, 57],
    [198, 60],
    [178, 57],
    [161, 47],
    [154, 34],
    [166, 26],
    [170, 13],
  ] as Pt[],
  // Two pointed horns, a thin body with a slim waist.
  sg: [
    [166, -11],
    [152, -24],
    [138, -42],
    [137, -50],
    [152, -48],
    [174, -40],
    [204, -48],
    [242, -53],
    [276, -49],
    [300, -33],
    [309, -8],
    [307, 18],
    [298, 40],
    [276, 53],
    [242, 56],
    [204, 50],
    [176, 42],
    [152, 49],
    [137, 47],
    [140, 33],
    [154, 20],
    [166, 11],
  ] as Pt[],
  // Two round horns, the top one longer: the classic double cut.
  strat: [
    [166, -11],
    [152, -22],
    [134, -38],
    [130, -48],
    [140, -55],
    [164, -56],
    [188, -51],
    [208, -45],
    [228, -52],
    [258, -61],
    [287, -55],
    [304, -37],
    [310, -10],
    [308, 16],
    [299, 41],
    [279, 60],
    [249, 66],
    [220, 60],
    [201, 52],
    [182, 58],
    [160, 60],
    [144, 54],
    [139, 42],
    [148, 29],
    [160, 17],
    [166, 11],
  ] as Pt[],
};

// The Strat's pickguard, wrapping the strum bar and running under the strings to the tail.
const stratGuard: Pt[] = [
  [168, -14],
  [178, -38],
  [204, -42],
  [236, -34],
  [262, -20],
  [276, 4],
  [270, 28],
  [252, 44],
  [216, 50],
  [180, 44],
  [168, 16],
];

/** Start and select by the strum bar. */
function stratButtons(k: Kit) {
  for (const x of [204, 216]) k.part(chamfer(x, 22, 8, 5, 1.5), "#16161a", { inset: 0.5, edgeWidth: 0.4 });
}

// The Les Paul's cream pickguard: a teardrop beside the strings on the cutaway side.
const lpGuard: Pt[] = [
  [192, 14],
  [216, 12],
  [240, 18],
  [248, 30],
  [236, 40],
  [210, 38],
  [194, 28],
];

// The Les Paul's four knobs at the tail on the treble side; the CRKD's right stick hides in one.
const lpKnobs: Pt[] = [
  [282, 26],
  [300, 34],
  [276, 44],
  [294, 52],
];

/** CRKD's navigation hub: eight small buttons ringed round the left stick. */
function crkdHub(k: Kit, cx: number, cy: number) {
  k.part(ngon(cx, cy, 15, 10), "#0d0d10", { inset: 0.7, gloss: 0.8 });
  ngon(cx, cy, 10.5, 8, 10.5, Math.PI / 8).forEach(([x, y]) => k.part(ngon(x, y, 2.2, 6), "#3a3a42", { inset: 0.4, edgeWidth: 0.3 }));
  k.part(ngon(cx, cy, 5, 8), "#2a2a30", { inset: 0.4, gloss: 1.3 });
}

/** The Les Paul's three-way toggle on the upper bout. */
function lpToggle(k: Kit, hardware: string) {
  k.part(ngon(188, -44, 6, 8), "#e9dfc8", { inset: 0.5, edgeWidth: 0.4 });
  k.part(ngon(188, -44, 2.6, 6), hardware, { inset: 0.4, gloss: 1.4, edgeWidth: 0.3 });
}

const guitars: Record<string, GuitarSpec> = {
  // All black and glossy, Strat-like but with the lower horn drawn out long and sharp; a glossy black
  // pickguard carrying the d-pad and the Guide/Menu/View/Capture buttons; a dark strum bar; a plain angular
  // headstock with no tuners; a long neck with a second set of five solo buttons by the body.
  riffmaster: {
    body: [
      [166, -11],
      [154, -24],
      [140, -40],
      [136, -50],
      [146, -56],
      [170, -54],
      [194, -46],
      [214, -48],
      [250, -58],
      [284, -50],
      [304, -30],
      [310, -4],
      [305, 24],
      [290, 46],
      [262, 60],
      [230, 62],
      [206, 56],
      [186, 62],
      [174, 66],
      [150, 70],
      [132, 68],
      [128, 60],
      [140, 44],
      [154, 26],
      [166, 11],
    ],
    color: "#16161b",
    head: "riff",
    neck: "#1b1b20",
    frets: "marked",
    solo: true,
    guard: {
      pts: [
        [172, -16],
        [186, -34],
        [214, -36],
        [240, -24],
        [270, -12],
        [284, 10],
        [280, 34],
        [258, 50],
        [224, 54],
        [190, 54],
        [164, 56],
        [152, 46],
        [166, 22],
      ],
      color: "#26262e",
    },
    strum: { x: 236, color: "#4a4c56" },
    whammy: true,
    hardware: "#b9bcc6",
    extra: (k) => {
      // D-pad, then the four small menu buttons in a row.
      k.part(
        [
          [188, 26],
          [194, 26],
          [194, 32],
          [200, 32],
          [200, 38],
          [194, 38],
          [194, 44],
          [188, 44],
          [188, 38],
          [182, 38],
          [182, 32],
          [188, 32],
        ],
        "#34353e",
        { inset: 0.6, gloss: 1.2, edgeWidth: 0.5 },
      );
      [212, 222, 232, 242].forEach((x, i) => k.part(ngon(x, 36, i === 0 ? 3.4 : 2.6, 7), i === 0 ? "#4a4c56" : "#34353e", { inset: 0.4, edgeWidth: 0.4 }));
    },
  },
  // Single cut Les Paul, black with gray tribal flames, cream binding, cream pickguard, toggle switch,
  // four knobs, CRKD's navigation hub, and the Gibson open-book headstock with three tuners a side.
  "crkd-les-paul-xbox": {
    body: bodies.lesPaul,
    color: "#141418",
    head: "gibson",
    binding: "#e8dcc0",
    frets: "marked",
    guard: { pts: lpGuard, color: "#e9dfc8" },
    strum: { x: 262, color: "#d9dce4" },
    knobs: lpKnobs,
    hardware: "#cfd2da",
    whammy: true,
    extra: (k) => {
      // The tribal finish: sharp gray flames licking across the top.
      const shards: Pt[][] = [
        [
          [206, -56],
          [236, -36],
          [270, -54],
          [252, -30],
          [298, -40],
          [270, -18],
          [228, -24],
        ],
        [
          [296, -10],
          [318, -30],
          [308, -4],
          [320, 12],
          [300, 6],
        ],
        [
          [174, -38],
          [196, -24],
          [184, -14],
        ],
        [
          [240, 60],
          [256, 44],
          [266, 56],
          [290, 46],
          [272, 64],
        ],
      ];
      for (const s of shards) k.part(s, "#74747e", { inset: 0.5, gloss: 0.8, edgeWidth: 0, opacity: 0.85 });
      lpToggle(k, "#cfd2da");
      crkdHub(k, 214, -30);
    },
  },
  // The SG: thin cherry body with two pointed horns, the big black batwing pickguard, four knobs.
  "crkd-sg": {
    body: bodies.sg,
    color: "#8e1b22",
    head: "gibson",
    neck: "#5e1217",
    frets: "marked",
    guard: {
      pts: [
        [168, -20],
        [186, -32],
        [206, -30],
        [214, -16],
        [222, -10],
        [244, -12],
        [252, 10],
        [262, 24],
        [252, 36],
        [222, 38],
        [192, 34],
        [174, 22],
      ],
      color: "#111114",
    },
    strum: { x: 246, color: "#d9dce4" },
    knobs: [
      [276, 22],
      [292, 30],
      [272, 40],
      [288, 46],
    ],
    hardware: "#cfd2da",
    whammy: true,
    extra: (k) => crkdHub(k, 226, -32),
  },
  // Ebony Les Paul: all black, cream binding, black pickguard, gold hardware.
  "crkd-les-paul-multi": {
    body: bodies.lesPaul,
    color: "#101013",
    head: "gibson",
    binding: "#e8dcc0",
    frets: "marked",
    guard: { pts: lpGuard, color: "#1c1c21" },
    strum: { x: 262, color: "#e3c27a" },
    knobs: lpKnobs,
    hardware: "#d9b667",
    whammy: true,
    extra: (k) => {
      lpToggle(k, "#d9b667");
      crkdHub(k, 214, -30);
    },
  },
  // A generic Strat-style PC guitar: dark body, gray pickguard, colored frets, whammy, start/select.
  "wireless-pc-guitar": {
    body: bodies.strat,
    color: "#2c2d36",
    head: "strat",
    neck: "#24252c",
    frets: "color",
    guard: { pts: stratGuard, color: "#5b5d6a" },
    strum: { x: 236, color: "#e8eaf0" },
    knobs: [
      [282, 30],
      [272, 44],
    ],
    whammy: true,
    extra: stratButtons,
  },
  // DOYO's Strat-style guitar: black body, white pickguard, colored frets, black strum bar, whammy.
  "doyo-pc": {
    body: bodies.strat,
    color: "#1c1c22",
    head: "strat",
    neck: "#1f1f25",
    frets: "color",
    guard: { pts: stratGuard, color: "#e9e9ee" },
    strum: { x: 236, color: "#2a2a30" },
    knobs: [
      [282, 30],
      [272, 44],
    ],
    whammy: true,
    extra: stratButtons,
  },
};

/** A small USB dongle, for the guitars that come with one. */
function dongle(k: Kit) {
  k.part(chamfer(0, -7, 26, 14, 3), "#1a1a1f", { inset: 0.55, gloss: 1.2 });
  k.part(rect(26, -5, 14, 10), "#c9ccd4", { inset: 0.5, gloss: 1.2 });
  k.part(ngon(8, 0, 1.6, 6), lanes.blue, { inset: 0.5, edgeWidth: 0 });
}

// ---------------------------------------------------------------- the drawings

/** A guitar tilted up to the right, its body in the card's upper right. */
function Guitar({ id }: { id: string }) {
  const spec = guitars[id];
  // As in a store photo: the whole guitar, body low on the right, neck rising to the upper left.
  const angle = 24;
  const k = new Kit(id, angle);
  drawGuitar(k, spec);
  const withDongle = id === "wireless-pc-guitar" || id === "doyo-pc";
  const d = new Kit(`${id}-d`, 28);
  if (withDongle) dongle(d);
  return (
    <>
      <Shadow cx={250} cy={262} rx={150} ry={14} />
      <g transform={`translate(205 140) rotate(${angle}) scale(0.95) translate(-130 0)`}>{k.nodes}</g>
      {withDongle && <g transform="translate(330 56) rotate(-18)">{d.nodes}</g>}
    </>
  );
}

/** The wireless receiver: a black puck with a lit connect button and its USB cable. */
function Receiver() {
  const k = new Kit("rx");
  k.part(
    [
      [-34, -46],
      [34, -46],
      [44, -34],
      [48, 34],
      [38, 50],
      [-38, 50],
      [-48, 34],
      [-44, -34],
    ],
    "#16161b",
    { inset: 0.66, gloss: 1.3, rim: true },
  );
  k.part(ngon(0, -38, 40, 10, 9), "#232329", { inset: 0.6, gloss: 0.8 });
  k.raw(<ellipse cx={0} cy={-12} rx={21} ry={21} fill="none" stroke="#7dff8a" strokeWidth={3} opacity={0.9} />);
  k.raw(<ellipse cx={0} cy={-12} rx={27} ry={27} fill="#7dff8a" opacity={0.08} />);
  k.part(ngon(0, -12, 17, 9), "#2e2f36", { inset: 0.5, gloss: 1.2 });
  // Cable out of the bottom, then the plug.
  const cable = new Kit("rx-c", 0);
  cable.raw(
    <polyline
      points={pts([
        [0, 50],
        [6, 70],
        [-12, 86],
        [-48, 90],
        [-80, 82],
        [-104, 70],
      ])}
      fill="none"
      stroke="#101014"
      strokeWidth={5}
      strokeLinejoin="round"
    />,
  );
  cable.part(chamfer(-128, 63, 26, 14, 3), "#1a1a1f", { inset: 0.55 });
  cable.part(rect(-146, 65, 18, 10), "#c9ccd4", { inset: 0.5, gloss: 1.2 });
  return (
    <>
      <Shadow cx={286} cy={206} rx={110} ry={16} />
      <g transform="translate(300 100) scale(1.1)">
        {cable.nodes}
        {k.nodes}
      </g>
    </>
  );
}

/** The wall hanger: a walnut plate with a padded yoke, holding a guitar by its headstock. */
function Hanger() {
  const plate = new Kit("hang-p");
  plate.part(chamfer(-24, -64, 48, 128, 10), "#4a3020", { inset: 0.72, gloss: 1.1 });
  // Walnut grain: a few darker slivers.
  for (const x of [-12, 2, 13])
    plate.part(
      [
        [x, -54],
        [x + 3, -10],
        [x + 1, 54],
        [x - 2, 0],
      ],
      "#2e1d12",
      { inset: 0.5, edgeWidth: 0, opacity: 0.6 },
    );
  for (const y of [-48, 48]) plate.part(ngon(0, y, 4, 6), "#c9ccd4", { inset: 0.4, gloss: 1.3, edgeWidth: 0.5 });
  // The arm out to the yoke.
  plate.part(chamfer(-62, -6, 50, 12, 3), "#18181c", { inset: 0.55, gloss: 1.2 });

  // A guitar hung upside down: headstock in the yoke, neck running down.
  const neck = new Kit("hang-n", 90);
  drawNeck(neck, { head: "gibson", neck: "#2b1d16", board: "#141012", frets: "marked", hardware: "#cfd2da", to: 260 });

  const yoke = new Kit("hang-y");
  // The U, with soft tips.
  yoke.part(
    [
      [-22, -20],
      [-15, -20],
      [-15, 2],
      [15, 2],
      [15, -20],
      [22, -20],
      [22, 9],
      [-22, 9],
    ],
    "#18181c",
    { inset: 0.7, gloss: 1.2 },
  );
  for (const x of [-18.5, 18.5]) yoke.part(chamfer(x - 4.5, -30, 9, 12, 3), "#2a2a30", { inset: 0.5 });

  return (
    <>
      <g transform="translate(316 104)">{plate.nodes}</g>
      <g transform="translate(232 82) rotate(90) scale(1.2)">{neck.nodes}</g>
      <g transform="translate(232 104)">{yoke.nodes}</g>
    </>
  );
}

/** The spare Les Paul neck: neck and headstock with its connector, frets up. */
function Neck() {
  const angle = 22;
  const k = new Kit("neck", angle);
  drawNeck(k, { head: "gibson", neck: "#18181d", board: "#111114", frets: "marked", hardware: "#cfd2da", to: 200 });
  // The connector block at the body end, with its pins.
  k.part(chamfer(200, -13, 18, 26, 3), "#26262c", { inset: 0.6, gloss: 1.1 });
  for (const y of [-6, 0, 6]) k.part(rect(218, y - 1.5, 6, 3), "#d9b667", { inset: 0.5, edgeWidth: 0 });
  return (
    <>
      <Shadow cx={240} cy={200} rx={140} ry={14} />
      <g transform={`translate(96 56) rotate(${angle}) scale(1.08)`}>{k.nodes}</g>
    </>
  );
}

// ---------------------------------------------------------------- drum kits
//
// An electronic kit seen from the drummer's front left, a little above: mesh pads on a rack, three rubber
// cymbal pads on arms and stands, a kick tower or pad, the module clamped to the left post. Pads and shells
// take the variant's `body`; the kits differ in their kick, snare size and scale.

type DrumSpec = {
  /** A mesh kick tower (Nitro Max) or a small kick pad (Turbo Mesh, Debut). */
  kick: "tower" | "pad";
  /** Snare radius: a 10" snare reads bigger than the toms. */
  snare: number;
  /** Mesh head color. */
  head: string;
  scale: number;
};

const drumKits: Record<string, DrumSpec> = {
  "alesis-nitro-max": { kick: "tower", snare: 30, head: "#3b3c46", scale: 0.8 },
  "alesis-turbo-mesh": { kick: "pad", snare: 25, head: "#30313a", scale: 0.8 },
  "alesis-debut": { kick: "pad", snare: 23, head: "#4a4b56", scale: 0.7 },
  "roland-td-02kv": { kick: "pad", snare: 26, head: "#2b2c33", scale: 0.78 },
};

/** A drum pad: a short shell under an elliptical mesh head, lit from above. */
function pad(k: Kit, cx: number, cy: number, rx: number, shell: string, head: string, depth = 13) {
  const ry = rx * 0.4;
  const bottom = Array.from({ length: 9 }, (_, i) => {
    const a = Math.PI - (i / 8) * Math.PI;
    return [cx + Math.cos(a) * rx, cy + depth + Math.sin(a) * ry] as Pt;
  });
  k.part([[cx - rx, cy], ...bottom, [cx + rx, cy]], shell, { inset: 0.7, gloss: 1.1, rim: true });
  k.part(ngon(cx, cy, rx, 14, ry), shade(shell, 0.25), { inset: 0.9, gloss: 0.6, edgeWidth: 0.6 });
  k.part(ngon(cx, cy, rx * 0.86, 14, ry * 0.86), head, { inset: 0.6, gloss: 0.5, edgeWidth: 0 });
}

/** A rubber cymbal pad: a thin faceted disc with a bell. */
function cymbal(k: Kit, cx: number, cy: number, rx: number) {
  k.part(ngon(cx, cy, rx, 14, rx * 0.22), "#1e1e24", { inset: 0.45, gloss: 1.3, rim: true });
  k.part(ngon(cx, cy - 1.5, rx * 0.22, 8, rx * 0.08), "#3a3b44", { inset: 0.4, gloss: 1.2, edgeWidth: 0.4 });
}

function DrumKit({ p }: { p: Product }) {
  const s = drumKits[p.id];
  const shell = p.variants[0]?.body ?? "#1b1b21";
  const rack = "#2c2d35";
  const k = new Kit(p.id);
  const bar = (q: Pt[], w = 4, c = rack) =>
    k.raw(<polyline points={pts(q)} fill="none" stroke={c} strokeWidth={w} strokeLinecap="round" strokeLinejoin="round" />);
  const chrome = "#8d909b";

  // Stands and arms behind everything: hi-hat stand on the left, crash and ride arms off the rack posts.
  bar([[-134, 100], [-134, -30]], 3, chrome);
  bar([[-150, 104], [-134, 92], [-118, 104]], 2.5, chrome);
  bar([[-96, -28], [-80, -74]], 3, chrome);
  bar([[96, -28], [114, -54]], 3, chrome);
  cymbal(k, -80, -78, 36);
  cymbal(k, 116, -58, 40);
  cymbal(k, -134, -38, 32);
  cymbal(k, -134, -31, 31);

  // The rack: two posts, a crossbar, feet.
  bar([[-96, 100], [-96, -32]], 6);
  bar([[96, 100], [96, -32]], 6);
  bar([[-112, -14], [112, -14]], 6);
  bar([[-116, 102], [-76, 102]], 5);
  bar([[76, 102], [116, 102]], 5);

  // Kick.
  if (s.kick === "tower") {
    k.part(chamfer(-24, 30, 48, 66, 6), shell, { inset: 0.75, gloss: 1.1, rim: true });
    k.part(ngon(0, 56, 18, 12), s.head, { inset: 0.6, gloss: 0.6 });
  } else {
    bar([[-10, 98], [-6, 58]], 4);
    bar([[10, 98], [6, 58]], 4);
    k.part(chamfer(-16, 44, 32, 26, 5), shell, { inset: 0.7, gloss: 1.1, rim: true });
    k.part(ngon(0, 57, 9, 10), s.head, { inset: 0.6, gloss: 0.6 });
  }
  k.part(chamfer(-9, 96, 18, 9, 2), "#18181d", { inset: 0.5, gloss: 1.2 });
  k.part(chamfer(-143, 96, 18, 9, 2), "#18181d", { inset: 0.5, gloss: 1.2 });

  // Toms on the crossbar, a third low on the right post, the snare on the left.
  pad(k, -40, -26, 23, shell, s.head);
  pad(k, 12, -30, 23, shell, s.head);
  pad(k, 66, 16, 25, shell, s.head, 16);
  bar([[-64, 30], [-64, 100]], 3, chrome);
  pad(k, -64, 14, s.snare, shell, s.head);

  // The module on the left post, with a little lit screen.
  k.part(chamfer(-124, -4, 32, 22, 3), "#17171c", { inset: 0.6, gloss: 1.2, rim: true });
  k.part(rect(-119, 0, 14, 7), lanes.blue, { inset: 0.5, gloss: 0.6, edgeWidth: 0, opacity: 0.85 });
  for (const x of [-100, -99]) k.part(ngon(x, 12, 2.4, 6), "#4a4c56", { inset: 0.4, edgeWidth: 0.3 });

  return (
    <>
      <Shadow cx={284} cy={206} rx={130} ry={12} />
      <g transform={`translate(284 ${124 - (1 - s.scale) * 40}) scale(${s.scale})`}>{k.nodes}</g>
    </>
  );
}

// ---------------------------------------------------------------- microphones
//
// USB desk mics standing upright: a small stick mic on a swivel stand, a metal mic on a tripod, and a big
// side-address mic in a yoke on a heavy base. Body color from the variant's `body`; grilles are a darker mesh.

type MicKind = "stick" | "tripod" | "big";

const mics: Record<string, MicKind> = {
  "hyperx-solocast": "stick",
  "fifine-k669b": "tripod",
  "blue-yeti": "big",
};

/** A grille: a faceted dome-topped mesh panel with a few horizontal wires. */
function grille(k: Kit, x: number, y: number, w: number, h: number, c: number) {
  k.part(chamfer(x, y, w, h, c), "#2c2d35", { inset: 0.72, gloss: 1.2, rim: true });
  for (let i = 1; i < 6; i++) {
    const yy = y + (h * i) / 6;
    k.raw(<line x1={x + 3} y1={yy} x2={x + w - 3} y2={yy} stroke="#4b4d58" strokeWidth={0.8} opacity={0.7} />);
  }
}

function Mic({ p }: { p: Product }) {
  const kind = mics[p.id];
  const body = p.variants[0]?.body ?? "#16161b";
  const metal = "#9a9da8";
  const k = new Kit(p.id);
  const line = (q: Pt[], w: number, c: string) =>
    k.raw(<polyline points={pts(q)} fill="none" stroke={c} strokeWidth={w} strokeLinecap="round" strokeLinejoin="round" />);

  if (kind === "stick") {
    // Round base, short neck, a fork holding the mic tipped back a little.
    k.part(ngon(0, 96, 46, 14, 11), body, { inset: 0.7, gloss: 1.2, rim: true });
    k.part(rect(-5, 46, 10, 50), shade(body, 0.1), { inset: 0.6, gloss: 1.1 });
    const m = new Kit(`${p.id}-m`, -8);
    m.part(chamfer(-19, -60, 38, 118, 9), body, { inset: 0.75, gloss: 1.1, rim: true });
    grille(m, -19, -60, 38, 50, 12);
    // The tap-to-mute top and its light.
    m.part(chamfer(-14, -66, 28, 8, 3), shade(body, 0.15), { inset: 0.6, gloss: 1.3 });
    m.part(rect(-10, -65, 20, 2.4), "#ff4b4b", { inset: 0.6, edgeWidth: 0, opacity: 0.9 });
    m.part(rect(-2.5, 54, 5, 3), metal, { inset: 0.5, edgeWidth: 0 });
    k.raw(<g transform="translate(0 4) rotate(-8)">{m.nodes}</g>);
    k.part(
      [
        [-26, 6],
        [-20, 6],
        [-20, 40],
        [20, 40],
        [20, 6],
        [26, 6],
        [26, 48],
        [-26, 48],
      ],
      shade(body, 0.08),
      { inset: 0.7, gloss: 1.2 },
    );
    for (const x of [-23, 23]) k.part(ngon(x, 10, 4, 8), metal, { inset: 0.4, gloss: 1.3, edgeWidth: 0.4 });
  } else if (kind === "tripod") {
    // Three legs splayed from a clamp, the mic upright on top.
    line([[0, 48], [-56, 102]], 4, "#1a1a1f");
    line([[0, 48], [52, 100]], 4, "#1a1a1f");
    line([[0, 48], [10, 110]], 4, "#26262c");
    k.part(chamfer(-8, 40, 16, 14, 3), "#1a1a1f", { inset: 0.6, gloss: 1.2 });
    k.part(chamfer(-21, -74, 42, 118, 8), body, { inset: 0.78, gloss: 1.2, rim: true });
    grille(k, -21, -74, 42, 52, 14);
    // A band between grille and body, the volume knob on the front, the USB socket at the foot.
    k.part(rect(-21, -24, 42, 5), metal, { inset: 0.5, gloss: 1.3, edgeWidth: 0.4 });
    k.part(ngon(0, 8, 7, 10), "#2e2f36", { inset: 0.5, gloss: 1.3 });
    k.part(ngon(0, 8, 2, 6), metal, { inset: 0.4, edgeWidth: 0 });
    k.part(rect(-5, 36, 10, 5), "#0c0c10", { inset: 0.5, edgeWidth: 0 });
  } else {
    // Heavy base, a U yoke with big side knobs, a tall body with the grille in its upper half.
    k.part(chamfer(-62, 88, 124, 18, 7), body, { inset: 0.75, gloss: 1.2, rim: true });
    k.part(rect(-6, 70, 12, 20), shade(body, 0.08), { inset: 0.6 });
    k.part(
      [
        [-54, -4],
        [-44, -4],
        [-44, 64],
        [44, 64],
        [44, -4],
        [54, -4],
        [54, 74],
        [-54, 74],
      ],
      shade(body, 0.05),
      { inset: 0.75, gloss: 1.2, rim: true },
    );
    k.part(chamfer(-40, -92, 80, 152, 16), body, { inset: 0.8, gloss: 1.1, rim: true });
    grille(k, -40, -92, 80, 70, 20);
    k.part(rect(-40, -24, 80, 5), shade(body, 0.3), { inset: 0.5, gloss: 1.3, edgeWidth: 0.3 });
    for (const x of [-49, 49]) {
      k.part(ngon(x, 2, 11, 10), "#24242a", { inset: 0.55, gloss: 1.3 });
      k.part(ngon(x, 2, 4, 8), shade(body, 0.25), { inset: 0.4, edgeWidth: 0 });
    }
    // The mute button with its light, and the gain knob.
    k.part(ngon(0, -4, 7.5, 10), "#c42c2c", { inset: 0.5, gloss: 1.3 });
    k.part(ngon(0, 32, 9, 10), "#2e2f36", { inset: 0.5, gloss: 1.3 });
    k.part(rect(-1, 24, 2, 5), metal, { inset: 0.5, edgeWidth: 0 });
  }

  return (
    <>
      <Shadow cx={kind === "big" ? 306 : 292} cy={228} rx={90} ry={12} />
      <g transform={`translate(${kind === "big" ? 306 : 292} 126) scale(0.95)`}>{k.nodes}</g>
    </>
  );
}

/** A black tee with the chrome-and-gold print. */
function Tee() {
  const k = new Kit("tee");
  const half: Pt[] = [
    [0, -58],
    [-16, -60],
    [-30, -70],
    [-64, -60],
    [-102, -30],
    [-84, 2],
    [-60, -12],
    [-60, 82],
  ];
  const outline: Pt[] = [...half, ...[...half].reverse().map(([x, y]) => [-x, y] as Pt).slice(0, -1)];
  k.part(outline, "#141418", { inset: 0.7, gloss: 1.1, rim: true });
  k.part(
    [
      [-30, -70],
      [-16, -60],
      [0, -58],
      [16, -60],
      [30, -70],
      [16, -54],
      [0, -51],
      [-16, -54],
    ],
    "#26262c",
    { inset: 0.6 },
  );
  // The print: a gold bar over five fret rings.
  k.part(chamfer(-40, -30, 80, 18, 5), "#ffb22e", { inset: 0.6, gloss: 1.2 });
  k.part(chamfer(-34, -27, 68, 6, 2), "#e6e8ee", { inset: 0.6, gloss: 1.2, edgeWidth: 0 });
  fretColors.forEach((c, i) => {
    k.raw(<circle cx={-32 + i * 16} cy={2} r={5.5} fill="#0d0a14" stroke={c} strokeWidth={2.4} />);
  });
  return (
    <>
      <Shadow cx={286} cy={210} rx={120} ry={14} />
      <g transform="translate(290 118) rotate(-6) scale(1.12)">{k.nodes}</g>
    </>
  );
}

/** Die-cut stickers: the fret rings, a gold chevron and single gems. */
function Stickers() {
  const k = new Kit("stk");
  // Round sticker with the five rings.
  k.part(ngon(0, 0, 46, 14), "#f4f2ee", { inset: 0.8, gloss: 0.7 });
  k.part(ngon(0, 0, 39, 14), "#0d0a14", { inset: 0.7, gloss: 0.5, edgeWidth: 0 });
  fretColors.forEach((c, i) => {
    const a = Math.PI + (i / 4) * Math.PI;
    k.raw(<circle cx={Math.cos(a) * 22} cy={Math.sin(a) * 22 + 10} r={6} fill="#0d0a14" stroke={c} strokeWidth={2.6} />);
  });
  const k2 = new Kit("stk2", 10);
  k2.part(chamfer(-40, -24, 80, 48, 9), "#f4f2ee", { inset: 0.8, gloss: 0.7 });
  k2.part(chamfer(-34, -18, 68, 36, 6), "#15111d", { inset: 0.7, edgeWidth: 0 });
  k2.part(
    [
      [-22, 8],
      [0, -10],
      [22, 8],
      [14, 8],
      [0, -2],
      [-14, 8],
    ],
    "#ffb22e",
    { inset: 0.5, gloss: 1.3 },
  );
  const gems = new Kit("stk3");
  [lanes.green, lanes.blue].forEach((c, i) => {
    const x = i * 46;
    gems.part(ngon(x, 0, 19, 6, 19, Math.PI / 6), "#f4f2ee", { inset: 0.8, gloss: 0.7 });
    gems.part(ngon(x, 0, 13, 6, 13, Math.PI / 6), c, { inset: 0.45, gloss: 1.5 });
  });
  return (
    <>
      <Shadow cx={290} cy={206} rx={110} ry={12} />
      <g transform="translate(250 92) rotate(-8)">{k.nodes}</g>
      <g transform="translate(330 140) rotate(10)">{k2.nodes}</g>
      <g transform="translate(300 40) rotate(4)">{gems.nodes}</g>
    </>
  );
}

function Shadow({ cx, cy, rx, ry }: { cx: number; cy: number; rx: number; ry: number }) {
  return (
    <g fill="#000">
      {[1, 0.75, 0.5].map((t) => (
        <ellipse key={t} cx={cx} cy={cy} rx={rx * t} ry={ry * t} opacity={0.12} />
      ))}
    </g>
  );
}

/** The night backdrop: a field of dark facets, warming toward an amber glow behind the product. */
function Backdrop({ glow }: { glow: Pt }) {
  const cols = 9;
  const rows = 7;
  const v: Pt[][] = [];
  for (let r = 0; r <= rows; r++) {
    v.push([]);
    for (let c = 0; c <= cols; c++) {
      const edge = r === 0 || r === rows || c === 0 || c === cols;
      const jx = edge ? 0 : noise("bx", r * 31 + c) * 16;
      const jy = edge ? 0 : noise("by", r * 31 + c) * 14;
      v[r].push([(c / cols) * W + jx, (r / rows) * H + jy]);
    }
  }
  const tris: [Pt[], string][] = [];
  for (let r = 0; r < rows; r++)
    for (let c = 0; c < cols; c++) {
      const [a, b, cc, d] = [v[r][c], v[r][c + 1], v[r + 1][c + 1], v[r + 1][c]];
      const flip = noise("bf", r * 17 + c) > 0;
      const pair: Pt[][] = flip
        ? [
            [a, b, cc],
            [a, cc, d],
          ]
        : [
            [a, b, d],
            [b, cc, d],
          ];
      pair.forEach((t, i) => {
        const mx = (t[0][0] + t[1][0] + t[2][0]) / 3;
        const my = (t[0][1] + t[1][1] + t[2][1]) / 3;
        const dist = Math.hypot((mx - glow[0]) / 1.4, my - glow[1]) / 260;
        const base = mix("#1f1828", "#0b0812", Math.min(1, my / H + 0.15));
        const warm = mix(base, "#4a3016", Math.max(0, 1 - dist) ** 2 * 0.9);
        tris.push([t, shade(warm, noise("bs", r * 97 + c * 3 + i) * 0.12)]);
      });
    }
  return (
    <>
      {tris.map(([t, fill], i) => (
        <polygon key={i} points={pts(t)} fill={fill} stroke={fill} strokeWidth={0.6} />
      ))}
    </>
  );
}

/** The other drawings (not guitars, drum kits or mics), by product id. */
const others: Record<string, () => ReactNode> = {
  "xbox-360-receiver": Receiver,
  "wall-hanger": Hanger,
  "crkd-neck": Neck,
  "logo-tee": Tee,
  "sticker-pack": Stickers,
};

/** Whether a product has a drawing (every product in the catalog should). */
export const hasArt = (p: Product) => p.id in guitars || p.id in drumKits || p.id in mics || p.id in others;

function Drawing({ p }: { p: Product }) {
  if (p.id in guitars) return <Guitar id={p.id} />;
  if (p.id in drumKits) return <DrumKit p={p} />;
  if (p.id in mics) return <Mic p={p} />;
  const Other = others[p.id];
  return Other ? <Other /> : null;
}

/**
 * The product's drawing on its backdrop, filling the frame it's put in. The backdrop covers the whole
 * frame; the drawing keeps all of itself in view and hugs the top, so a frame taller than 4:3 (the featured
 * card on wide screens) gains room for text below it rather than cropping the product. Decorative: the card
 * says what it is.
 */
export default function ProductArt({ p, className = "", lift = false }: { p: Product; className?: string; lift?: boolean }) {
  return (
    <div className={className} aria-hidden="true">
      <svg viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="xMidYMid slice" className="absolute inset-0 size-full">
        <Backdrop glow={[290, 110]} />
      </svg>
      <svg viewBox={`0 0 ${W} ${H}`} preserveAspectRatio="xMidYMin meet" className="absolute inset-0 size-full">
        {/* `lift`: the big featured card, whose title is large, moves the product up and right to clear it. */}
        <g transform={lift ? "translate(28 -26)" : undefined}>
          <Drawing p={p} />
        </g>
      </svg>
    </div>
  );
}
