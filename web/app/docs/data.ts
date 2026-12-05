import { cacheLife } from "next/cache";
import { listDocs, loadDoc } from "@/lib/docs";

/**
 * The docs, read from ../docs while the site builds. Cached for good: every doc page is prerendered, so the
 * Markdown is never read on a request. Editing a doc needs a new build (in dev, a restart).
 */
export async function getDocs() {
  "use cache";
  cacheLife("max");
  return listDocs();
}

export async function getDoc(slug: string) {
  "use cache";
  cacheLife("max");
  return loadDoc(slug);
}
