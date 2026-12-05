import { and, desc, eq, gt } from "drizzle-orm";
import { getDb } from "./db";
import { session } from "./db/schema";

/**
 * Website sign-ins (Better Auth sessions) for Settings → Devices. Game installs are device sessions
 * (devices.ts). Rows are read and removed by id, so session tokens never leave the server.
 */

export type BrowserSessionView = { id: string; userAgent: string | null; ipAddress: string | null; createdAt: Date; updatedAt: Date };

export async function listBrowserSessions(userId: string): Promise<BrowserSessionView[]> {
  const db = await getDb();
  return db
    .select({ id: session.id, userAgent: session.userAgent, ipAddress: session.ipAddress, createdAt: session.createdAt, updatedAt: session.updatedAt })
    .from(session)
    .where(and(eq(session.userId, userId), gt(session.expiresAt, new Date())))
    .orderBy(desc(session.updatedAt));
}

/** Signs one browser out. Only the owner's own sessions. */
export async function revokeBrowserSession(userId: string, id: string) {
  const db = await getDb();
  const done = await db
    .delete(session)
    .where(and(eq(session.id, id), eq(session.userId, userId)))
    .returning({ id: session.id });
  return done.length === 1;
}

/** "Firefox on Windows" from a user agent, or null when it says nothing useful. */
export function describeUserAgent(ua: string | null): string | null {
  if (!ua) return null;
  const browser = /Edg\//.test(ua)
    ? "Edge"
    : /OPR\/|Opera/.test(ua)
      ? "Opera"
      : /Firefox\//.test(ua)
        ? "Firefox"
        : /Chrome\//.test(ua)
          ? "Chrome"
          : /Safari\//.test(ua)
            ? "Safari"
            : null;
  const os = /iPhone|iPad|iPod/.test(ua)
    ? "iOS"
    : /Android/.test(ua)
      ? "Android"
      : /Windows/.test(ua)
        ? "Windows"
        : /Mac OS X|Macintosh/.test(ua)
          ? "macOS"
          : /CrOS/.test(ua)
            ? "ChromeOS"
            : /Linux/.test(ua)
              ? "Linux"
              : null;
  if (browser && os) return `${browser} on ${os}`;
  return browser ?? os;
}
