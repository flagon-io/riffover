import { readFile } from "node:fs/promises";
import path from "node:path";
import { ImageResponse } from "next/og";
import { laneColors, site } from "./site";
import { VB, wordmarkSvg } from "./wordmark";

/** Share images (Open Graph and Twitter cards): 1200×630 PNGs, rendered on request and cached by the CDN. */
export const ogSize = { width: 1200, height: 630 };
export const ogContentType = "image/png";

const stage =
  "radial-gradient(60% 55% at 50% 0%, rgba(139,92,246,0.55), transparent 70%), radial-gradient(40% 45% at 12% 25%, rgba(255,46,136,0.38), transparent 70%), radial-gradient(40% 45% at 88% 25%, rgba(255,178,46,0.32), transparent 70%)";

const logo = () => `data:image/svg+xml;base64,${Buffer.from(wordmarkSvg()).toString("base64")}`;
const anton = () => readFile(path.join(process.cwd(), "assets/fonts/Anton-Regular.ttf"));

/** The five lane colors as rings, like the game's fret rings. */
function Gems({ d, gap }: { d: number; gap: number }) {
  return (
    <div style={{ display: "flex", gap }}>
      {laneColors.map((c) => (
        <div
          key={c}
          style={{
            width: d,
            height: d,
            borderRadius: 999,
            border: `${Math.round(d * 0.22)}px solid ${c}`,
            backgroundColor: "rgba(8,5,14,0.6)",
            boxShadow: `0 0 ${d * 0.8}px ${c}`,
          }}
        />
      ))}
    </div>
  );
}

/**
 * The home page's card: the full logo, the gems and the tagline. A page's card (`title` given): the logo
 * small, the page's name huge, one line about it, and the address.
 */
export async function ogImage({ title, line }: { title?: string; line?: string } = {}) {
  const fonts = [{ name: "Anton", data: await anton(), weight: 400 as const, style: "normal" as const }];
  const base = {
    width: "100%",
    height: "100%",
    display: "flex",
    color: "#fff",
    backgroundColor: "#06040a",
    backgroundImage: stage,
    fontFamily: "Anton",
  };

  if (!title) {
    const w = 980;
    return new ImageResponse(
      (
        <div style={{ ...base, flexDirection: "column", alignItems: "center", justifyContent: "center" }}>
          {/* eslint-disable-next-line @next/next/no-img-element -- ImageResponse renders plain <img> */}
          <img src={logo()} width={w} height={Math.round((w * VB.h) / VB.w)} alt="" />
          <div style={{ display: "flex", marginTop: 18 }}>
            <Gems d={48} gap={26} />
          </div>
          <div style={{ display: "flex", marginTop: 38, fontSize: 40, letterSpacing: 8, textTransform: "uppercase" }}>
            Play along to any song on your PC
          </div>
        </div>
      ),
      { ...ogSize, fonts },
    );
  }

  const w = 420;
  return new ImageResponse(
    (
      <div style={{ ...base, flexDirection: "column", justifyContent: "space-between", padding: "56px 72px 60px" }}>
        {/* eslint-disable-next-line @next/next/no-img-element -- ImageResponse renders plain <img> */}
        <img src={logo()} width={w} height={Math.round((w * VB.h) / VB.w)} alt="" style={{ marginLeft: -24 }} />
        <div style={{ display: "flex", flexDirection: "column" }}>
          <div style={{ display: "flex", fontSize: 148, lineHeight: 0.92, textTransform: "uppercase" }}>{title}</div>
          {line && (
            <div style={{ display: "flex", marginTop: 26, maxWidth: 900, fontSize: 36, lineHeight: 1.25, color: "rgba(255,255,255,0.78)" }}>
              {line}
            </div>
          )}
        </div>
        <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between" }}>
          <Gems d={34} gap={18} />
          <div style={{ display: "flex", fontSize: 30, letterSpacing: 4, color: "#ffb22e", textTransform: "uppercase" }}>
            {new URL(site.url).host}
          </div>
        </div>
      </div>
    ),
    { ...ogSize, fonts },
  );
}
