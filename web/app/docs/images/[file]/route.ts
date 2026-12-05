import { readFile } from "node:fs/promises";
import path from "node:path";
import { cacheLife } from "next/cache";
import { DOCS_DIR, imageTypes, listImages } from "@/lib/docs";

/** docs/images, served at /docs/images/<name> so the docs' relative image paths work on the site. Built at build time. */
export function generateStaticParams() {
  return listImages().map((file) => ({ file }));
}

async function image(file: string) {
  "use cache";
  cacheLife("max");
  if (!listImages().includes(file)) return null;
  return new Uint8Array(await readFile(/*turbopackIgnore: true*/ path.join(DOCS_DIR, "images", file)));
}

export async function GET(_req: Request, { params }: { params: Promise<{ file: string }> }) {
  const { file } = await params;
  const bytes = await image(file);
  if (!bytes) return new Response("Not found", { status: 404 });
  return new Response(bytes, {
    headers: {
      "Content-Type": imageTypes[file.split(".").pop()!.toLowerCase()],
      "Content-Security-Policy": "default-src 'none'; style-src 'unsafe-inline'",
    },
  });
}
