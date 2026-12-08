/**
 * Which game builds the API still supports (docs/api.md, "Old game builds"). The game says which build it is in
 * its User-Agent ("Riffover/0.1.0-dev.11"). When a build is older than RIFFOVER_GAME_MIN_BUILD, every API
 * response tells it so, without refusing anything:
 *
 * - `Deprecation: @<unix seconds>` (RFC 9745): since when that build has been deprecated (RIFFOVER_GAME_DEPRECATED_AT,
 *   an ISO date; the moment it's read if unset).
 * - `Sunset: <HTTP date>` (RFC 8594): when riffover.com may stop serving it (RIFFOVER_GAME_SUNSET, an ISO date), if set.
 * - `Riffover-Minimum-Build: 14`: the build to update to, at least.
 * - `Link: <https://www.riffover.com/download>; rel="successor-version"`, and rel="deprecation" to the docs.
 *
 * Nothing is sent for local builds (no build number), other clients, or when RIFFOVER_GAME_MIN_BUILD isn't set.
 */

export type GameSupportConfig = { minBuild: number; deprecatedAt: Date | null; sunset: Date | null; download: string; docs: string };

const BUILD = /\bRiffover\/\d+\.\d+\.\d+-dev\.(\d+)\b/;

/** The dev build number in a game's User-Agent, or null (a local build, or not the game). */
export function gameBuild(userAgent: string | null): number | null {
  const m = userAgent ? BUILD.exec(userAgent) : null;
  return m ? Number(m[1]) : null;
}

function date(value: string | undefined): Date | null {
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d;
}

export function gameSupportConfig(env: Record<string, string | undefined> = process.env, site = "https://www.riffover.com", docs = ""): GameSupportConfig | null {
  const minBuild = Number(env.RIFFOVER_GAME_MIN_BUILD ?? "");
  if (!Number.isInteger(minBuild) || minBuild <= 0) return null;
  return { minBuild, deprecatedAt: date(env.RIFFOVER_GAME_DEPRECATED_AT), sunset: date(env.RIFFOVER_GAME_SUNSET), download: `${site}/download`, docs };
}

/** The headers for a request from this User-Agent, or none. */
export function gameSupportHeaders(userAgent: string | null, config: GameSupportConfig | null, now = new Date()): Record<string, string> {
  const build = gameBuild(userAgent);
  if (!config || build === null || build >= config.minBuild) return {};
  const since = config.deprecatedAt ?? now;
  const links = [`<${config.download}>; rel="successor-version"`];
  if (config.docs) links.push(`<${config.docs}>; rel="deprecation"; type="text/html"`);
  return {
    deprecation: `@${Math.floor(since.getTime() / 1000)}`,
    ...(config.sunset ? { sunset: config.sunset.toUTCString() } : {}),
    "riffover-minimum-build": String(config.minBuild),
    link: links.join(", "),
  };
}
