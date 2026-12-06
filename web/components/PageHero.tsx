import type { CSSProperties, ReactNode } from "react";
import { Eyebrow } from "@/components/ui";

/*
 * The site's page hero: a dark low-poly field lit by stage glows, fading into the page, under a page's eyebrow,
 * title and lede. Every section picks its own glows (from the brand and lane colors) and triangle seed, so the
 * pages feel related without being copies. All static: an SVG and CSS gradients, no client JS.
 */

const violet = "#8b5cf6";

/** Named glow palettes: [main glow, top right; corner glow, bottom right; soft glow, top middle]. */
export const heroGlows = {
    /** The shop: amber stage light, a pink corner, a hint of blue. */
    stage: ["var(--color-amber)", "var(--color-hot)", "var(--color-lane-blue)"],
    /** Explore: cool blue and green. */
    explore: ["var(--color-lane-blue)", "var(--color-lane-green)", "var(--color-lane-yellow)"],
    /** Docs: violet and blue. */
    docs: [violet, "var(--color-lane-blue)", "var(--color-hot)"],
    /** Leaderboards, fair play, profiles: amber and hot pink. */
    scores: ["var(--color-amber)", "var(--color-hot)", "var(--color-lane-orange)"],
    /** Features: violet and pink, as the page had before. */
    features: [violet, "var(--color-hot)", "var(--color-amber)"],
    /** How it works: the first frets, green and yellow. */
    steps: ["var(--color-lane-green)", "var(--color-lane-yellow)", "var(--color-lane-blue)"],
    /** FAQ: yellow with blue. */
    faq: ["var(--color-lane-yellow)", "var(--color-lane-blue)", "var(--color-hot)"],
    /** Changelog: orange with green. */
    changelog: ["var(--color-lane-orange)", "var(--color-lane-green)", "var(--color-amber)"],
    /** Legal pages, the device sign-in, settings: quiet blue and violet. */
    calm: ["var(--color-lane-blue)", violet, "var(--color-lane-green)"],
    /** Not found and errors: a missed note's red. */
    miss: ["var(--color-lane-red)", "var(--color-hot)", "var(--color-amber)"],
} as const satisfies Record<string, readonly [string, string, string]>;

export type HeroGlow = keyof typeof heroGlows | readonly [string, string, string];

/** Where each glow sits (CSS radial-gradient size and position) and how strong it is. */
const glowSpots = [
    { at: "55% 55% at 78% 18%", alpha: 32 },
    { at: "45% 45% at 96% 85%", alpha: 22 },
    { at: "40% 40% at 52% 0%", alpha: 16 },
] as const;

const mix = (color: string, pct: number) => `color-mix(in srgb, ${color} ${Math.round(pct * 10) / 10}%, transparent)`;

/** The triangles: a jittered grid cut into triangles, each shaded by a little noise. Deterministic per seed. */
function triangles(seed: number) {
    const cols = 16;
    const rows = 6;
    const w = 1600;
    const h = 520;
    const jitter = (i: number, j: number, k: number) => {
        const x = Math.sin(i * 127.1 + j * 311.7 + k * 74.7 + seed * 19.19) * 43758.5453;
        return x - Math.floor(x);
    };
    const pt = (i: number, j: number): [number, number] => {
        const edgeX = i === 0 || i === cols;
        const edgeY = j === 0 || j === rows;
        return [
            (i / cols) * w + (edgeX ? 0 : (jitter(i, j, 1) - 0.5) * (w / cols) * 0.7),
            (j / rows) * h + (edgeY ? 0 : (jitter(i, j, 2) - 0.5) * (h / rows) * 0.7),
        ];
    };
    const tris: { d: string; o: number }[] = [];
    for (let i = 0; i < cols; i++) {
        for (let j = 0; j < rows; j++) {
            const a = pt(i, j);
            const b = pt(i + 1, j);
            const c = pt(i, j + 1);
            const d = pt(i + 1, j + 1);
            const pair =
                jitter(i, j, 3) > 0.5
                    ? [
                          [a, b, d],
                          [a, d, c],
                      ]
                    : [
                          [a, b, c],
                          [b, d, c],
                      ];
            pair.forEach((t, k) =>
                tris.push({
                    d: `M${t.map((p) => `${p[0].toFixed(1)},${p[1].toFixed(1)}`).join("L")}Z`,
                    o: 0.025 + jitter(i, j, 4 + k) * 0.07,
                }),
            );
        }
    }
    return { w, h, tris };
}

