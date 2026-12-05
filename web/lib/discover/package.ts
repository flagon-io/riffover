import * as z from "zod";

/**
 * What a Discover upload is: a song in the rhythm-game community's formats (a song folder's files, a .sng
 * or a zipped song folder; docs/discover-uploads.md), plus the attribution that has to travel with it.
 * Shared by the upload form and the server, which reads every file again.
 */

/** Licenses an upload may use. Every one with audio allows redistribution; "chart-only" carries no audio at all. */
export const licenses = [
  { id: "cc0-1.0", name: "CC0 1.0", url: "https://creativecommons.org/publicdomain/zero/1.0/", audio: true },
  { id: "cc-by-4.0", name: "CC BY 4.0", url: "https://creativecommons.org/licenses/by/4.0/", audio: true },
  { id: "cc-by-3.0", name: "CC BY 3.0", url: "https://creativecommons.org/licenses/by/3.0/", audio: true },
  { id: "cc-by-sa-4.0", name: "CC BY-SA 4.0", url: "https://creativecommons.org/licenses/by-sa/4.0/", audio: true },
  { id: "cc-by-sa-3.0", name: "CC BY-SA 3.0", url: "https://creativecommons.org/licenses/by-sa/3.0/", audio: true },
  { id: "mit", name: "MIT", url: "https://opensource.org/license/mit", audio: true },
  { id: "chart-only", name: "Chart only, no audio", url: null, audio: false },
] as const;

export type LicenseId = (typeof licenses)[number]["id"];
export const licenseIds = licenses.map((l) => l.id) as [LicenseId, ...LicenseId[]];
export const licenseById = (id: string) => licenses.find((l) => l.id === id);

const MB = 1024 * 1024;

/**
 * The files an upload can hold, one of each, in the rhythm-game community's own formats: a song folder's
 * loose files (notes.mid or notes.chart, song.ini, Ogg stems, cover art), or the whole song in one file
 * (a .sng, or a .zip of the song folder). An upload may be called anything; it's stored under the
 * community name (notes.mid, song.ini, song.ogg…). `audio`: true for audio, "maybe" for a package, which
 * counts as audio when it holds any.
 */
export const fileRoles = {
  chart: {
    label: "Chart",
    hint: "notes.mid or notes.chart, the community chart formats",
    accept: ".mid,.midi,.chart",
    maxSize: 2 * MB,
    audio: false,
  },
  ini: {
    label: "song.ini",
    hint: "song.ini: fills in the title, artist and charter, and goes to the game with the chart (delay and the other settings)",
    accept: ".ini",
    maxSize: 256 * 1024,
    audio: false,
  },
  package: {
    label: "Song package",
    hint: "a .sng, or a .zip of a song folder (song.ini, notes.mid or notes.chart, audio stems, album art)",
    accept: ".sng,.zip",
    maxSize: 90 * MB,
    audio: "maybe",
  },
  song: { label: "Backing track", hint: "song.ogg, Ogg Vorbis", accept: ".ogg", maxSize: 40 * MB, audio: true },
  guitar: { label: "Guitar stem", hint: "guitar.ogg, Ogg Vorbis", accept: ".ogg", maxSize: 40 * MB, audio: true },
  cover: { label: "Cover art", hint: "PNG or JPEG, up to 2 MB", accept: ".png,.jpg,.jpeg", maxSize: 2 * MB, audio: false },
  license: { label: "License file", hint: "license.txt: the license text or notice. Required with audio.", accept: ".txt", maxSize: 64 * 1024, audio: false },
  readme: { label: "Readme", hint: "readme.txt: credits or notes the license asks you to keep", accept: ".txt", maxSize: 64 * 1024, audio: false },
} as const;

export type FileRole = keyof typeof fileRoles;
export const roleNames = Object.keys(fileRoles) as [FileRole, ...FileRole[]];

