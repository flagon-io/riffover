import { createHash } from "node:crypto";
import { existsSync, readFileSync } from "node:fs";
import path from "node:path";
import config from "./mermaid-config.json";
import pkg from "../package.json";

/**
 * Docs diagrams (```mermaid blocks), drawn ahead of time. `npm run diagrams` (scripts/render-diagrams.mjs) draws
 * each one in a headless browser with the site's font and theme, and saves the SVG to content/diagrams/<key>.svg.
 * The docs pages inline it, so a diagram arrives at its final size (no layout shift) and needs no script.
 * A diagram without a saved drawing (edited, not yet re-drawn) is still drawn in the browser, as before;
 * tests/docs.test.ts fails until every diagram has one.
 *
 * The key covers the source, the theme and the mermaid version, so changing any of them asks for a new drawing.
 * scripts/render-diagrams.mjs computes the same key.
 */
export const DIAGRAMS_DIR = path.join(process.cwd(), "content", "diagrams");

export function diagramKey(source: string): string {
  return createHash("sha256")
    .update(`${pkg.dependencies.mermaid}\n${JSON.stringify(config)}\n${source}`)
    .digest("hex")
    .slice(0, 16);
}

/** The saved drawing for a diagram, or null when there isn't one yet. */
export function readDiagram(source: string, dir = DIAGRAMS_DIR): string | null {
  const file = path.join(/*turbopackIgnore: true*/ dir, `${diagramKey(source)}.svg`);
  return existsSync(/*turbopackIgnore: true*/ file) ? readFileSync(/*turbopackIgnore: true*/ file, "utf8") : null;
}