export type HeroBackdropProps = {
    /** A named palette or three colors; see heroGlows. */
    glow?: HeroGlow;
    /** Picks the triangle pattern. */
    seed?: number;
    /** Scales the glows: 1 is the shop's strength, lower is calmer. */
    intensity?: number;
    /** The page color it fades into: the section's background. */
    base?: "night" | "ink";
    /** "left" darkens behind left-aligned text; "center" behind centered text. */
    align?: "left" | "center";
    /** Positioning; defaults to filling the (relative, isolated) parent. Pass e.g. "inset-x-0 top-0 h-[28rem]" to light only a page's top. */
    className?: string;
};

/**
 * The hero's backdrop on its own, for pages with their own hero layout. Put it first inside a `relative isolate
 * overflow-hidden` element; it sits behind the content (-z-10) and never takes space.
 */
export function HeroBackdrop({ glow = "stage", seed = 0, intensity = 1, base = "night", align = "left", className = "inset-0" }: HeroBackdropProps) {
    const colors = typeof glow === "string" ? heroGlows[glow] : glow;
    const { w, h, tris } = triangles(seed);
    const bg = `var(--color-${base})`;
    // The glows are CSS gradients over the box itself (not the sliced SVG), so they stay in place at every width.
    const glows = glowSpots.map((s, i) => `radial-gradient(${s.at}, ${mix(colors[i], s.alpha * intensity)}, transparent)`);
    const fade =
        align === "left"
            ? `linear-gradient(to right, ${mix(bg, 92)}, ${mix(bg, 55)} 45%, transparent)`
            : `radial-gradient(60% 75% at 50% 45%, ${mix(bg, 75)}, transparent)`;
    // Topmost first: the fade, then the corner glow over the main one over the soft one.
    const style: CSSProperties = {
        backgroundImage: [fade, glows[1], glows[0], glows[2]].join(", "),
    };
    return (
        <div aria-hidden="true" className={`pointer-events-none absolute -z-10 ${className}`}>
            <svg className="absolute inset-0 size-full" viewBox={`0 0 ${w} ${h}`} preserveAspectRatio="xMidYMid slice">
                <g fill="#ffffff" stroke="#ffffff" strokeOpacity="0.035" strokeWidth="1">
                    {tris.map((t, i) => (
                        <path key={i} d={t.d} fillOpacity={t.o} />
                    ))}
                </g>
            </svg>
            <div className="absolute inset-0" style={style} />
            <div
                className="absolute inset-x-0 bottom-0 h-24"
                style={{
                    backgroundImage: `linear-gradient(to bottom, transparent, ${bg})`,
                }}
            />
        </div>
    );
}

/**
 * One of several blocks shown in the same grid cell: the others are laid out but invisible, so the cell keeps the
 * tallest's height. For a hero whose text changes with a tab, so switching never moves the page. Spans, so it fits
 * inside a heading or paragraph.
 */
export function Stacked({ current, items }: { current: string; items: { id: string; node: ReactNode }[] }) {
    return (
        <span className="grid">
            {items.map((it) => (
                <span
                    key={it.id}
                    className={`col-start-1 row-start-1 ${it.id === current ? "" : "invisible"}`}
                    aria-hidden={it.id === current ? undefined : true}
                >
                    {it.node}
                </span>
            ))}
        </span>
    );
}

export type PageHeroProps = Omit<HeroBackdropProps, "className" | "align"> & {
    eyebrow: ReactNode;
    title: ReactNode;
    lede?: ReactNode;
    /** Anything under the lede: buttons, a row of links. */
    children?: ReactNode;
    /** "xl" is the shop's title; "lg" a step down, for long titles. */
    size?: "xl" | "lg";
    /** The content column's max width, to line the hero up with the page under it. */
    width?: string;
    /** The title's id, for aria-labelledby. */
    titleId?: string;
};

/** A page's hero: eyebrow, title (the page's h1) and lede over the backdrop. */
export function PageHero({ eyebrow, title, lede, children, size = "xl", width = "max-w-7xl", titleId, base = "night", ...backdrop }: PageHeroProps) {
    const titleSize = size === "xl" ? "text-6xl sm:text-8xl" : "text-5xl sm:text-7xl";
    return (
        <section className={`relative isolate overflow-hidden pt-20 pb-10 sm:pt-28 ${base === "ink" ? "bg-ink" : "bg-night"}`}>
            <HeroBackdrop base={base} {...backdrop} />
            <div className={`relative mx-auto px-5 sm:px-8 ${width}`}>
                <Eyebrow className="text-amber">{eyebrow}</Eyebrow>
                <h1 id={titleId} className={`mt-4 font-display uppercase leading-[0.95] text-balance ${titleSize}`}>
                    {title}
                </h1>
                {lede && <p className="mt-5 max-w-2xl text-lg text-white/70">{lede}</p>}
                {children}
            </div>
        </section>
    );
}
