import { randomUUID } from "node:crypto";
import { eq } from "drizzle-orm";
import { getDb } from "./db";
import { rateLimit } from "./db/schema";

/**
 * A fixed-window counter in the same table Better Auth's limiter uses, keyed "upload:<what>:<who>", so it
 * holds across serverless instances. Returns how long to wait when the limit is reached.
 */
export async function hit(key: string, max: number, windowSec: number): Promise<{ ok: true } | { ok: false; retryAfterSec: number }> {
  if (process.env.RIFFOVER_DISABLE_RATE_LIMIT === "1") return { ok: true };
  const db = await getDb();
  const now = Date.now();
  const windowMs = windowSec * 1000;
  const [row] = await db.select().from(rateLimit).where(eq(rateLimit.key, key)).limit(1);
  if (!row) {
    await db.insert(rateLimit).values({ id: randomUUID(), key, count: 1, lastRequest: now }).onConflictDoNothing();
    return { ok: true };
  }
  if (now - row.lastRequest > windowMs) {
    await db.update(rateLimit).set({ count: 1, lastRequest: now }).where(eq(rateLimit.key, key));
    return { ok: true };
  }
  if (row.count >= max) return { ok: false, retryAfterSec: Math.max(1, Math.ceil((row.lastRequest + windowMs - now) / 1000)) };
  await db.update(rateLimit).set({ count: row.count + 1 }).where(eq(rateLimit.key, key));
  return { ok: true };
}
