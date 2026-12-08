import { createHash } from "node:crypto";
import { createReadStream } from "node:fs";
import { mkdir, open, readdir, readFile, stat, writeFile } from "node:fs/promises";
import { dirname, join, relative, sep } from "node:path";
import { analyzeFolder, EXECUTABLE, extOf, type FolderFile, isAudioFile, PACKAGE_TYPES, sngFolder } from "./formats/folder";
import { songMeta, type SongMeta } from "./formats/ini";
import type { ChartSummary } from "./chart-stats";
import { formatOf } from "./licenses";
import { partsOf, type ProtocolFile, type ProtocolSong, type SearchDoc, searchDoc } from "./protocol";
import { SongIndex } from "./song-index";
import { crc32Final, crc32Update, type ZipInput, zipChunks, zipSize } from "./zip-writer";

/**
 * Song folders on disk as a source: what the song server players run lists. Each folder with a
 * notes.mid or notes.chart is one song (its song.ini, audio stems and album art go with it), and each .sng
 * file is one song (sent whole, as a package). Files are only ever served from folders the scan found,
 * by role, never by a path from a request.
 *
 * Only what the game would install is listed: the protocol's roles and formats, within its size limits
 * (docs/search-protocol.md), 16 files at most. A folder with audio the protocol has no role for (drums split
 * into drums_1…drums_4, a crowd track) is sent whole instead, as a zip package built on the fly, so nothing
 * of the song is lost. sha256s are worked out once per file and kept in a cache
 * file keyed by path, size and modification time, so a rescan of a big library is quick.
 */

const MB = 1024 * 1024;
const LIMITS = { chart: 2 * MB, audio: 50 * MB, image: 5 * MB, text: 256 * 1024, package: 200 * MB };
const AUDIO_ROLES = ["song", "guitar", "bass", "drums", "vocals", "keys", "rhythm"];
const AUDIO_FORMATS = ["ogg", "opus", "mp3"];
const MAX_FILES = 16;
const MAX_DEPTH = 8;
/** Folders never walked into: hidden ones, and what operating systems and tools leave around. */
const SKIP_DIR = /^(\.|\$|node_modules$|__MACOSX$|System Volume Information$)/i;

export type LibraryFile = {
  role: string;
  format: string;
  path: string;
  size: number;
  sha256: string;
  mtimeMs: number;
  /** For a folder sent as a zip: the files in it, as they were when it was listed. */
  zip?: (ZipInput & { mtimeMs: number })[];
};

/** One song found on disk. `id` is stable for as long as the folder keeps its place in the library. */
export type LibrarySong = { id: string; root: string; folder: string; song: ProtocolSong; files: LibraryFile[]; doc: SearchDoc };

export type ScanReport = { songs: LibrarySong[]; skipped: { path: string; reason: string }[] };

type Hashed = { size: number; mtimeMs: number; sha256: string; crc32: number };
type HashCache = Record<string, Hashed>;

/** A song's id: from where it sits under its library folder, so it's the same on every scan and every restart. */
export function songId(root: string, folder: string) {
  const rel = relative(root, folder).split(sep).join("/").toLowerCase();
  return createHash("sha256").update(`${root.toLowerCase()}\n${rel}`).digest("base64url").slice(0, 22);
}

async function hashFile(path: string): Promise<{ sha256: string; crc32: number }> {
  const hash = createHash("sha256");
  let crc = 0xffffffff;
  for await (const chunk of createReadStream(path)) {
    hash.update(chunk as Buffer);
    crc = crc32Update(crc, chunk as Buffer);
  }
  return { sha256: hash.digest("hex"), crc32: crc32Final(crc) };
}

/** Reads at most `max` bytes of a file (charts and song.ini are small; a bigger one is refused, not truncated). */
async function readLimited(path: string, max: number): Promise<Uint8Array> {
  const h = await open(path, "r");
  try {
    const { size } = await h.stat();
    if (max && size > max) throw new Error(`${path} is larger than allowed`);
    const buf = new Uint8Array(size);
    await h.read(buf, 0, size, 0);
    return buf;
  } finally {
    await h.close();
  }
}

