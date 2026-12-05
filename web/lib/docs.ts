import { readdirSync, readFileSync } from "node:fs";
import path from "node:path";
import rehypeShiki from "@shikijs/rehype";
import type { Element, ElementContent, Root as HastRoot } from "hast";
import { toString as hastToString } from "hast-util-to-string";
import rehypeRaw from "rehype-raw";
import rehypeSlug from "rehype-slug";
import rehypeStringify from "rehype-stringify";
import remarkGfm from "remark-gfm";
import remarkParse from "remark-parse";
import remarkRehype from "remark-rehype";
import type { BundledLanguage } from "shiki";
import { unified } from "unified";
import { visit } from "unist-util-visit";
import { parse as parseYaml } from "yaml";
import * as z from "zod";
import { readDiagram } from "./diagrams";
import { site } from "./site";

/**
 * The /docs section, built from the Markdown in the repo's docs/ folder (one level up from web/). docs/ is the
 * source of truth and reads on GitHub as it is; this turns it into pages at build time.
 *
 * A doc is published when it starts with a YAML frontmatter block (title, description, section, order). A doc
 * without one stays in the repo only, and so does one with `publish: false`. See docs/README.md.
 *
 * The files are read while the site builds (every docs page is prerendered), never on a request: the reads are
 * marked turbopackIgnore so the build doesn't trace the whole project into the server bundle. On a server with no
 * docs folder, the loaders return nothing and unknown pages 404.
 */

export const DOCS_DIR = path.join(process.cwd(), "..", "docs");

/** Where "Edit this page" and links to unpublished files point. */
export const repoBlob = `${site.repo}/blob/main`;
const repoTree = `${site.repo}/tree/main`;

/** Sidebar groups, in order. A section not listed here goes after these, alphabetically. */
export const sectionOrder = ["Guides", "Reference", "Developers"];

const frontmatterSchema = z.object({
  title: z.string().trim().min(1).max(80),
  description: z.string().trim().min(1).max(300),
  section: z.string().trim().min(1).max(40),
  order: z.number().int().default(100),
  publish: z.boolean().default(true),
});

export type DocMeta = {
  slug: string;
  /** File name in docs/, e.g. "chart-format.md". */
  file: string;
  title: string;
  description: string;
  section: string;
  order: number;
};

export type TocEntry = { id: string; text: string; depth: 2 | 3 };

export type Doc = DocMeta & {
  /** The page's h1, taken from the Markdown (the frontmatter title is the short name for navigation). */
  heading: string;
  html: string;
  toc: TocEntry[];
  /** Whether the page has diagrams for the client to draw. */
  hasDiagrams: boolean;
};

/** Splits a leading `---` YAML block off a Markdown file. No block: `data` is null. */
export function parseFrontmatter(source: string): { data: Record<string, unknown> | null; body: string } {
  const text = source.charCodeAt(0) === 0xfeff ? source.slice(1) : source;
  const m = text.match(/^---\r?\n([\s\S]*?)\r?\n---[ \t]*(?:\r?\n|$)/);
  if (!m) return { data: null, body: text };
  const data = parseYaml(m[1]) as unknown;
  if (data === null || typeof data !== "object" || Array.isArray(data)) throw new Error("frontmatter must be a YAML mapping");
  return { data: data as Record<string, unknown>, body: text.slice(m[0].length) };
}

/** The doc's metadata if it's published, else null. Bad frontmatter fails the build, naming the file. */
export function readMeta(file: string, source: string): DocMeta | null {
  let parsed;
  try {
    parsed = parseFrontmatter(source);
  } catch (e) {
    throw new Error(`docs/${file}: ${(e as Error).message}`);
  }
  if (!parsed.data) return null;
  const result = frontmatterSchema.safeParse(parsed.data);
  if (!result.success) {
    const issue = result.error.issues[0];
    throw new Error(`docs/${file}: frontmatter ${issue.path.join(".") || "block"}: ${issue.message}`);
  }
  const fm = result.data;
  if (!fm.publish) return null;
  return { slug: slugOf(file), file, title: fm.title, description: fm.description, section: fm.section, order: fm.order };
}

export const slugOf = (file: string) => file.replace(/\.md$/i, "").toLowerCase();

const isDocFile = (name: string) => /\.md$/i.test(name) && name.toLowerCase() !== "readme.md";

/** Every published doc, in sidebar order. A missing docs folder (a runtime with no repo files) is an empty list. */
export function listDocs(dir = DOCS_DIR): DocMeta[] {
  let names: string[];
  try {
    names = readdirSync(/*turbopackIgnore: true*/ dir);
  } catch {
    return [];
  }
  const docs = names
    .filter(isDocFile)
    .map((file) => readMeta(file, readFileSync(/*turbopackIgnore: true*/ path.join(/*turbopackIgnore: true*/ dir, file), "utf8").replaceAll("\r\n", "\n")))
    .filter((d): d is DocMeta => d !== null);
  return sortDocs(docs);
}

