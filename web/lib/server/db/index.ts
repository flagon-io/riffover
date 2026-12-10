import { mkdir } from "node:fs/promises";
import path from "node:path";
import type { PgDatabase, PgQueryResultHKT } from "drizzle-orm/pg-core";
import { env } from "../env";
import { schema } from "./schema";

/**
 * The database. With DATABASE_URL: Postgres over node-postgres (Neon's pooled connection string works on
 * Vercel). Without it (development and tests only): PGlite, Postgres compiled to WebAssembly, in
 * PGLITE_DIR, migrated on first use. Production refuses to start without DATABASE_URL.
 */
export type Db = PgDatabase<PgQueryResultHKT, typeof schema>;

const globalForDb = globalThis as unknown as { riffoverDb?: Promise<Db> };

export function getDb(): Promise<Db> {
  globalForDb.riffoverDb ??= open().catch((e) => {
    globalForDb.riffoverDb = undefined;
    throw e;
  });
  return globalForDb.riffoverDb;
}

export const migrationsFolder = path.join(process.cwd(), "drizzle");

async function open(): Promise<Db> {
  const url = env.databaseUrl();
  if (url) {
    const { Pool } = await import("pg");
    const { drizzle } = await import("drizzle-orm/node-postgres");
    // Idle connections are let go after 10 s, before the database's pooler closes them on us.
    const pool = new Pool({ connectionString: url, max: 5, idleTimeoutMillis: 10_000 });
    // An idle connection the server dropped anyway arrives here. Without a listener node-postgres rethrows it as an
    // uncaught exception and takes the function down; the pool has already discarded that client and opens a new one.
    pool.on("error", (e) => console.warn(`[db] idle connection closed: ${e.message}`));
    return drizzle(pool, { schema }) as unknown as Db;
  }
  if (env.isProd()) throw new Error("DATABASE_URL is not set. See web/.env.example.");

  const { PGlite } = await import("@electric-sql/pglite");
  // pg_trgm backs Explore search's typo tolerance (drizzle/0002_discover_search.sql creates it).
  const { pg_trgm } = await import("@electric-sql/pglite/contrib/pg_trgm");
  const { drizzle } = await import("drizzle-orm/pglite");
  const { migrate } = await import("drizzle-orm/pglite/migrator");
  const dir = env.pgliteDir();
  if (dir !== "memory://") await mkdir(path.dirname(path.resolve(dir)), { recursive: true });
  const client = new PGlite({ dataDir: dir === "memory://" ? undefined : path.resolve(dir), extensions: { pg_trgm } });
  const db = drizzle(client, { schema });
  await migrate(db, { migrationsFolder });
  return db as unknown as Db;
}