/** The role and format a file of a song folder is served as, or null when the game wouldn't take it. */
export function roleOf(name: string): { role: string; format: string; limit: number } | null {
  const lower = name.toLowerCase();
  const ext = extOf(lower);
  const stem = lower.slice(0, -(ext.length + 1));
  const format = formatOf(lower);
  if (lower === "notes.mid" || lower === "notes.midi") return { role: "chart", format: "mid", limit: LIMITS.chart };
  if (lower === "notes.chart") return { role: "chart", format: "chart", limit: LIMITS.chart };
  if (lower === "song.ini") return { role: "ini", format: "ini", limit: LIMITS.text };
  if (/^album\.(png|jpe?g)$/.test(lower)) return { role: "cover", format, limit: LIMITS.image };
  if ((stem === "license" || stem === "readme") && ext === "txt") return { role: stem, format: "txt", limit: LIMITS.text };
  if (AUDIO_ROLES.includes(stem) && AUDIO_FORMATS.includes(ext)) return { role: stem, format, limit: LIMITS.audio };
  return null;
}

type Found = { kind: "folder"; dir: string; names: string[] } | { kind: "sng"; path: string };

/** Song folders and .sng files under a library folder. */
async function find(root: string, onSkip: (path: string, reason: string) => void): Promise<Found[]> {
  const out: Found[] = [];
  const walk = async (dir: string, depth: number) => {
    let entries;
    try {
      entries = await readdir(dir, { withFileTypes: true });
    } catch (e) {
      onSkip(dir, `it can't be read (${(e as NodeJS.ErrnoException).code ?? "error"})`);
      return;
    }
    const files = entries.filter((e) => e.isFile()).map((e) => e.name);
    if (files.some((n) => /^notes\.(mid|midi|chart)$/i.test(n))) out.push({ kind: "folder", dir, names: files });
    for (const n of files) if (extOf(n) === "sng") out.push({ kind: "sng", path: join(dir, n) });
    if (depth >= MAX_DEPTH) return;
    for (const e of entries) if (e.isDirectory() && !SKIP_DIR.test(e.name)) await walk(join(dir, e.name), depth + 1);
  };
  await walk(root, 0);
  return out;
}

export type LibraryOptions = {
  /** Library folders to share. */
  roots: string[];
  /** Where to keep the sha256 cache; none keeps it in memory only. */
  cacheFile?: string;
  /** The license line for songs that don't say (song folders rarely do). */
  license?: { id: string; name: string; url: string };
  /** Logs what was skipped and why. */
  log?: (line: string) => void;
};

const DEFAULT_LICENSE = { id: "unknown", name: "Shared by a friend: check the song's own credits", url: "" };

/** Song folders as a source: scans the library folders, keeps an index, serves the files it found. */
export class Library {
  private songs = new Map<string, LibrarySong>();
  private cache: HashCache = {};
  private cacheLoaded = false;
  private current = new SongIndex([]);
  private scanning: Promise<ScanReport> | null = null;
  scannedAt: Date | null = null;

  constructor(private readonly opts: LibraryOptions) {}

  index() {
    return this.current;
  }

  get(id: string) {
    return this.songs.get(id) ?? null;
  }

  /** Scans every library folder again. One scan at a time; a call during a scan waits for it. */
  scan(): Promise<ScanReport> {
    this.scanning ??= this.doScan().finally(() => (this.scanning = null));
    return this.scanning;
  }

  private async loadCache() {
    if (this.cacheLoaded || !this.opts.cacheFile) return;
    this.cacheLoaded = true;
    try {
      this.cache = JSON.parse(await readFile(this.opts.cacheFile, "utf8")) as HashCache;
    } catch {
      this.cache = {};
    }
  }

  private async saveCache(used: HashCache) {
    this.cache = used;
    if (!this.opts.cacheFile) return;
    await mkdir(dirname(this.opts.cacheFile), { recursive: true });
    await writeFile(this.opts.cacheFile, JSON.stringify(used));
  }

  private async hashed(path: string, used: HashCache): Promise<Hashed> {
    const s = await stat(path);
    const known = this.cache[path];
    const entry = known && known.size === s.size && known.mtimeMs === s.mtimeMs && typeof known.crc32 === "number" ? known : { size: s.size, mtimeMs: s.mtimeMs, ...(await hashFile(path)) };
    used[path] = entry;
    return entry;
  }