export function sortDocs(docs: DocMeta[]): DocMeta[] {
  const rank = (s: string) => {
    const i = sectionOrder.indexOf(s);
    return i === -1 ? sectionOrder.length : i;
  };
  return [...docs].sort(
    (a, b) => rank(a.section) - rank(b.section) || a.section.localeCompare(b.section) || a.order - b.order || a.title.localeCompare(b.title),
  );
}

/** The docs grouped by section, for the sidebar and the index. */
export function groupDocs(docs: DocMeta[]): { section: string; docs: DocMeta[] }[] {
  const groups: { section: string; docs: DocMeta[] }[] = [];
  for (const d of docs) {
    const last = groups.at(-1);
    if (last?.section === d.section) last.docs.push(d);
    else groups.push({ section: d.section, docs: [d] });
  }
  return groups;
}

/** Image files served at /docs/images/<name>, with their content types. */
export const imageTypes: Record<string, string> = {
  svg: "image/svg+xml",
  png: "image/png",
  jpg: "image/jpeg",
  jpeg: "image/jpeg",
  gif: "image/gif",
  webp: "image/webp",
};

export function listImages(dir = DOCS_DIR): string[] {
  try {
    return readdirSync(/*turbopackIgnore: true*/ path.join(dir, "images")).filter((n) => /^[\w.-]+$/.test(n) && imageTypes[n.split(".").pop()!.toLowerCase()]);
  } catch {
    return [];
  }
}

/**
 * Where a link in docs/<file> goes on the site. Relative links to a published doc become /docs/<slug> (keeping
 * the #anchor), README.md becomes /docs, images under images/ become /docs/images/<name>, and anything else
 * in the repo (code, unpublished docs, folders) goes to GitHub. Absolute URLs, #anchors and mailto: are left alone.
 */
export function resolveHref(href: string, published: ReadonlySet<string>): string {
  if (!href || href.startsWith("#") || /^[a-z][a-z0-9+.-]*:/i.test(href) || href.startsWith("//")) return href;
  const [pathPart, ...rest] = href.split("#");
  const hash = rest.length ? `#${rest.join("#")}` : "";
  const [filePart, query = ""] = pathPart.split("?");
  const search = query ? `?${query}` : "";
  // Resolve against docs/ as if on GitHub: "../tools/x" is the repo's tools/x.
  const resolved = path.posix.normalize(path.posix.join("docs", decodeURI(filePart)));
  if (resolved.startsWith("../")) return href; // points outside the repo; leave it be
  if (resolved.startsWith("docs/") && !resolved.slice(5).includes("/")) {
    const name = resolved.slice(5);
    if (name.toLowerCase() === "readme.md") return `/docs${hash}`;
    if (/\.md$/i.test(name) && published.has(slugOf(name))) return `/docs/${slugOf(name)}${hash}`;
  }
  if (resolved.startsWith("docs/images/") && !resolved.slice(12).includes("/")) return `/docs/images/${resolved.slice(12)}`;
  const isDir = filePart.endsWith("/") || !/\.[a-z0-9]+$/i.test(resolved.split("/").pop() ?? "");
  return `${isDir ? repoTree : repoBlob}/${encodeURI(resolved.replace(/\/$/, ""))}${search}${hash}`;
}

const languages: BundledLanguage[] = ["jsonc", "json", "js", "ts", "tsx", "jsx", "sh", "bash", "shell", "powershell", "sql", "csharp", "ini", "http", "yaml", "xml", "html", "css", "python", "toml", "md", "diff"];

function el(tagName: string, properties: Element["properties"], children: ElementContent[] = []): Element {
  return { type: "element", tagName, properties, children };
}

/**
 * Diagrams: a ```mermaid block becomes its saved drawing (lib/diagrams.ts), or <pre class="mermaid"> for the
 * client to draw when it has none yet. GitHub draws them itself.
 */
function rehypeMermaid(drawn: string[]) {
  return () => (tree: HastRoot) => {
    visit(tree, "element", (node: Element) => {
      if (node.tagName !== "pre") return;
      const code = node.children[0];
      if (code?.type !== "element" || code.tagName !== "code") return;
      const cls = (code.properties.className as string[] | undefined) ?? [];
      if (!cls.includes("language-mermaid")) return;
      const source = hastToString(code).replace(/\n$/, "");
      const svg = readDiagram(source);
      if (svg) {
        // A placeholder, swapped for the SVG once the HTML is a string (it's trusted, drawn from our own docs).
        drawn.push(svg);
        node.tagName = "figure";
        node.properties = { className: ["diagram"], dataDiagram: String(drawn.length - 1) };
        node.children = [];
        return;
      }
      // Not drawn yet: busy until the client draws it; the line count sizes the skeleton shown meanwhile.
      node.properties = { className: ["mermaid"], ariaBusy: "true", style: `--diagram-lines: ${source.split("\n").length}` };
      node.children = [{ type: "text", value: source }];
    });
  };
}

/**
 * Rewrites links and images (see resolveHref), marks external links, wraps tables so they scroll on their own,
 * adds a self-link to each h2/h3, collects the table of contents, and takes the h1 out for the page to render.
 */
