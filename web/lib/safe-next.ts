/** Only follow `next` to a page on this site. Shared by the auth forms (client) and the auth pages (server). */
export function safeNext(next: string | null | undefined, fallback = "/settings") {
  return next && next.startsWith("/") && !next.startsWith("//") && !next.startsWith("/\\") ? next : fallback;
}
