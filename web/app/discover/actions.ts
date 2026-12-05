"use server";

import { headers } from "next/headers";
import { searchKeys } from "@/lib/server/discover-search";
import { hit } from "@/lib/server/rate-limit";

/**
 * The Discover page's search box: the same server-side search as the official source's /songs (full-text
 * plus pg_trgm typo tolerance, lib/server/discover-search.ts). Returns the matching listings' keys, best
 * first; the page keeps filtering, sorting and the URL state on the client. Null when search is
 * unavailable (rate-limited or the database is down): the page then matches words locally, as before.
 */
export async function searchDiscover(q: string): Promise<string[] | null> {
  const query = q.trim().slice(0, 100);
  if (!query) return [];
  const h = await headers();
  const who = (h.get("x-forwarded-for")?.split(",")[0] ?? h.get("x-real-ip") ?? "unknown").trim();
  try {
    const limit = await hit(`discover-page:${who}`, 300, 60);
    if (!limit.ok) return null;
    return await searchKeys(query);
  } catch (e) {
    console.error("[discover] search", e);
    return null;
  }
}