function rehypeDocs(published: ReadonlySet<string>, out: { toc: TocEntry[]; heading: string; hasDiagrams: boolean }) {
  return () => (tree: HastRoot) => {
    visit(tree, "element", (node: Element, index, parent) => {
      if (node.tagName === "a" && typeof node.properties.href === "string") {
        const href = resolveHref(node.properties.href, published);
        node.properties.href = href;
        if (/^https?:/.test(href)) node.properties.rel = ["noopener"];
      } else if (node.tagName === "img" && typeof node.properties.src === "string") {
        node.properties.src = resolveHref(node.properties.src, published);
        node.properties.loading = "lazy";
        node.properties.decoding = "async";
      } else if (node.tagName === "pre" && (node.properties.className as string[] | undefined)?.includes("mermaid")) {
        out.hasDiagrams = true;
      } else if (node.tagName === "pre" && parent && index !== undefined) {
        // A code block gets a header with its language and a copy button (DocEnhancer wires the button up).
        const lang = node.properties.dataLang;
        const head: ElementContent[] = [
          el("span", { className: ["code-lang"] }, typeof lang === "string" ? [{ type: "text", value: lang }] : []),
          el("button", { type: "button", className: ["code-copy"], dataCopy: "" }, [{ type: "text", value: "Copy" }]),
        ];
        parent.children[index] = el("div", { className: ["code-block"] }, [el("div", { className: ["code-head"] }, head), node]);
        return "skip";
      } else if (node.tagName === "input" && node.properties.type === "checkbox") {
        // GFM task-list boxes: read-only, so say what the state means instead of leaving an unlabeled control.
        node.properties.ariaLabel = node.properties.checked ? "Done" : "Not done yet";
      } else if (node.tagName === "table" && parent && index !== undefined) {
        // An empty corner cell (a row-label column) is a data cell, not a header with no name.
        visit(node, "element", (cell: Element) => {
          if (cell.tagName === "th" && !hastToString(cell).trim()) cell.tagName = "td";
        });
        // No "skip": the walk goes on into the table, so links in its cells are rewritten like any other.
        parent.children[index] = el("div", { className: ["table-wrap"], tabIndex: 0 }, [node]);
      } else if (node.tagName === "h1" && parent && index !== undefined && !out.heading) {
        out.heading = hastToString(node).trim();
        parent.children.splice(index, 1);
        return index;
      } else if ((node.tagName === "h2" || node.tagName === "h3") && typeof node.properties.id === "string") {
        const id = node.properties.id;
        const text = hastToString(node).trim();
        out.toc.push({ id, text, depth: node.tagName === "h2" ? 2 : 3 });
        node.children.push(
          el("a", { href: `#${id}`, className: ["heading-anchor"], ariaLabel: `Link to “${text}”` }, [{ type: "text", value: "#" }]),
        );
      }
    });
  };
}

/** Turns a doc's Markdown (frontmatter included or not) into HTML, its table of contents and its h1. */
export async function renderMarkdown(source: string, published: ReadonlySet<string>) {
  const { body } = parseFrontmatter(source);
  const out = { toc: [] as TocEntry[], heading: "", hasDiagrams: false };
  const drawn: string[] = [];
  const file = await unified()
    .use(remarkParse)
    .use(remarkGfm)
    // Docs are trusted repo content, and inline HTML that GitHub renders (<kbd>, <br>, <details>) should work here too.
    .use(remarkRehype, { allowDangerousHtml: true })
    .use(rehypeRaw)
    .use(rehypeSlug)
    .use(rehypeMermaid(drawn))
    .use(rehypeShiki, {
      theme: "vesper",
      // Vesper's comments are translucent gray, too faint on this background for AA contrast.
      colorReplacements: { "#8b8b8b94": "#a39fae", "#8B8B8B94": "#a39fae" },
      langs: languages,
      fallbackLanguage: "text",
      defaultLanguage: "text",
      addLanguageClass: true,
      transformers: [
        {
          pre(node) {
            const lang = this.options.lang;
            if (lang && lang !== "text") node.properties.dataLang = lang === "jsonc" ? "json" : lang;
            node.properties.tabindex = "0";
          },
        },
      ],
    })
    .use(rehypeDocs(published, out))
    .use(rehypeStringify)
    .process(body);
  const html = String(file).replace(/<figure class="diagram" data-diagram="(\d+)"><\/figure>/g, (_, i: string) => `<figure class="diagram">${drawn[Number(i)]}</figure>`);
  return { html, ...out };
}

/** One published doc, rendered. Null when there's no such published doc. */
export async function loadDoc(slug: string, dir = DOCS_DIR): Promise<Doc | null> {
  const docs = listDocs(dir);
  const meta = docs.find((d) => d.slug === slug);
  if (!meta) return null;
  const source = readFileSync(/*turbopackIgnore: true*/ path.join(/*turbopackIgnore: true*/ dir, meta.file), "utf8").replaceAll("\r\n", "\n"); // a Windows checkout reads the same as any other
  const rendered = await renderMarkdown(source, new Set(docs.map((d) => d.slug)));
  return { ...meta, ...rendered, heading: rendered.heading || meta.title };
}
