import { CAPABILITIES } from "@riffover/source/endpoints";
import { PROTOCOL } from "@riffover/source/protocol";
import { CACHE, readOnly, sourceRoute } from "@/lib/server/explore-api";
import { site as riffover } from "@/lib/site";

/**
 * GET api.riffover.com/explore: the manifest of Riffover's official source (docs/search-protocol.md). The
 * game ships with this source preinstalled; anyone else's source answers the same way at its own URL.
 */
export const GET = sourceRoute(CACHE.manifest, async ({ site }) => ({
  protocol: PROTOCOL,
  name: "Riffover",
  description: "Riffover's own listings: free, openly licensed songs from the catalog, and community charts and songs reviewed before they're listed.",
  homepage: `${site}/explore`,
  contact: "https://github.com/flagon-io/riffover/issues",
  policies: { terms: riffover.company.terms, content: `${site}/content-policy` },
  capabilities: CAPABILITIES,
  delivers: ["chart", "package"],
}));

export const { OPTIONS, POST, PUT, PATCH, DELETE } = readOnly();
