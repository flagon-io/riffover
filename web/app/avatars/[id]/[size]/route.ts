import { avatarFileKey } from "@/lib/server/avatars";
import { getStorage } from "@/lib/server/storage";

/**
 * GET /avatars/<id>/<size>: a player's avatar (512, 128 or 48 px WebP). The id is a hash of the image, so a URL
 * never changes what it shows: cached for a year, everywhere.
 */
export async function GET(_request: Request, { params }: { params: Promise<{ id: string; size: string }> }) {
  const { id, size } = await params;
  const key = avatarFileKey(id, size);
  const bytes = key ? await getStorage().get(key) : null;
  if (!bytes) return new Response("Not found", { status: 404, headers: { "cache-control": "public, max-age=60" } });
  return new Response(bytes as BodyInit, {
    headers: {
      "content-type": "image/webp",
      "cache-control": "public, max-age=31536000, immutable",
      "x-content-type-options": "nosniff",
      "content-security-policy": "default-src 'none'",
    },
  });
}
