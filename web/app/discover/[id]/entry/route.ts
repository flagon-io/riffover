import { communitySourceSong } from "@/lib/discover/source-song";
import { error, json } from "@/lib/server/http";
import { downloadUrl, getListing } from "@/lib/server/submissions";

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/**
 * GET /discover/:id/entry: an approved community upload as a source-protocol Song
 * (docs/search-protocol.md), for the game's riffover://community/:id links. Public, no session: only
 * approved uploads are ever answered (anything else is a 404, the same as an id that doesn't exist), and
 * only ones the game opens from a link (a notes.mid and a backing track; everything else, notes.chart and
 * packages included, installs from Discover in the game). File URLs are signed and last a
 * few minutes; the game fetches the entry again if it starts downloading later than that.
 */
export async function GET(request: Request, { params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!UUID.test(id)) return error(404, "Not Found");
  const listing = await getListing(id.toLowerCase()).catch(() => null);
  if (!listing || listing.status !== "approved") return error(404, "Not Found");
  if (!listing.files.some((f) => f.role === "chart" && f.format === "mid") || !listing.files.some((f) => f.role === "song"))
    return error(404, "The game opens only notes.mid uploads with a backing track from a link. Find this one in Discover in the game.");

  const origin = new URL(request.url).origin;
  const absolute = (u: string) => new URL(u, origin).toString();
  const urls: Record<string, string> = {};
  for (const f of listing.files) {
    const url = await downloadUrl(listing.id, f.role, true);
    if (url) urls[f.role] = absolute(url);
  }
  const page = `${origin}/discover/${listing.id}`;
  const song = communitySourceSong(listing, page, urls, urls.cover ? `${page}/files/cover` : null);
  return json(song, { headers: { "cache-control": "private, no-store" } });
}
