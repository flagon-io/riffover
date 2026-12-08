// Builds the song server as one executable per platform with `bun build --compile` (no runtime to install).
// Usage: node scripts/build.mjs [target...]   e.g. node scripts/build.mjs windows-x64
// Output: dist/riffover-song-server-<target>[.exe], plus dist/SHA256SUMS for the game to check its download against.
import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";

const TARGETS = ["windows-x64", "linux-x64", "linux-arm64", "darwin-x64", "darwin-arm64"];
const wanted = process.argv.slice(2).length ? process.argv.slice(2) : TARGETS;
const dist = join(import.meta.dirname, "..", "dist");
mkdirSync(dist, { recursive: true });
const sums = [];
for (const target of wanted) {
  if (!TARGETS.includes(target)) throw new Error(`unknown target ${target} (one of ${TARGETS.join(", ")})`);
  const name = `riffover-song-server-${target}${target.startsWith("windows") ? ".exe" : ""}`;
  const out = join(dist, name);
  const args = ["build", "src/main.ts", "--compile", "--minify", `--target=bun-${target}`, "--outfile", out];
  // On Windows, bun is usually a .cmd shim, which only runs through the shell.
  if (process.platform === "win32") execFileSync(`bun ${args.map((a) => `"${a}"`).join(" ")}`, { stdio: "inherit", cwd: join(import.meta.dirname, ".."), shell: true });
  else execFileSync("bun", args, { stdio: "inherit", cwd: join(import.meta.dirname, "..") });
  sums.push(`${createHash("sha256").update(readFileSync(out)).digest("hex")}  ${name}`);
}
writeFileSync(join(dist, "SHA256SUMS"), `${sums.join("\n")}\n`);
console.log(sums.join("\n"));