/** What a package already holds: an upload has these as loose files or a package, never both. */
export const FOLDER_ROLES: FileRole[] = ["chart", "ini", "song", "guitar"];

/** Everything in one upload together. */
export const MAX_PACKAGE_SIZE = 90 * MB;

/** The kind of file, from its name; the server confirms it from the bytes. `ext` is the stored extension, which is also the protocol's format. */
export function fileKind(role: FileRole, filename: string): { ext: string; contentType: string } | null {
  const ext = filename.toLowerCase().match(/\.([a-z0-9]+)$/)?.[1] ?? "";
  switch (role) {
    case "chart":
      if (ext === "mid" || ext === "midi") return { ext: "mid", contentType: "audio/midi" };
      if (ext === "chart") return { ext: "chart", contentType: "text/plain; charset=utf-8" };
      return null;
    case "ini":
      return ext === "ini" ? { ext: "ini", contentType: "text/plain; charset=utf-8" } : null;
    case "package":
      if (ext === "sng") return { ext: "sng", contentType: "application/octet-stream" };
      if (ext === "zip") return { ext: "zip", contentType: "application/zip" };
      return null;
    case "song":
    case "guitar":
      return ext === "ogg" ? { ext: "ogg", contentType: "audio/ogg" } : null;
    case "cover":
      if (ext === "png") return { ext: "png", contentType: "image/png" };
      if (ext === "jpg" || ext === "jpeg") return { ext: "jpg", contentType: "image/jpeg" };
      return null;
    case "license":
    case "readme":
      return ext === "txt" ? { ext: "txt", contentType: "text/plain; charset=utf-8" } : null;
  }
}

/** The stored name, as a community song folder names it: notes.mid / notes.chart, song.ini, song.sng / song.zip, song.ogg, guitar.ogg, cover.png, license.txt, readme.txt. */
export function storedName(role: FileRole, ext: string) {
  if (role === "chart") return `notes.${ext}`;
  if (role === "ini") return "song.ini";
  if (role === "package") return `song.${ext}`;
  return `${role}.${ext}`;
}

const text = (max: number, label: string) =>
  z
    .string({ error: `${label} is required.` })
    .trim()
    .min(1, `${label} is required.`)
    .max(max, `${label} is at most ${max} characters.`)
    .refine((s) => !/[\u0000-\u001f\u007f]/.test(s), `${label} can't contain control characters.`);

/** The "Source link": where the music comes from. Any http(s) URL. */
export const sourceUrlSchema = z
  .string()
  .trim()
  .max(500, "The source link is at most 500 characters.")
  .refine((s) => {
    try {
      const u = new URL(s);
      return (u.protocol === "https:" || u.protocol === "http:") && !!u.hostname && u.hostname.includes(".") && !u.username && !u.password;
    } catch {
      return false;
    }
  }, "Enter a full web address, starting with https://.");

export const fileDeclarationSchema = z.object({
  role: z.enum(roleNames),
  name: z.string().trim().min(1).max(200),
  size: z.number().int().positive(),
});

