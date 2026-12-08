/** License ids and file formats, as every source names them. */

const PUBLIC_DOMAIN = new Set(["pd", "public-domain", "publicdomain", "pdm", "cc-pdm-1.0"]);

/**
 * Creative Commons, CC0 or public domain, from the license id alone (never from a name or a credit line):
 * what Explore calls free to download and keep.
 */
export function freeToKeep(licenseId: string): "cc" | "pd" | null {
  const id = licenseId.trim().toLowerCase();
  if (PUBLIC_DOMAIN.has(id)) return "pd";
  if (id.startsWith("cc0") || id.startsWith("cc-")) return "cc";
  return null;
}

/** Our license ids as SPDX ids ("cc-by-sa-4.0" → "CC-BY-SA-4.0", "mit" → "MIT"). Unknown ids pass through. */
export function spdxId(id: string) {
  const known: Record<string, string> = { mit: "MIT", "cc0-1.0": "CC0-1.0", "chart-only": "proprietary" };
  if (known[id]) return known[id];
  return /^cc-[a-z-]+-\d\.\d$/.test(id) ? id.toUpperCase() : id;
}

/** The protocol's format for a file, from its name: mid, chart, ini, sng, zip, ogg, png, jpg, txt. */
export function formatOf(name: string) {
  const ext = name.slice(name.lastIndexOf(".") + 1).toLowerCase();
  return ext === "midi" ? "mid" : ext === "jpeg" ? "jpg" : ext;
}
