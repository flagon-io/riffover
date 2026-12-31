/**
 * Captures the stills that stand in for the live 3D stage while it loads (components/stage/Stage.tsx), from the stage
 * itself. Run it again when the stage's look changes:
 *
 *   npm run dev                      # in one terminal
 *   npm run posters                  # in another; POSTERS_URL if the site isn't on http://localhost:3000
 *
 * It needs Chrome and a GPU (a software renderer is slow and looks different), so it's run by hand, not in CI.
 */
import { mkdir } from "node:fs/promises";
import path from "node:path";
import { chromium } from "@playwright/test";
import sharp from "sharp";

const site = process.env.POSTERS_URL ?? "http://localhost:3000";
const out = process.env.POSTERS_OUT ?? path.join(import.meta.dirname, "../assets/stage");
const settle = 2000; // ms after the canvas shows, for its fade to be over

// The camera's vertical angle is fixed, so a still wider than the box, cropped at the sides, lines up with the live stage.
const shots = [
  { name: "hero-wide", page: "/", stage: "[aria-labelledby=hero-title] .stage-poster", width: 2400, height: 1080, sizes: [2400, 1400] },
  { name: "hero-tall", page: "/", stage: "[aria-labelledby=hero-title] .stage-poster", width: 900, height: 1200, sizes: [900] },
  { name: "game", page: "/features", stage: ".stage-poster", width: 1280, height: 720, sizes: [1280] },
];

await mkdir(out, { recursive: true });
const browser = await chromium.launch({ channel: "chrome", args: ["--use-angle=d3d11", "--enable-gpu"].slice(process.platform === "win32" ? 0 : 1) });
try {
  await Promise.all(
    shots.map(async ({ name, page: where, stage, width, height, sizes }) => {
      const page = await browser.newPage({ viewport: { width, height }, reducedMotion: "reduce" }); // the stage's own still frame: where the live one starts
      await page.goto(`${site}${where}`);
      // Only the stage, filling the window. Without the room the page keeps for a scrollbar, which would put the still off center.
      await page.addStyleTag({
        content: `html { scrollbar-gutter: auto !important; overflow: hidden !important; }
          body * { visibility: hidden !important; }
          ${stage} { position: fixed !important; inset: 0 !important; z-index: 9999 !important; }
          ${stage} canvas { visibility: visible !important; }
          :has(${stage}) { transform: none !important; clip-path: none !important; animation: none !important; overflow: visible !important; }
          nextjs-portal { display: none !important; }`,
      });
      await page.waitForSelector(`${stage} [data-ready=true] canvas`, { state: "attached", timeout: 30_000 });
      await page.waitForTimeout(settle);
      const png = await page.screenshot();
      for (const w of sizes) {
        const file = path.join(out, `${name}${w === sizes[0] ? "" : `-${w}`}.webp`);
        const { size } = await sharp(png).resize({ width: w }).webp({ quality: 72, effort: 6 }).toFile(file);
        console.log(`${path.basename(file)} ${w}px ${Math.round(size / 1024)} KB`);
      }
      await page.close();
    }),
  );
} finally {
  await browser.close();
}
