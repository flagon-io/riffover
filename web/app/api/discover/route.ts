import { PROTOCOL } from "@/lib/discover/protocol";
import { CACHE, readOnly, sourceRoute } from "@/lib/server/discover-api";

/**
 * GET api.riffover.com/discover: the manifest of Riffover's official source (docs/search-protocol.md). The
 * game ships with this source preinstalled; anyone else's source answers the same way at its own URL.
 */
export const GET = sourceRoute(CACHE.manifest, async ({ site }) => ({
  protocol: PROTOCOL,
  name: "Riffover",
  description: "Riffover's own listings: free, openly licensed songs from the catalog, and community charts and songs reviewed before they're listed.",
  homepage: `${site}/discover`,
  contact: "https://github.com/flagon-io/riffover/issues",
  policies: { terms: `${site}/terms`, content: `${site}/content-policy` },
  capabilities: ["search", "match", "suggest", "browse"],
  delivers: ["chart", "package"],
}));

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
