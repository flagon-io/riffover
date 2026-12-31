/**
 * How many copies of the game were opened, and played a song to its end: by day, week and month (UTC).
 * npm run counts, with a Cloudflare token that has Account Analytics: Read in .private/cloudflare.txt at the top of the
 * repository (git ignores it), or in CLOUDFLARE_API_TOKEN, which wins.
 */
import { existsSync, readFileSync } from "node:fs";

const tokenFile = new URL("../../../.private/cloudflare.txt", import.meta.url);
const token = process.env.CLOUDFLARE_API_TOKEN?.trim() || (existsSync(tokenFile) ? readFileSync(tokenFile, "utf8").replace(/^\uFEFF/, "").trim() : "");
const account = /^account_id = "(\w+)"/m.exec(readFileSync(new URL("../wrangler.toml", import.meta.url), "utf8"))?.[1];
if (!token || !account) {
  console.error("Put a Cloudflare token with Account Analytics: Read in .private/cloudflare.txt at the top of the repository, or in CLOUDFLARE_API_TOKEN.");
  process.exit(1);
}

// Columns as src/ping.ts writes them. _sample_interval: how many pings a stored row stands for.
const sql = `
  SELECT blob1 AS event, blob2 AS os, intDiv(toUInt32(timestamp), 86400) AS day,
    SUM(_sample_interval * double1) AS days, SUM(_sample_interval * double2) AS weeks, SUM(_sample_interval * double3) AS months
  FROM riffover_usage GROUP BY event, os, day FORMAT JSON`;

const response = await fetch(`https://api.cloudflare.com/client/v4/accounts/${account}/analytics_engine/sql`, {
  method: "POST",
  headers: { Authorization: `Bearer ${token}` },
  body: sql,
});
if (!response.ok) {
  console.error(`Cloudflare answered ${response.status}: ${await response.text()}`);
  process.exit(1);
}

type Row = { event: "opened" | "played"; os: string; day: number | string; days: number; weeks: number; months: number };
const { data } = (await response.json()) as { data: Row[] };

const iso = (day: number) => new Date(day * 86_400_000).toISOString().slice(0, 10);
const monday = (day: number) => day - ((day + 3) % 7); // day 0, 1970-01-01, was a Thursday

function table(title: string, last: number, period: (day: number) => string, count: (r: Row) => number): void {
  const rows = new Map<string, Record<string, number>>();
  for (const r of data) {
    const key = period(Number(r.day));
    const row = rows.get(key) ?? { opened: 0, played: 0, windows: 0, macos: 0, linux: 0 };
    row[r.event] += Number(count(r));
    if (r.event === "opened") row[r.os] += Number(count(r));
    rows.set(key, row);
  }
  console.log(`\n${title} (systems: of those opened)`);
  console.table(Object.fromEntries([...rows].sort(([a], [b]) => b.localeCompare(a)).slice(0, last)));
}

if (data.length === 0) console.log("Nothing counted yet.");
else {
  table("By day", 14, iso, (r) => r.days);
  table("By week, from Monday", 8, (d) => iso(monday(d)), (r) => r.weeks);
  table("By month", 4, (d) => iso(d).slice(0, 7), (r) => r.months);
}