export const uploadRequestSchema = z
  .object({
    title: text(120, "Title"),
    artist: text(120, "Artist"),
    chartAuthor: text(60, "Chart author"),
    license: z.enum(licenseIds, { error: "Pick a license from the list." }),
    credit: text(500, "Credit line"),
    sourceUrl: z.union([z.literal(""), sourceUrlSchema]).optional(),
    /** How the chart was made: by hand, or generated by Riffover's LEARN (listed as "Generated by Riffover"). */
    chartOrigin: z.enum(["authored", "generated"], { error: "Say whether you made the chart by hand or Riffover generated it." }),
    rightsConfirmed: z.literal(true, { error: "Confirm that you own what you're uploading or that it's licensed for redistribution." }),
    licenseConfirmed: z.literal(true, { error: "Confirm that the license you picked is accurate." }),
    infringementAcknowledged: z.literal(true, { error: "Confirm that you understand infringing uploads are removed." }),
    audioRightsConfirmed: z.boolean().optional(),
    /** The upload form read the package and found audio in it. The server reads it again and holds the upload to the audio rules either way. */
    packageHasAudio: z.boolean().optional(),
    files: z.array(fileDeclarationSchema).min(1, "Add a chart or a song package.").max(roleNames.length),
  })
  .superRefine((req, ctx) => {
    const seen = new Set<FileRole>();
    let total = 0;
    req.files.forEach((f, i) => {
      const role = fileRoles[f.role];
      if (seen.has(f.role)) ctx.addIssue({ code: "custom", path: ["files", i], message: `Only one ${role.label} per upload.` });
      seen.add(f.role);
      if (!fileKind(f.role, f.name)) ctx.addIssue({ code: "custom", path: ["files", i], message: `${role.label}: expected ${role.hint}.` });
      if (f.size > role.maxSize) ctx.addIssue({ code: "custom", path: ["files", i], message: `${role.label} is over the ${formatBytes(role.maxSize)} limit.` });
      total += f.size;
    });
    if (!seen.has("chart") && !seen.has("package"))
      ctx.addIssue({ code: "custom", path: ["files"], message: "Add a chart (notes.mid or notes.chart) or a song package (.sng or .zip)." });
    if (seen.has("package")) {
      const loose = FOLDER_ROLES.filter((r) => seen.has(r));
      if (loose.length)
        ctx.addIssue({
          code: "custom",
          path: ["files"],
          message: `A song package already holds the chart, song.ini and audio: upload it on its own, or the loose files without it (remove the ${loose.map((r) => fileRoles[r].label.toLowerCase()).join(", ")}).`,
        });
    }
    if (total > MAX_PACKAGE_SIZE) ctx.addIssue({ code: "custom", path: ["files"], message: `The upload is over the ${formatBytes(MAX_PACKAGE_SIZE)} limit.` });

    const looseAudio = req.files.some((f) => fileRoles[f.role].audio === true);
    const packageAudio = seen.has("package") && req.packageHasAudio === true;
    // A package's license file can be inside it: the server checks that once it has read the package.
    if (looseAudio || packageAudio)
      for (const issue of audioIssues(req.license, req.audioRightsConfirmed === true, seen.has("license") || !looseAudio)) ctx.addIssue({ code: "custom", ...issue });
  });

export type UploadRequest = z.infer<typeof uploadRequestSchema>;

/**
 * The rules for any upload with audio, loose stems or inside a package: an open license, the extra audio
 * confirmation, and a license file. Checked when the upload starts, and again once the server has read the files.
 */
export function audioIssues(licenseId: string, audioRightsConfirmed: boolean, hasLicenseFile: boolean): { path: string[]; message: string }[] {
  const out: { path: string[]; message: string }[] = [];
  if (!licenseById(licenseId)?.audio)
    out.push({ path: ["license"], message: "Audio can only be shared under one of the open licenses. Pick one, or remove the audio (for a package with audio in it: share the chart on its own)." });
  if (!audioRightsConfirmed) out.push({ path: ["audioRightsConfirmed"], message: "Confirm that this audio is your own work or openly licensed, and not from a commercial release." });
  if (!hasLicenseFile) out.push({ path: ["files"], message: "Uploads with audio need a license file (license.txt, uploaded alongside or inside the package)." });
  return out;
}

export function formatBytes(n: number) {
  if (n >= MB) return `${Math.round((n / MB) * 10) / 10} MB`;
  if (n >= 1024) return `${Math.round(n / 1024)} KB`;
  return `${n} bytes`;
}

/** Zod issues as { "dot.path": [messages] }, the API's 422 shape. */
export function issuesToErrors(error: z.ZodError): Record<string, string[]> {
  const out: Record<string, string[]> = {};
  for (const issue of error.issues) {
    const key = issue.path.join(".") || "_";
    (out[key] ??= []).push(issue.message);
  }
  return out;
}
