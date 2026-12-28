import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { DOCS_DIR, groupDocs, listDocs, listImages, loadDoc, parseFrontmatter, readMeta, renderMarkdown, resolveHref } from "@/lib/docs";

const repo = "https://github.com/flagon-io/riffover";

describe("parseFrontmatter", () => {
  it("splits the YAML block from the body", () => {
    const { data, body } = parseFrontmatter("---\ntitle: Hello\norder: 2\n---\n# Hello\n");
    expect(data).toEqual({ title: "Hello", order: 2 });
    expect(body).toBe("# Hello\n");
  });

  it("handles CRLF line endings and a BOM", () => {
    const bom = String.fromCharCode(0xfeff);
    const { data, body } = parseFrontmatter(`${bom}---\r\ntitle: Hi\r\n---\r\nText`);
    expect(data).toEqual({ title: "Hi" });
    expect(body).toBe("Text");
  });

  it("returns no data when there's no block", () => {
    expect(parseFrontmatter("# Just markdown\n---\nnot: frontmatter\n").data).toBeNull();
  });

  it("rejects a block that isn't a mapping", () => {
    expect(() => parseFrontmatter("---\n- a\n- b\n---\n")).toThrow(/mapping/);
  });
});

describe("readMeta", () => {
  const fm = (extra = "") => `---\ntitle: Chart format\ndescription: The JSON.\nsection: Reference\norder: 3\n${extra}---\n# Chart format\n`;

  it("reads published docs", () => {
    expect(readMeta("Chart-Format.md", fm())).toEqual({
      slug: "chart-format",
      file: "Chart-Format.md",
      title: "Chart format",
      description: "The JSON.",
      section: "Reference",
      order: 3,
    });
  });

  it("leaves out docs without frontmatter and docs with publish: false", () => {
    expect(readMeta("ops.md", "# Ops\n")).toBeNull();
    expect(readMeta("ops.md", fm("publish: false\n"))).toBeNull();
  });

  it("fails loudly on bad frontmatter, naming the file", () => {
    expect(() => readMeta("bad.md", "---\ntitle: No description\nsection: Guides\n---\n")).toThrow(/docs\/bad\.md: frontmatter description/);
    expect(() => readMeta("bad.md", "---\ntitle: [unclosed\n---\n")).toThrow(/docs\/bad\.md/);
  });
});

describe("resolveHref", () => {
  const published = new Set(["chart-format", "importing-charts"]);

  it("points published docs at their pages, keeping anchors", () => {
    expect(resolveHref("chart-format.md", published)).toBe("/docs/chart-format");
    expect(resolveHref("./importing-charts.md#song-ini", published)).toBe("/docs/importing-charts#song-ini");
    expect(resolveHref("README.md", published)).toBe("/docs");
  });

  it("sends unpublished docs and other repo files to GitHub", () => {
    expect(resolveHref("explore-uploads.md", published)).toBe(`${repo}/blob/main/docs/explore-uploads.md`);
    expect(resolveHref("../tools/eval/README.md#songs", published)).toBe(`${repo}/blob/main/tools/eval/README.md#songs`);
    expect(resolveHref("../web/.env.example", published)).toBe(`${repo}/blob/main/web/.env.example`);
    expect(resolveHref("../game/src/Charts/", published)).toBe(`${repo}/tree/main/game/src/Charts`);
    expect(resolveHref("../tools/catalog", published)).toBe(`${repo}/tree/main/tools/catalog`);
  });

  it("serves images from /docs/images", () => {
    expect(resolveHref("images/chart-notes.svg", published)).toBe("/docs/images/chart-notes.svg");
    expect(resolveHref("./images/a.png", published)).toBe("/docs/images/a.png");
  });

  it("leaves absolute URLs, anchors and mail links alone", () => {
    for (const href of ["https://example.com/a.md", "#notes", "mailto:a@b.co", "//cdn.example.com/x.png"]) {
      expect(resolveHref(href, published)).toBe(href);
    }
  });
});