  /**
   * The whole folder as one zip package: every file a song folder may hold (song.ini, charts, audio, art,
   * .txt), at the top level. Its sha256 is worked out by writing it once, and cached under the folder's
   * files' names, sizes and times. Null when it would break the package limits (64 files, 200 MB).
   */
  private async zipPackage(dir: string, names: string[], used: HashCache): Promise<LibraryFile | null> {
    const keep = names.filter((n) => !n.startsWith(".") && extOf(n) in PACKAGE_TYPES && !EXECUTABLE.has(extOf(n)) && extOf(n) !== "sng").sort();
    if (keep.length > 64) return null;
    const inputs: (ZipInput & { mtimeMs: number })[] = [];
    for (const name of keep) {
      const path = join(dir, name);
      const h = await this.hashed(path, used);
      if (h.size > PACKAGE_TYPES[extOf(name)]) return null;
      inputs.push({ name, path, size: h.size, crc32: h.crc32, mtimeMs: h.mtimeMs });
    }
    const size = zipSize(inputs);
    if (size > LIMITS.package) return null;
    const key = `zip:${dir}`;
    const signature = inputs.map((i) => `${i.name}|${i.size}|${i.mtimeMs}`).join("/");
    const known = this.cache[key];
    let sha256 = known && known.size === size && (known as Hashed & { signature?: string }).signature === signature ? known.sha256 : "";
    if (!sha256) {
      const hash = createHash("sha256");
      for await (const chunk of zipChunks(inputs)) hash.update(chunk);
      sha256 = hash.digest("hex");
    }
    const mtimeMs = Math.max(...inputs.map((i) => i.mtimeMs));
    used[key] = { size, mtimeMs, sha256, crc32: 0, signature } as Hashed;
    return { role: "package", format: "zip", path: dir, size, sha256, mtimeMs, zip: inputs };
  }

  private async doScan(): Promise<ScanReport> {
    await this.loadCache();
    const skipped: ScanReport["skipped"] = [];
    const skip = (path: string, reason: string) => {
      skipped.push({ path, reason });
      this.opts.log?.(`skipped ${path}: ${reason}`);
    };
    const used: HashCache = {};
    const songs = new Map<string, LibrarySong>();
    for (const root of this.opts.roots) {
      for (const f of await find(root, skip)) {
        try {
          const song = f.kind === "folder" ? await this.folderSong(root, f.dir, f.names, used) : await this.sngSong(root, f.path, used);
          if (!songs.has(song.id)) songs.set(song.id, song);
        } catch (e) {
          skip(f.kind === "folder" ? f.dir : f.path, (e as Error).message);
        }
      }
    }
    await this.saveCache(used).catch((e) => this.opts.log?.(`couldn't save the hash cache: ${(e as Error).message}`));
    this.songs = songs;
    this.current = new SongIndex([...songs.values()].map((s) => s.doc));
    this.scannedAt = new Date();
    return { songs: [...songs.values()], skipped };
  }

  private build(root: string, folder: string, files: LibraryFile[], meta: SongMeta | null, summary: ChartSummary | null, fallbackTitle: string, chartOrigin?: "authored" | "generated"): LibrarySong {
    const id = songId(root, files.length === 1 && files[0].role === "package" ? files[0].path : folder);
    const license = this.opts.license ?? DEFAULT_LICENSE;
    const protocolFiles: ProtocolFile[] = files.map((f) => ({ role: f.role, format: f.format, url: `/files/${id}/${f.role}`, size: f.size, sha256: f.sha256 }));
    const listed = new Date(Math.max(...files.map((f) => f.mtimeMs)));
    const song: ProtocolSong = {
      id,
      title: meta?.title || fallbackTitle,
      artist: meta?.artist ?? "",
      ...(meta?.album ? { album: meta.album } : {}),
      durationSec: meta?.durationSec ?? 0,
      ...(meta?.charter ? { charter: meta.charter } : {}),
      ...(chartOrigin ? { chartOrigin } : {}),
      parts: partsOf(summary, null),
      license: { id: license.id, name: license.name, url: license.url, credit: [meta?.artist, meta?.title].filter(Boolean).join(" — ") },
      ...(files.some((f) => f.role === "cover") ? { cover: `/files/${id}/cover` } : {}),
      updatedAt: listed.toISOString(),
      files: protocolFiles,
    };
    const hasAudio = files.some((f) => AUDIO_ROLES.includes(f.role)) || files.some((f) => f.role === "package");
    const doc = searchDoc("folder", song, { album: meta?.album, listedAt: listed, licenseId: license.id, hasAudio });
    return { id, root, folder, song, files, doc };
  }

