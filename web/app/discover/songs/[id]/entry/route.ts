import { CATALOG_ID } from "@/lib/discover/catalog";
import { catalogSourceSong } from "@/lib/discover/source-song";
import { getCatalog } from "@/lib/server/catalog";
import { error, json } from "@/lib/server/http";

/**
 * GET /discover/songs/:id/entry: a song of the game's free catalog as a source-protocol Song
 * (docs/search-protocol.md), the same shape as a community upload's entry. Files are public on
 * content.riffover.com.
 */
export async function GET(_request: Request, { params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  if (!CATALOG_ID.test(id)) return error(404, "Not Found");
  const catalog = await getCatalog();
  if (!catalog) return error(503, "The song catalog can't be reached right now. Try again in a minute.");
  const song = catalog.songs.find((s) => s.id === id);
  if (!song) return error(404, "Not Found");
  return json(catalogSourceSong(song, catalog.base), { headers: { "cache-control": "public, max-age=300" } });
}
