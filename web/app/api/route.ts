import { apiUrl, json, methodNotAllowed, preflight, route } from "@/lib/api";

/**
 * GET api.riffover.com: the API's resources, like GitHub's root: one absolute *_url per entry point,
 * named by what it returns (releases_url, charts_url, …). Only API resources belong here, not the
 * website's pages. Add each one as it ships, and to docs/api.md.
 */
const resources = (request: Request): Record<string, string> => ({
  // Riffover's official source (docs/search-protocol.md): the manifest, then /songs, /match, /suggest, /browse.
  explore_url: apiUrl(request, "/explore"),
  // Accounts and verified scores (docs/accounts-and-scores.md).
  device_authorizations_url: apiUrl(request, "/devices/authorizations"),
  device_tokens_url: apiUrl(request, "/devices/tokens"),
  current_user_url: apiUrl(request, "/me"),
  songlists_url: apiUrl(request, "/me/songlists"),
  songlists_sync_url: apiUrl(request, "/me/songlists/sync"),
  charts_url: apiUrl(request, "/me/charts"),
  share_url: apiUrl(request, "/me/share"),
  presence_url: apiUrl(request, "/me/presence"),
  friends_url: apiUrl(request, "/me/friends"),
  friend_ghost_url: apiUrl(request, "/me/friends/ghosts/{fingerprint}{?above}"),
  invites_url: apiUrl(request, "/me/invites"),
  following_shares_url: apiUrl(request, "/me/following/shares"),
  replays_url: apiUrl(request, "/replays"),
  player_url: apiUrl(request, "/players/{username}"),
  leaderboards_url: apiUrl(request, "/leaderboards{?song}"),
  weekly_leaderboard_url: apiUrl(request, "/leaderboards/week"),
  leaderboard_url: apiUrl(request, "/leaderboards/{fingerprint}"),
});

export const GET = route(({ request }) => json(resources(request), { headers: { "cache-control": "public, max-age=60, s-maxage=60" } }));
export const OPTIONS = preflight(["GET", "HEAD", "OPTIONS"]);

const notAllowed = methodNotAllowed(["GET", "HEAD", "OPTIONS"]);
export { notAllowed as POST, notAllowed as PUT, notAllowed as PATCH, notAllowed as DELETE };
