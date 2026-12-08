import { createHash } from "node:crypto";
import { mkdirSync, mkdtempSync, rmSync, utimesSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { ProtocolSong } from "../src/protocol";
import { parseArgs, startServer } from "../src/server";
import { inflateRawSync } from "node:zlib";
import { zipFolder } from "../src/formats/folder";
import { makeDotChart, makeMidi, makeOgg, makePng, makeSng, makeSongIni, songFolder, text } from "./fixtures";

/* The song server end to end: song folders on disk, served over HTTP the way the game will fetch them. */

const dir = mkdtempSync(join(tmpdir(), "riffover-source-"));
const songs = join(dir, "Songs");
let server: Awaited<ReturnType<typeof startServer>>;
let base = "";

function write(folder: string, files: { name: string; data: Uint8Array }[]) {
  mkdirSync(folder, { recursive: true });
  for (const f of files) writeFileSync(join(folder, f.name), f.data);
}

beforeAll(async () => {
  write(join(songs, "Sectoid - Feelings"), [...songFolder({ audio: true }), { name: "album.png", data: makePng() }, { name: "setup.exe", data: text("nope") }]);
  write(join(songs, "Plain Stems"), [
    { name: "song.ini", data: makeSongIni({ name: "Armygeddon", artist: "Muldjord", song_length: 197000 }) },
    { name: "notes.mid", data: makeMidi() },
    { name: "song.ogg", data: makeOgg() },
    { name: "guitar.ogg", data: makeOgg() },
    { name: "album.jpg", data: new Uint8Array([0xff, 0xd8, 0xff, 0xe0, 1, 2, 3]) },
  ]);
  write(join(songs, "Packs", "Chart Only"), [{ name: "notes.chart", data: makeDotChart({ name: "Cool Rock", artist: "Kevin MacLeod" }) }]);
  write(join(songs, "Broken"), [{ name: "notes.mid", data: text("not midi") }]);
  write(join(songs, ".hidden", "Secret"), songFolder());
  write(join(songs, "Packs"), [
    {
      name: "Metal Madness.sng",
      data: makeSng(
        [
          ["name", "Metal Madness"],
          ["artist", "Sectoid"],
        ],
        [
          { name: "notes.chart", data: makeDotChart({ name: "Metal Madness", artist: "Sectoid" }) },
          { name: "song.ogg", data: makeOgg() },
        ],
      ),
    },
  ]);
  server = await startServer({ folders: [songs], port: 0, host: "127.0.0.1", name: "Sam's songs", rescanSec: 0, data: join(dir, "data"), share: false, unlink: false, api: "", relay: "" }, () => {});
  base = `http://127.0.0.1:${server.port}`;
});

afterAll(async () => {
  await server?.close();
  rmSync(dir, { recursive: true, force: true });
});

const get = (path: string, init?: RequestInit) => fetch(`${base}${path}`, init);
const items = async (path: string) => ((await (await get(path)).json()) as { items: ProtocolSong[] }).items;

describe("the song server", () => {
  it("answers the manifest with the protocol, its name and the rights reminder", async () => {
    const res = await get("/");
    expect(res.headers.get("access-control-allow-origin")).toBe("*");
    const m = (await res.json()) as Record<string, unknown>;
    expect(m).toMatchObject({ protocol: "riffover-source/1", name: "Sam's songs", capabilities: ["search", "match", "suggest", "browse"] });
    expect(m.description).toContain("Only share songs you have the rights to share");
  });

  it("lists song folders and .sng files, skipping broken and hidden ones", async () => {
    const all = await items("/songs");
    expect(all.map((s) => s.title).sort()).toEqual(["Armygeddon", "Cool Rock", "Feelings", "Metal Madness"]);
    const plain = all.find((s) => s.title === "Armygeddon")!;
    expect(plain).toMatchObject({ artist: "Muldjord", durationSec: 197 });
    expect(plain.files.map((f) => [f.role, f.format]).sort()).toEqual([["chart", "mid"], ["cover", "jpg"], ["guitar", "ogg"], ["ini", "ini"], ["song", "ogg"]]);
    expect(plain.cover).toBe(`${base}/files/${plain.id}/cover`);
    const feelings = all.find((s) => s.title === "Feelings")!;
    expect(feelings).toMatchObject({ artist: "Sectoid", album: "Demo Tape", charter: "Jo", durationSec: 184 });
    expect(feelings.parts.drums?.expert_plus).toBeGreaterThan(0);
    // drums_1.ogg has no role of its own, so the whole folder goes as one zip (its cover beside it for the listing).
    expect(feelings.files.map((f) => [f.role, f.format]).sort()).toEqual([["cover", "png"], ["package", "zip"]]);
    const sng = all.find((s) => s.title === "Metal Madness")!;
    expect(sng.files.map((f) => [f.role, f.format])).toEqual([["package", "sng"]]);
  });

  it("serves each file with the sha256 it listed, and byte ranges", async () => {
    const [feelings] = await items("/songs?q=armygeddon");
    for (const f of feelings.files) {
      const res = await fetch(f.url);
      expect(res.status).toBe(200);
      const bytes = new Uint8Array(await res.arrayBuffer());
      expect(bytes.length).toBe(f.size);
      expect(createHash("sha256").update(bytes).digest("hex")).toBe(f.sha256);
    }
    const song = feelings.files.find((f) => f.role === "song")!;
    const part = await fetch(song.url, { headers: { range: "bytes=0-9" } });
    expect(part.status).toBe(206);
    expect((await part.arrayBuffer()).byteLength).toBe(10);
  });

  it("sends a folder with extra stems whole, as a zip the game's archive checks accept", async () => {
    const [feelings] = await items("/songs?q=feelings");
    const pkg = feelings.files.find((f) => f.role === "package")!;
    const bytes = new Uint8Array(await (await fetch(pkg.url)).arrayBuffer());
    expect(bytes.length).toBe(pkg.size);
    expect(createHash("sha256").update(bytes).digest("hex")).toBe(pkg.sha256);
    const inside = zipFolder(bytes, async (d) => new Uint8Array(inflateRawSync(d)), true);
    expect(inside.map((f) => f.name).sort()).toEqual(["album.png", "drums_1.ogg", "license.txt", "notes.mid", "song.ini", "song.ogg"]);
    for (const f of inside) await f.read(0); // checks every CRC
    const again = new Uint8Array(await (await fetch(pkg.url)).arrayBuffer());
    expect(createHash("sha256").update(again).digest("hex")).toBe(pkg.sha256);
  });

  it("only serves files it found, by role", async () => {
    const [feelings] = await items("/songs?q=feelings");
    expect((await get(`/files/${feelings.id}/drums`)).status).toBe(404);
    expect((await get(`/files/${feelings.id}/chart`)).status).toBe(404);
    expect((await get(`/files/${feelings.id}/..%2F..%2Fsetup.exe`)).status).toBe(404);
    expect((await get("/files/nope/chart")).status).toBe(404);
  });

  it("finds, matches and suggests from the same search as Riffover's own source", async () => {
    expect((await items("/songs?q=feelngs")).map((s) => s.title)).toEqual(["Feelings"]);
    expect((await items("/match?artist=Sectoid&title=Feelings&duration_sec=184.5")).map((s) => s.title)).toEqual(["Feelings"]);
    const s = (await (await get("/suggest?q=metal")).json()) as { suggestions: string[] };
    expect(s.suggestions).toEqual(["Sectoid — Metal Madness"]);
    expect((await items("/songs?delivers=chart")).map((s) => s.title)).toEqual(["Cool Rock"]);
  });

  it("refuses a file that changed since the scan, and picks it up on the next", async () => {
    const [feelings] = await items("/songs?q=feelings");
    const ini = join(songs, "Sectoid - Feelings", "song.ini");
    writeFileSync(ini, "[song]\nname = Feelings (Live)\nartist = Sectoid\n");
    utimesSync(ini, new Date(), new Date(Date.now() + 5000));
    expect((await get(`/files/${feelings.id}/package`)).status).toBe(409);
    await server.library.scan();
    const [again] = await items("/songs?q=feelings");
    expect(again.title).toBe("Feelings (Live)");
    expect(again.id).toBe(feelings.id);
    expect((await get(`/files/${feelings.id}/package`)).status).toBe(200);
  });

  it("refuses writes and answers preflights", async () => {
    expect((await get("/songs", { method: "POST" })).status).toBe(405);
    expect((await get("/songs", { method: "OPTIONS" })).status).toBe(204);
    expect((await get("/songs?limit=0")).status).toBe(422);
  });
});

describe("options", () => {
  it("takes folders and options from the command line or the environment", () => {
    const cfg = parseArgs(["--port", "9000", "--name", "Sam", "a"], {});
    expect(cfg).toMatchObject({ port: 9000, name: "Sam" });
    expect("folders" in cfg && cfg.folders.length).toBe(1);
    expect(parseArgs([], { RIFFOVER_SONGS: "x", PORT: "7000" })).toMatchObject({ port: 7000 });
    expect(parseArgs([], {})).toHaveProperty("error");
    expect(parseArgs(["--bogus"], {})).toHaveProperty("error");
    expect(parseArgs(["--help"], {})).toHaveProperty("help");
  });
});
