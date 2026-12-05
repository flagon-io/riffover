// Makes an account an admin (or takes it away with --revoke):
//   npm run admin:grant -- <username or email> [--revoke]
// Against DATABASE_URL_UNPOOLED / DATABASE_URL when set, otherwise the local PGlite database in
// PGLITE_DIR (default .data/pglite). Stop `next dev` first when using PGlite: it allows one process at a time.
// Admin tools also need two-factor auth turned on for the account.
import path from "node:path";

const args = process.argv.slice(2);
const revoke = args.includes("--revoke");
const who = args.find((a) => !a.startsWith("--"));
if (!who) {
  console.error("Usage: npm run admin:grant -- <username or email> [--revoke]");
  process.exit(1);
}
const role = revoke ? "user" : "admin";
const sql = `update "user" set role = $1, updated_at = now() where lower(email) = lower($2) or username = lower($2) returning username, email`;

const url = process.env.DATABASE_URL_UNPOOLED || process.env.DATABASE_URL;
let rows;
if (url) {
  const pg = (await import("pg")).default;
  const client = new pg.Client({ connectionString: url });
  await client.connect();
  rows = (await client.query(sql, [role, who])).rows;
  await client.end();
} else {
  const { PGlite } = await import("@electric-sql/pglite");
  const db = new PGlite(path.resolve(process.env.PGLITE_DIR || ".data/pglite"));
  rows = (await db.query(sql, [role, who])).rows;
  await db.close();
}
if (rows.length === 0) {
  console.error(`No account with the username or email "${who}".`);
  process.exit(1);
}
for (const r of rows) console.log(`${r.username ?? "(no username)"} <${r.email}> is now ${role === "admin" ? "an admin" : "a regular user"}.`);
