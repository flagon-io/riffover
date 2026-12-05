import { defineConfig } from "drizzle-kit";

/** `npm run db:generate` writes a migration for changes to the schema; scripts/migrate.mjs applies them. */
export default defineConfig({
  dialect: "postgresql",
  schema: "./lib/server/db/schema.ts",
  out: "./drizzle",
  dbCredentials: { url: process.env.DATABASE_URL_UNPOOLED ?? process.env.DATABASE_URL ?? "" },
});
