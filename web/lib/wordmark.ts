/**
 * Geometry for the logotype: custom angular letterforms on a 100-unit cap height,
 * subdivided and warped into a slanted arch. Shared by the <Wordmark> component and the
 * OG image, which can't render React components to SVG.
 */

type Pt = [number, number];
type Glyph = { w: number; polys: Pt[][] };

const H = 100; // cap height in glyph units

/*
 * Letterforms on a 100-unit cap height (y down, baseline at 100). Outer contour first, then counters
 * (even-odd fill). Blade-cut: every terminal is angled, and shard spikes break the cap and base lines.
 * w is the advance; spikes may hang into the gap.
 */
const letters: Record<string, Glyph> = {
  R: {
    w: 96,
    polys: [
      [[-8, -14], [22, 0], [70, 0], [88, 16], [88, 44], [74, 56], [98, 106], [64, 100], [46, 64], [30, 64], [30, 92], [18, 108], [0, 100], [0, 6]],
      [[30, 22], [56, 22], [60, 26], [60, 38], [56, 42], [30, 42]],
    ],
  },
  I: { w: 30, polys: [[[0, 6], [30, -10], [30, 92], [0, 108]]] },
  F: {
    w: 90,
    polys: [[[-6, -12], [20, 0], [80, 0], [90, -12], [78, 24], [30, 24], [30, 40], [66, 40], [60, 62], [30, 62], [30, 92], [16, 108], [0, 100], [0, 6]]],
  },
  O: {
    w: 88,
    polys: [
      [[-8, -10], [20, 0], [70, 0], [88, 18], [88, 82], [70, 100], [18, 100], [0, 82], [0, 20]],
      [[33, 25], [55, 25], [60, 30], [60, 70], [55, 75], [33, 75], [28, 70], [28, 30]],
    ],
  },
  V: { w: 100, polys: [[[-8, -12], [30, 0], [46, 56], [62, 0], [100, -12], [62, 100], [30, 100]]] },
  E: {
    w: 92,
    polys: [
      [[-6, -12], [20, 0], [80, 0], [90, -12], [78, 24], [30, 24], [30, 38], [64, 38], [58, 60], [30, 60], [30, 76], [76, 76], [92, 108], [14, 100], [0, 90], [0, 6]],
    ],
  },
};

/** The two words and their finishes: RIFF in chrome, OVER in gold. */
export type Tone = "chrome" | "gold";
const WORDS: { text: string; tone: Tone }[] = [
  { text: "RIFF", tone: "chrome" },
  { text: "OVER", tone: "gold" },
];

const GAP = 10;
const WORD_GAP = 34;
const SLANT = 0.17; // forward italic
const BULGE = 0.2; // middle letters grow taller
const ARCH = 9; // middle rises

function subdivide(poly: Pt[], step = 5): Pt[] {
  const out: Pt[] = [];
  for (let i = 0; i < poly.length; i++) {
    const [x0, y0] = poly[i];
    const [x1, y1] = poly[(i + 1) % poly.length];
    const n = Math.max(1, Math.ceil(Math.hypot(x1 - x0, y1 - y0) / step));
    for (let k = 0; k < n; k++) out.push([x0 + ((x1 - x0) * k) / n, y0 + ((y1 - y0) * k) / n]);
  }
  return out;
}

function build() {
  // Lay out every glyph first, so the warp can span the whole line.
  const placed: { poly: Pt[]; tone: Tone }[] = [];
  let x = 0;
  WORDS.forEach((word, wi) => {
    if (wi > 0) x += WORD_GAP - GAP;
    for (const c of word.text) {
      const g = letters[c];
      for (const poly of g.polys) placed.push({ poly: poly.map(([px, py]) => [px + x, py] as Pt), tone: word.tone });
      x += g.w + GAP;
    }
  });
  const total = x - GAP;
  const cx = total / 2;
  const warp = ([px, py]: Pt): Pt => {
    const u = (px - cx) / cx; // -1..1 across the line
    const k = 1 - u * u;
    const s = 1 + BULGE * k;
    const yy = H / 2 + (py - H / 2) * s - ARCH * k;
    return [px + (H - yy) * SLANT, yy];
  };

  let minX = Infinity;
  let maxX = -Infinity;
  let minY = Infinity;
  let maxY = -Infinity;
  const tones: Record<Tone, string[]> = { chrome: [], gold: [] };
  for (const { poly, tone } of placed) {
    const pts = subdivide(poly).map(warp);
    for (const [px, py] of pts) {
      minX = Math.min(minX, px);
      maxX = Math.max(maxX, px);
      minY = Math.min(minY, py);
      maxY = Math.max(maxY, py);
    }
    tones[tone].push("M" + pts.map(([px, py]) => `${px.toFixed(1)} ${py.toFixed(1)}`).join("L") + "Z");
  }
  const chrome = tones.chrome.join("");
  const gold = tones.gold.join("");
  return { d: chrome + gold, chrome, gold, minX, maxX, minY, maxY };
}