  private async folderSong(root: string, dir: string, names: string[], used: HashCache): Promise<LibrarySong> {
    const servable = names.map((n) => ({ name: n, r: roleOf(n) })).filter((x): x is { name: string; r: NonNullable<ReturnType<typeof roleOf>> } => !!x.r);
    // notes.mid wins over notes.chart, as in the game.
    const charts = servable.filter((x) => x.r.role === "chart").sort((a, b) => (a.r.format === "mid" ? 0 : 1) - (b.r.format === "mid" ? 0 : 1));
    const picked = new Map<string, { name: string; r: NonNullable<ReturnType<typeof roleOf>> }>();
    for (const x of [...charts, ...servable.filter((x) => x.r.role !== "chart")]) if (!picked.has(x.r.role)) picked.set(x.r.role, x);
    const folderFiles: FolderFile[] = names.map((n) => ({ name: n, size: 0, read: (max: number) => readLimited(join(dir, n), max) }));
    const a = await analyzeFolder(folderFiles);
    const files: LibraryFile[] = [];
    for (const { name, r } of picked.values()) {
      const path = join(dir, name);
      const h = await this.hashed(path, used);
      if (h.size > r.limit) {
        if (r.role === "chart") throw new Error(`${name} is larger than 2 MB`);
        this.opts.log?.(`left out ${path}: larger than the game takes for ${r.role}`);
        continue;
      }
      files.push({ role: r.role, format: r.format, path, size: h.size, sha256: h.sha256, mtimeMs: h.mtimeMs });
    }
    const origin = a.meta?.riffover.riffover_origin === "generated" ? "generated" : undefined;
    const title = dir.split(sep).pop() ?? "Song";
    const extraAudio = names.filter(isAudioFile).filter((n) => !roleOf(n));
    if (extraAudio.length) {
      // Stems the protocol has no role for: send the whole folder, with its cover beside it for the listing.
      const pkg = await this.zipPackage(dir, names, used);
      if (pkg) return this.build(root, dir, [pkg, ...files.filter((f) => f.role === "cover")], a.meta, a.summary, title, origin);
      if (!files.some((f) => AUDIO_ROLES.includes(f.role))) throw new Error("its audio can't be sent: it's too big for one package and isn't in stems the game takes one by one");
      this.opts.log?.(`${dir}: too big to send whole, so ${extraAudio.join(", ")} won't go with it`);
    }
    if (files.length > MAX_FILES) files.length = MAX_FILES;
    return this.build(root, dir, files, a.meta, a.summary, title, origin);
  }

  private async sngSong(root: string, path: string, used: HashCache): Promise<LibrarySong> {
    const h = await this.hashed(path, used);
    if (h.size > LIMITS.package) throw new Error("it's larger than 200 MB");
    const bytes = new Uint8Array(await readFile(path));
    const { files: inner, ini } = sngFolder(bytes);
    const withIni: FolderFile[] = [...inner, { name: "song.ini", size: 0, read: async () => new TextEncoder().encode(["[song]", ...[...ini].map(([k, v]) => `${k} = ${v}`)].join("\n")) }];
    const a = await analyzeFolder(withIni.filter((f, i, all) => all.findIndex((g) => g.name.toLowerCase() === f.name.toLowerCase()) === i));
    const meta = a.meta ?? songMeta(ini);
    const file: LibraryFile = { role: "package", format: "sng", path, size: h.size, sha256: h.sha256, mtimeMs: h.mtimeMs };
    return this.build(root, dirname(path), [file], meta, a.summary, (path.split(sep).pop() ?? "Song").replace(/\.sng$/i, ""));
  }

