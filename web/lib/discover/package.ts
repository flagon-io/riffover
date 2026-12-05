import * as z from "zod";

/**
 * What a Discover upload is: the same pieces the game downloads for a catalog song
 * (tools/catalog/README.md), plus the attribution that has to travel with them. Shared by the upload form
 * and the server, which checks everything again.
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
 * The files a package can hold, one of each. `names` are the file names the game's catalog uses; an
 * upload may be called anything, and is stored under the canonical name.
 */
export const fileRoles = {
  chart: {
    label: "Chart",
    hint: "notes.mid (Frets on Fire layout) or a Riffover chart .json",
    accept: ".mid,.midi,.json",
    maxSize: 2 * MB,
    required: true,
    audio: false,
  },
  song: { label: "Backing track", hint: "song.ogg, Ogg Vorbis", accept: ".ogg", maxSize: 40 * MB, required: false, audio: true },
  guitar: { label: "Guitar stem", hint: "guitar.ogg, Ogg Vorbis", accept: ".ogg", maxSize: 40 * MB, required: false, audio: true },
  cover: { label: "Cover art", hint: "PNG or JPEG, up to 2 MB", accept: ".png,.jpg,.jpeg", maxSize: 2 * MB, required: false, audio: false },
  license: { label: "License file", hint: "license.txt: the license text or notice. Required with audio.", accept: ".txt", maxSize: 64 * 1024, required: false, audio: false },
  readme: { label: "Readme", hint: "readme.txt: credits or notes the license asks you to keep", accept: ".txt", maxSize: 64 * 1024, required: false, audio: false },
} as const;

export type FileRole = keyof typeof fileRoles;
export const roleNames = Object.keys(fileRoles) as [FileRole, ...FileRole[]];

/** Everything in one package together. */
export const MAX_PACKAGE_SIZE = 90 * MB;

/** The kind of file, from its name; the server confirms it from the bytes. */
export function fileKind(role: FileRole, filename: string): { ext: string; contentType: string } | null {
  const ext = filename.toLowerCase().match(/\.([a-z0-9]+)$/)?.[1] ?? "";
  switch (role) {
    case "chart":
      if (ext === "mid" || ext === "midi") return { ext: "mid", contentType: "audio/midi" };
      if (ext === "json") return { ext: "json", contentType: "application/json" };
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

/** The canonical stored name: chart.mid / chart.json, song.ogg, guitar.ogg, cover.png, license.txt, readme.txt. */
export function storedName(role: FileRole, ext: string) {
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
    files: z.array(fileDeclarationSchema).min(1, "Add a chart file.").max(roleNames.length),
  })
  .superRefine((req, ctx) => {
    const license = licenseById(req.license);
    const seen = new Set<FileRole>();
    let total = 0;
    req.files.forEach((f, i) => {
      const role = fileRoles[f.role];
      if (seen.has(f.role)) ctx.addIssue({ code: "custom", path: ["files", i], message: `Only one ${role.label.toLowerCase()} per package.` });
      seen.add(f.role);
      if (!fileKind(f.role, f.name)) ctx.addIssue({ code: "custom", path: ["files", i], message: `${role.label}: expected ${role.hint}.` });
      if (f.size > role.maxSize) ctx.addIssue({ code: "custom", path: ["files", i], message: `${role.label} is over the ${formatBytes(role.maxSize)} limit.` });
      total += f.size;
    });
    if (!seen.has("chart")) ctx.addIssue({ code: "custom", path: ["files"], message: "Every package needs a chart file." });
    if (total > MAX_PACKAGE_SIZE) ctx.addIssue({ code: "custom", path: ["files"], message: `The package is over the ${formatBytes(MAX_PACKAGE_SIZE)} limit.` });

    const hasAudio = req.files.some((f) => fileRoles[f.role].audio);
    if (hasAudio) {
      if (!license?.audio) ctx.addIssue({ code: "custom", path: ["license"], message: "Audio can only be shared under one of the open licenses. Pick one, or remove the audio files." });
      if (req.audioRightsConfirmed !== true)
        ctx.addIssue({ code: "custom", path: ["audioRightsConfirmed"], message: "Confirm that this audio is your own work or openly licensed, and not from a commercial release." });
      if (!seen.has("license")) ctx.addIssue({ code: "custom", path: ["files"], message: "Packages with audio need a license file (license.txt)." });
    }
  });

export type UploadRequest = z.infer<typeof uploadRequestSchema>;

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
