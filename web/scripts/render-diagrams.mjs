/*
 * Draws the docs' diagrams (```mermaid blocks in ../docs/*.md) ahead of time: npm run diagrams.
 * Each is drawn in headless Chromium with the site's font (Instrument Sans) and theme (lib/mermaid-config.json),
 * and saved as content/diagrams/<key>.svg, the key computed as lib/diagrams.ts does. Drawings no doc uses any
 * more are deleted. Run it after editing a diagram; tests/docs.test.ts fails until every diagram has a drawing.
 */
import { createHash } from "node:crypto";
import { mkdirSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "@playwright/test";

const web = path.join(path.dirname(fileURLToPath(import.meta.url)), "..");
const docsDir = path.join(web, "..", "docs");
const outDir = path.join(web, "content", "diagrams");
const config = JSON.parse(readFileSync(path.join(web, "lib", "mermaid-config.json"), "utf8"));
const pkg = JSON.parse(readFileSync(path.join(web, "package.json"), "utf8"));
const font = readFileSync(path.join(web, "..", "game", "assets", "fonts", "InstrumentSans.ttf")).toString("base64");

const key = (source) =>
  createHash("sha256").update(`${pkg.dependencies.mermaid}\n${JSON.stringify(config)}\n${source}`).digest("hex").slice(0, 16);

/* A fenced block may be indented (inside a list); Markdown takes the fence's indent off each line. */
function blocks(markdown) {
  return Array.from(markdown.replace(/\r\n/g, "\n").matchAll(/^([ \t]*)```mermaid[ \t]*\n([\s\S]*?)^\1```/gm), (m) =>
    m[2]
      .split("\n")
      .map((l) => (l.startsWith(m[1]) ? l.slice(m[1].length) : l))
      .join("\n")
      .replace(/\n$/, ""),
  );
}

const sources = new Map();
for (const f of readdirSync(docsDir).filter((f) => f.endsWith(".md"))) {
  for (const s of blocks(readFileSync(path.join(docsDir, f), "utf8"))) sources.set(key(s), { source: s, file: f });
}

const browser = await chromium.launch();
try {
  const page = await browser.newPage();
  await page.setContent(
    `<!doctype html><style>@font-face{font-family:"Instrument Sans";src:url(data:font/ttf;base64,${font});font-weight:400 700}` +
      `:root{--font-instrument:"Instrument Sans"}body{margin:0;width:1200px;font-family:var(--font-instrument)}</style><body></body>`,
  );
  await page.addScriptTag({ path: path.join(web, "node_modules", "mermaid", "dist", "mermaid.min.js") });
  await page.evaluate(async (cfg) => {
    await Promise.all(["400", "700"].map((w) => document.fonts.load(`${w} 16px "Instrument Sans"`)));
    window.mermaid.initialize(cfg);
  }, config);
  mkdirSync(outDir, { recursive: true });
  for (const [k, { source, file }] of sources) {
    try {
      const svg = await page.evaluate(async ([id, src]) => (await window.mermaid.render(id, src)).svg, [`diagram-${k}`, source]);
      writeFileSync(path.join(outDir, `${k}.svg`), svg + "\n");
      console.log(`drew ${k} (${file})`);
    } catch (e) {
      console.error(`couldn't draw a diagram in ${file}: ${e.message}`);
      process.exitCode = 1;
    }
  }
} finally {
  await browser.close();
}

for (const f of readdirSync(outDir)) {
  if (!sources.has(f.replace(/\.svg$/, ""))) {
    rmSync(path.join(outDir, f));
    console.log(`removed ${f} (no doc uses it)`);
  }
}