describe("renderMarkdown", () => {
  const published = new Set(["chart-format"]);

  it("rewrites links and images, and takes out the h1", async () => {
    const r = await renderMarkdown(
      "---\ntitle: T\n---\n# The title\n\nSee [the format](chart-format.md#notes), [ops](explore-uploads.md) and [x](https://x.dev).\n\n![Lanes](images/chart-notes.svg)\n",
      published,
    );
    expect(r.heading).toBe("The title");
    expect(r.html).not.toContain("<h1");
    expect(r.html).not.toContain("title: T");
    expect(r.html).toContain('href="/docs/chart-format#notes"');
    expect(r.html).toContain(`href="${repo}/blob/main/docs/explore-uploads.md"`);
    expect(r.html).toContain('href="https://x.dev" rel="noopener"');
    expect(r.html).toContain('src="/docs/images/chart-notes.svg"');
  });

  it("builds a table of contents with GitHub's heading ids", async () => {
    const r = await renderMarkdown("# T\n\n## Free songs (`game/src/Catalog/`)\n\n### song.ini\n\n#### Deep\n", published);
    expect(r.toc).toEqual([
      { id: "free-songs-gamesrccatalog", text: "Free songs (game/src/Catalog/)", depth: 2 },
      { id: "songini", text: "song.ini", depth: 3 },
    ]);
    expect(r.html).toContain('href="#songini"');
  });

  it("highlights code at build time and keeps diagrams for the client", async () => {
    const r = await renderMarkdown('```jsonc\n{ "a": 1 } // note\n```\n\n```mermaid\nflowchart TD\n  A --> B\n```\n', published);
    expect(r.html).toContain('class="code-block"');
    expect(r.html).toContain('data-lang="json"');
    expect(r.html).toMatch(/<span style="color:#[0-9A-Fa-f]{6}/);
    // Busy until the client draws it, with the line count that sizes its skeleton.
    expect(r.html).toContain('<pre class="mermaid" aria-busy="true" style="--diagram-lines: 2">flowchart TD\n  A --> B</pre>');
    expect(r.hasDiagrams).toBe(true);
  });

  it("serves every published diagram drawn ahead of time (run npm run diagrams after editing one)", async () => {
    let figures = 0;
    for (const d of listDocs()) {
      const doc = await loadDoc(d.slug);
      expect(doc?.hasDiagrams, `${d.file} has a diagram with no drawing in content/diagrams: run npm run diagrams`).toBe(false);
      figures += (doc?.html.match(/<figure class="diagram"><svg /g) ?? []).length;
      // Mermaid drops a font it can't read (it refuses var(...)) and draws in Arial without a word.
      for (const svg of doc?.html.match(/<figure class="diagram"><svg [\s\S]*?<\/svg>/g) ?? []) expect(svg, d.file).toContain("Instrument Sans");
    }
    expect(figures).toBeGreaterThan(0);
  });

  it("wraps tables so they can scroll", async () => {
    const r = await renderMarkdown("| a | b |\n| --- | --- |\n| 1 | 2 |\n", published);
    expect(r.html).toMatch(/<div class="table-wrap" tabindex="0"><table>/);
  });

  it("rewrites links inside tables too", async () => {
    const r = await renderMarkdown("| a | b |\n| --- | --- |\n| [Chart format](chart-format.md#notes) | [keys](../tools/fixtures/track-keys.json) |\n", published);
    expect(r.html).toContain('href="/docs/chart-format#notes"');
    expect(r.html).toContain(`href="${repo}/blob/main/tools/fixtures/track-keys.json"`);
    expect(r.html).toMatch(/<div class="table-wrap" tabindex="0"><table>/);
  });
});

describe("listDocs and loadDoc", () => {
  let dir: string;
  beforeAll(() => {
    dir = mkdtempSync(path.join(tmpdir(), "riffover-docs-"));
    mkdirSync(path.join(dir, "images"));
    writeFileSync(path.join(dir, "images", "a.svg"), "<svg/>");
    writeFileSync(path.join(dir, "images", "notes.txt"), "not an image");
    writeFileSync(path.join(dir, "README.md"), "---\ntitle: Index\ndescription: x\nsection: Guides\n---\n# Docs\n");
    writeFileSync(path.join(dir, "guide.md"), "---\ntitle: Guide\ndescription: A guide.\nsection: Guides\norder: 2\n---\n# A guide\n\n[Ref](ref.md) [Ops](ops.md)\n");
    writeFileSync(path.join(dir, "first.md"), "---\ntitle: First\ndescription: First.\nsection: Guides\norder: 1\n---\n# First\n");
    writeFileSync(path.join(dir, "ref.md"), "---\ntitle: Ref\ndescription: Reference.\nsection: Reference\n---\n# Ref\n");
    writeFileSync(path.join(dir, "extra.md"), "---\ntitle: Extra\ndescription: Extra.\nsection: Appendix\n---\n# Extra\n");
    writeFileSync(path.join(dir, "ops.md"), "# Ops, no frontmatter\n");
    writeFileSync(path.join(dir, "hidden.md"), "---\ntitle: Hidden\ndescription: h\nsection: Guides\npublish: false\n---\n# Hidden\n");
  });
  afterAll(() => rmSync(dir, { recursive: true, force: true }));

  it("lists published docs in section order, then by order", () => {
    expect(listDocs(dir).map((d) => d.slug)).toEqual(["first", "guide", "ref", "extra"]);
    expect(groupDocs(listDocs(dir)).map((g) => g.section)).toEqual(["Guides", "Reference", "Appendix"]);
  });

  it("renders a doc, linking only to published docs", async () => {
    const doc = await loadDoc("guide", dir);
    expect(doc?.heading).toBe("A guide");
    expect(doc?.html).toContain('href="/docs/ref"');
    expect(doc?.html).toContain(`href="${repo}/blob/main/docs/ops.md"`);
  });

  it("has no page for unpublished docs or the README", async () => {
    expect(await loadDoc("ops", dir)).toBeNull();
    expect(await loadDoc("hidden", dir)).toBeNull();
    expect(await loadDoc("readme", dir)).toBeNull();
  });

  it("lists only image files", () => {
    expect(listImages(dir)).toEqual(["a.svg"]);
  });

  it("is empty when there's no docs folder", () => {
    expect(listDocs(path.join(dir, "missing"))).toEqual([]);
  });
});

describe("the repo's docs", () => {
  it("all parse, and the internal ones stay off the site", () => {
    const slugs = listDocs(DOCS_DIR).map((d) => d.slug);
    expect(slugs).toContain("creating-content");
    expect(slugs).toContain("chart-format");
    expect(slugs).not.toContain("explore-uploads");
  });
});
