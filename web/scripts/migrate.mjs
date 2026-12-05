// Applies the migrations in ./drizzle to Postgres. Uses DATABASE_URL_UNPOOLED (a direct connection,
// which migrations need), falling back to DATABASE_URL. With neither set it does nothing, so local builds
// and local dev (PGlite, migrated on first use) are unaffected. Runs before `next build`, so every Vercel
// deployment migrates its database first; migrations only ever add, and each one runs once.
import path from "node:path";
import { fileURLToPath } from "node:url";
import pg from "pg";
import { drizzle } from "drizzle-orm/node-postgres";
import { migrate } from "drizzle-orm/node-postgres/migrator";

const url = process.env.DATABASE_URL_UNPOOLED || process.env.DATABASE_URL;
if (!url) {
  console.log("[migrate] No DATABASE_URL_UNPOOLED or DATABASE_URL: skipping database migrations.");
  process.exit(0);
}

const migrationsFolder = path.join(path.dirname(fileURLToPath(import.meta.url)), "..", "drizzle");
const client = new pg.Client({ connectionString: url });
try {
  await client.connect();
  await migrate(drizzle(client), { migrationsFolder });
  console.log("[migrate] Database is up to date.");
} catch (e) {
  console.error("[migrate] Failed:", e instanceof Error ? e.message : e);
  process.exitCode = 1;
} finally {
  await client.end().catch(() => {});
}
