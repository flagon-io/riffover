import { useId } from "react";
import { DEPTH, JOIN, STOPS, VB, geo } from "@/lib/wordmark";

/**
 * The logotype (see lib/wordmark.ts), drawn as a stacked 3D extrusion: RIFF with a chrome face and a
 * gold rim, OVER with a gold face and a steel rim, both beveled. All effects are SVG, so it stays
 * sharp at any size.
 */

export default function Wordmark({
  className = "",
  svgClassName = "",
  detail = "full",
  animated = true,
}: {
  className?: string;
  /** Classes for the logo's own <svg> (e.g. a drop-shadow), kept off the animated light-sweep layer. */
  svgClassName?: string;
  /** "full" for the hero; "compact" drops the expensive filters for mid sizes; "flat" for nav/footer sizes. */
  detail?: "full" | "compact" | "flat";
  /** false for still renders (OG image): no light sweep or glints. */
  animated?: boolean;
}) {
  const id = useId().replace(/[^a-zA-Z0-9]/g, "");
  if (detail === "flat") {
    // Nav and footer sizes (~28px tall): solid fills, no gradients, rims or outlines, so every blade-cut
    // edge lands crisp. Bright steel RIFF, amber OVER, and one hard offset shadow to lift it off a photo.
    return (
      <svg
        viewBox={`${geo.minX - 2} ${geo.minY - 2} ${geo.maxX - geo.minX + 8} ${geo.maxY - geo.minY + 10}`}
        className={className}
        role="img"
        aria-label="Riffover"
      >
        <path d={geo.d} transform="translate(3 5)" fill="#000" opacity="0.55" />
        <path d={geo.chrome} fill="#eef1f6" fillRule="evenodd" />
        <path d={geo.gold} fill="#ffb22e" fillRule="evenodd" />
      </svg>
    );
  }
  const ref = (n: string) => `${n}-${id}`;
  const url = (n: string) => `url(#${ref(n)})`;
  const full = detail === "full";
  // Compact (nav/footer) gets a tight viewBox: the hero's padding is for its glow and deep extrusion.
  const box = full
    ? VB
    : { x: geo.minX - 7, y: geo.minY - 7, w: geo.maxX - geo.minX + 20, h: geo.maxY - geo.minY + 22 };

  const viewBox = `${box.x} ${box.y} ${box.w} ${box.h}`;

  const logo = (
    <svg
      viewBox={viewBox}
      className={animated ? `block h-auto w-full ${svgClassName}` : `${className} ${svgClassName}`}
      role="img"
      aria-label="Riffover"
      overflow="visible"
    >
      <defs>
        <path id={ref("word")} d={geo.d} />
        <path id={ref("riff")} d={geo.chrome} />
        <path id={ref("over")} d={geo.gold} />

        {(
          [
            ["chrome", STOPS.chrome, geo.minY, geo.maxY],
            ["goldRim", STOPS.goldRim, geo.minY - 8, geo.maxY + 8],
            ["goldFace", STOPS.goldFace, geo.minY, geo.maxY],
            ["steelRim", STOPS.steelRim, geo.minY - 8, geo.maxY + 8],
            ["side", STOPS.side, geo.minY, geo.maxY + DEPTH],
          ] as const
        ).map(([name, stops, y1, y2]) => (
          <linearGradient key={name} id={ref(name)} x1="0" y1={y1} x2="0" y2={y2} gradientUnits="userSpaceOnUse">
            {stops.map(([o, c]) => (
              <stop key={o} offset={o} stopColor={c} />
            ))}
          </linearGradient>
        ))}

        {full && (
          <>
            {/* Embossed bevel: blur the alpha, light it, add the highlights back onto the chrome. */}
            <filter id={ref("bevel")} x="-5%" y="-10%" width="110%" height="120%">
              <feGaussianBlur in="SourceAlpha" stdDeviation="2.4" result="blur" />
              <feSpecularLighting
                in="blur"
                surfaceScale="7"
                specularConstant="1.15"
                specularExponent="24"
                lightingColor="#ffffff"
                result="spec"
              >
                <feDistantLight azimuth="235" elevation="38" />
              </feSpecularLighting>
              <feComposite in="spec" in2="SourceAlpha" operator="in" result="specIn" />
              <feComposite in="SourceGraphic" in2="specIn" operator="arithmetic" k1="0" k2="1" k3="0.75" k4="0" />
            </filter>
            {/* Brushed-metal streaks. */}
            <filter id={ref("brush")} x="0" y="0" width="100%" height="100%">
              <feTurbulence type="fractalNoise" baseFrequency="0.004 0.55" numOctaves="2" seed="4" />
              <feColorMatrix values="0 0 0 0 0  0 0 0 0 0  0 0 0 0 0  0 0 0 -2.2 1.35" />
              <feComposite in2="SourceAlpha" operator="in" />
            </filter>
            <filter id={ref("glow")} x="-20%" y="-40%" width="140%" height="180%">
              <feGaussianBlur stdDeviation="14" />
            </filter>
          </>
        )}
      </defs>

      {/* Stage glow behind the logo */}
      {full && (
        <use href={`#${ref("word")}`} fill="#ff7a1a" opacity="0.35" filter={url("glow")} transform="translate(0 10)" />
      )}

      {full ? (
        <>
          {/* Extrusion: black outline on the deepest layer, then stacked steel slices. */}
          <use
            href={`#${ref("word")}`}
            transform={`translate(${DEPTH * 0.5} ${DEPTH})`}
            fill="#050507"
            stroke="#050507"
            strokeWidth="16"
            {...JOIN}
            fillRule="evenodd"
          />
          {Array.from({ length: DEPTH }, (_, i) => DEPTH - i).map((i) => (
            <use
              key={i}
              href={`#${ref("word")}`}
              transform={`translate(${i * 0.5} ${i})`}
              fill={url("side")}
              stroke={url("side")}
              strokeWidth="9"
              {...JOIN}
              fillRule="evenodd"
            />
          ))}

          {/* Outline + rims around the faces: gold on RIFF, steel on OVER */}
          <use href={`#${ref("word")}`} fill="none" stroke="#050507" strokeWidth="14" {...JOIN} />
          <use href={`#${ref("riff")}`} fill="none" stroke={url("goldRim")} strokeWidth="8" {...JOIN} />
          <use href={`#${ref("over")}`} fill="none" stroke={url("steelRim")} strokeWidth="8" {...JOIN} />
          <use href={`#${ref("word")}`} fill="none" stroke="#1a0f02" strokeWidth="2.2" {...JOIN} />
        </>
      ) : (
        <>
          {/* Small sizes: one solid drop for depth, one clean outline, one thin rim. Stacked strokes
              turn to mush at 30px tall. */}
          <use href={`#${ref("word")}`} transform="translate(4 9)" fill="#050507" stroke="#050507" strokeWidth="9" {...JOIN} />
          <use href={`#${ref("word")}`} fill="none" stroke="#050507" strokeWidth="9" {...JOIN} />
          <use href={`#${ref("riff")}`} fill="none" stroke={url("goldRim")} strokeWidth="4" {...JOIN} />
          <use href={`#${ref("over")}`} fill="none" stroke={url("steelRim")} strokeWidth="4" {...JOIN} />
        </>
      )}

      {/* Faces: chrome RIFF, gold OVER */}
      <g filter={full ? url("bevel") : undefined}>
        <use href={`#${ref("riff")}`} fill={url("chrome")} fillRule="evenodd" />
        <use href={`#${ref("over")}`} fill={url("goldFace")} fillRule="evenodd" />
      </g>
      {full && (
        <use href={`#${ref("word")}`} fill="#3a3f49" fillRule="evenodd" filter={url("brush")} opacity="0.12" />
      )}
    </svg>
  );
  if (!animated) return logo;

  // The light sweep and glints animate forever, so they live in their own SVG on its own compositor
  // layer (.wordmark-fx). Inside the logo's SVG, every sweep frame would repaint the logo, re-running
  // its bevel, brushed-metal and glow filters, which is what made phones stutter.
  return (
    <span className={`relative block ${className}`}>
      {logo}
      <svg viewBox={viewBox} className="wordmark-fx pointer-events-none absolute inset-0 size-full" aria-hidden="true" overflow="visible">
        <defs>
          <path id={ref("fxWord")} d={geo.d} />
          <clipPath id={ref("fxClip")}>
            <use href={`#${ref("fxWord")}`} />
          </clipPath>
          <linearGradient id={ref("sheen")} x1="0" y1="0" x2="1" y2="0">
            <stop offset="0" stopColor="#fff" stopOpacity="0" />
            <stop offset="0.5" stopColor="#fff" stopOpacity="0.85" />
            <stop offset="1" stopColor="#fff" stopOpacity="0" />
          </linearGradient>
        </defs>
        <g clipPath={url("fxClip")}>
          <rect
            className="wordmark-sheen"
            x={box.x}
            y={box.y}
            width={box.w * 0.18}
            height={box.h}
            fill={url("sheen")}
            transform="skewX(-20)"
            opacity="0.55"
          />
        </g>
        {/* Glints */}
        {full &&
          [
            [geo.minX + 26, geo.minY + 10, 0],
            [geo.maxX - 30, geo.minY + 18, 1.7],
            [(geo.minX + geo.maxX) / 2 + 40, geo.minY + 4, 3.1],
          ].map(([gx, gy, delay], i) => (
            <path
              key={i}
              className="wordmark-glint"
              style={{ animationDelay: `${delay}s`, transformOrigin: `${gx}px ${gy}px` }}
              d={`M${gx} ${gy - 16}L${gx + 2.5} ${gy - 2.5}L${gx + 16} ${gy}L${gx + 2.5} ${gy + 2.5}L${gx} ${gy + 16}L${gx - 2.5} ${gy + 2.5}L${gx - 16} ${gy}L${gx - 2.5} ${gy - 2.5}Z`}
              fill="#fff"
            />
          ))}
      </svg>
    </span>
  );
}
