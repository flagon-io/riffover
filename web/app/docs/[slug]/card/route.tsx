import { cacheLife } from "next/cache";
import { ogContentType, ogImage } from "@/lib/og";
import { getDocs } from "../../data";

/**
 * A doc's share card, at /docs/<slug>/card (the doc's metadata points its Open Graph and Twitter images
 * here). A route handler rather than opengraph-image.tsx so it's built with the docs: the Markdown in
 * ../docs is only there at build time, and a card rendered on request fell back to a generic "Docs".
 */
export async function generateStaticParams() {
  return (await getDocs()).map((d) => ({ slug: d.slug }));
}

async function card(slug: string) {
  "use cache";
  cacheLife("max");
  const docs = await getDocs();
  // No docs folder means a runtime without the repo files: fail, so a revalidation keeps the card built with the site.
  if (!docs.length) throw new Error("docs/ isn't available; doc cards are built with the site");
  const doc = docs.find((d) => d.slug === slug);
  if (!doc) return null;
  return new Uint8Array(await (await ogImage({ title: doc.title, line: doc.description })).arrayBuffer());
}

export async function GET(_req: Request, { params }: { params: Promise<{ slug: string }> }) {
  const { slug } = await params;
  const bytes = await card(slug);
  if (!bytes) return new Response("Not found", { status: 404 });
  return new Response(bytes, { headers: { "Content-Type": ogContentType } });
}