  /** A folder sent whole: built again from its files, if none of them changed since it was listed. */
  private async zipFile(f: LibraryFile, request: Request): Promise<Response> {
    for (const z of f.zip!) {
      const s = await stat(z.path).catch(() => null);
      if (!s || s.size !== z.size || s.mtimeMs !== z.mtimeMs) {
        void this.scan();
        return changed();
      }
    }
    const headers = { "content-type": "application/zip", "content-length": String(f.size), etag: `"${f.sha256}"`, "cache-control": "public, max-age=3600" };
    if (request.method === "HEAD") return new Response(null, { headers });
    const chunks = zipChunks(f.zip!);
    const body = new ReadableStream<Uint8Array>({
      async pull(controller) {
        try {
          const next = await chunks.next();
          if (next.done) controller.close();
          else controller.enqueue(next.value);
        } catch (e) {
          controller.error(e);
        }
      },
      async cancel() {
        await chunks.return(undefined);
      },
    });
    return new Response(body, { headers });
  }

  /** A song's file as a response (with Range support for big audio), or null when the song or role isn't there. */
  async file(id: string, role: string, request: Request): Promise<Response | null> {
    const f = this.songs.get(id)?.files.find((x) => x.role === role);
    if (!f) return null;
    if (f.zip) return this.zipFile(f, request);
    let s;
    try {
      s = await stat(f.path);
    } catch {
      return null;
    }
    if (s.size !== f.size || s.mtimeMs !== f.mtimeMs) {
      // Changed since the scan: its sha256 no longer holds, so the game would refuse it. Rescan soon.
      void this.scan();
      return new Response(JSON.stringify({ message: "That file changed since the songs were last read. Try again in a moment." }), {
        status: 409,
        headers: { "content-type": "application/json; charset=utf-8" },
      });
    }
    const headers: Record<string, string> = {
      "content-type": CONTENT_TYPES[f.format] ?? "application/octet-stream",
      "accept-ranges": "bytes",
      etag: `"${f.sha256}"`,
      "cache-control": "public, max-age=3600",
    };
    const range = request.headers.get("range")?.match(/^bytes=(\d*)-(\d*)$/);
    let start = 0;
    let end = f.size - 1;
    let status = 200;
    if (range && (range[1] || range[2])) {
      start = range[1] ? Number(range[1]) : Math.max(0, f.size - Number(range[2]));
      end = range[1] && range[2] ? Math.min(Number(range[2]), f.size - 1) : f.size - 1;
      if (start > end || start >= f.size) return new Response(null, { status: 416, headers: { "content-range": `bytes */${f.size}` } });
      status = 206;
      headers["content-range"] = `bytes ${start}-${end}/${f.size}`;
    }
    headers["content-length"] = String(end - start + 1);
    if (request.method === "HEAD") return new Response(null, { status, headers });
    const stream = createReadStream(f.path, { start, end });
    return new Response(nodeToWeb(stream), { status, headers });
  }
}

const changed = () =>
  new Response(JSON.stringify({ message: "That song changed since the songs were last read. Try again in a moment." }), {
    status: 409,
    headers: { "content-type": "application/json; charset=utf-8" },
  });

const CONTENT_TYPES: Record<string, string> = {
  zip: "application/zip",
  mid: "audio/midi",
  chart: "text/plain; charset=utf-8",
  ini: "text/plain; charset=utf-8",
  txt: "text/plain; charset=utf-8",
  ogg: "audio/ogg",
  opus: "audio/ogg",
  mp3: "audio/mpeg",
  png: "image/png",
  jpg: "image/jpeg",
  sng: "application/octet-stream",
};

function nodeToWeb(stream: ReturnType<typeof createReadStream>): ReadableStream<Uint8Array> {
  return new ReadableStream({
    start(controller) {
      stream.on("data", (chunk) => controller.enqueue(new Uint8Array(chunk as Buffer)));
      stream.on("end", () => controller.close());
      stream.on("error", (e) => controller.error(e));
    },
    cancel() {
      stream.destroy();
    },
  });
}