export const geo = build();
export const DEPTH = 14;
const PAD = 22;
export const VB = {
  x: geo.minX - PAD,
  y: geo.minY - PAD,
  w: geo.maxX - geo.minX + PAD * 2 + DEPTH * 0.5,
  h: geo.maxY - geo.minY + PAD * 2 + DEPTH,
};


/** Gradient stops shared by <Wordmark> and wordmarkSvg(). */
export const STOPS = {
  chrome: [[0, "#ffffff"], [0.3, "#dfe4ec"], [0.46, "#6f7684"], [0.5, "#1d2028"], [0.6, "#6b717d"], [0.78, "#eef0f4"], [1, "#c7ad7c"]],
  goldRim: [[0, "#fff4c9"], [0.25, "#ffc94d"], [0.5, "#a35d07"], [0.56, "#ffd56a"], [0.8, "#e39a1c"], [1, "#6e3c05"]],
  goldFace: [[0, "#fff6d2"], [0.22, "#ffd36b"], [0.44, "#d98a10"], [0.5, "#5a3002"], [0.58, "#c9800f"], [0.8, "#ffd979"], [1, "#a8650a"]],
  steelRim: [[0, "#ffffff"], [0.35, "#b9c0cc"], [0.5, "#3a3f49"], [0.62, "#9aa1ad"], [1, "#2a2e36"]],
  side: [[0, "#4b505b"], [1, "#0c0d11"]],
} as const;

/** Miter joins keep the spikes sharp; the limit bevels only the most acute tips. */
export const JOIN = { strokeLinejoin: "miter", strokeMiterlimit: 2.5 } as const;

/** A still SVG string of the logotype for ImageResponse and the game (same layers as <Wordmark>, no animation). */
export function wordmarkSvg() {
  const join = `stroke-linejoin="miter" stroke-miterlimit="2.5"`;
  const grad = (id: string, stops: readonly (readonly [number, string])[], y1: number, y2: number) =>
    `<linearGradient id="${id}" x1="0" y1="${y1}" x2="0" y2="${y2}" gradientUnits="userSpaceOnUse">${stops
      .map(([o, c]) => `<stop offset="${o}" stop-color="${c}"/>`)
      .join("")}</linearGradient>`;
  const slices = Array.from({ length: DEPTH }, (_, k) => DEPTH - k)
    .map((i) => `<use href="#w" transform="translate(${i * 0.5} ${i})" fill="url(#side)" stroke="url(#side)" stroke-width="9" ${join} fill-rule="evenodd"/>`)
    .join("");
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="${VB.x} ${VB.y} ${VB.w} ${VB.h}" width="${VB.w}" height="${VB.h}">
<defs>
<path id="w" d="${geo.d}"/>
<path id="c" d="${geo.chrome}"/>
<path id="g" d="${geo.gold}"/>
${grad("chrome", STOPS.chrome, geo.minY, geo.maxY)}
${grad("goldRim", STOPS.goldRim, geo.minY - 8, geo.maxY + 8)}
${grad("goldFace", STOPS.goldFace, geo.minY, geo.maxY)}
${grad("steelRim", STOPS.steelRim, geo.minY - 8, geo.maxY + 8)}
${grad("side", STOPS.side, geo.minY, geo.maxY + DEPTH)}
</defs>
<use href="#w" transform="translate(${DEPTH * 0.5} ${DEPTH})" fill="#050507" stroke="#050507" stroke-width="16" ${join} fill-rule="evenodd"/>
${slices}
<use href="#w" fill="none" stroke="#050507" stroke-width="14" ${join}/>
<use href="#c" fill="none" stroke="url(#goldRim)" stroke-width="8" ${join}/>
<use href="#g" fill="none" stroke="url(#steelRim)" stroke-width="8" ${join}/>
<use href="#w" fill="none" stroke="#1a0f02" stroke-width="2.2" ${join}/>
<use href="#c" fill="url(#chrome)" fill-rule="evenodd"/>
<use href="#g" fill="url(#goldFace)" fill-rule="evenodd"/>
</svg>`;
}
