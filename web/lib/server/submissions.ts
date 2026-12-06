import { randomUUID } from "node:crypto";
import { and, asc, desc, eq, inArray, lt, type SQL } from "drizzle-orm";
import { audioIssues, fileKind, fileRoles, type FileRole, issuesToErrors, licenseById, storedName, uploadRequestSchema } from "@/lib/explore/package";
import { checkFile, sha256Hex } from "@/lib/explore/validate";
import { awardBadge } from "./badges";
import { getDb } from "./db";
import { submission, submissionFile, user } from "./db/schema";
import { env } from "./env";
import type { CurrentUser } from "./session";
import { getStorage } from "./storage";

/** How many packages one person can have waiting (uploading or pending review) at once. */
export const MAX_OPEN_SUBMISSIONS = 5;
/** An upload that was started but never finished is cleaned up after this long. */
const STALE_UPLOAD_MS = 60 * 60 * 1000;

export type Result<T> = { ok: true; value: T } | { ok: false; status: number; message: string; errors?: Record<string, string[]> };

const fail = (status: number, message: string, errors?: Record<string, string[]>): Result<never> => ({ ok: false, status, message, errors });

export type StartedUpload = {
  id: string;
  uploads: { role: FileRole; url: string; method: "PUT"; headers: Record<string, string> }[];
};

/** Step 1: check the attribution and the file list, record the submission, and hand out one upload URL per file. */
export async function startUpload(uploader: CurrentUser, body: unknown): Promise<Result<StartedUpload>> {
  const parsed = uploadRequestSchema.safeParse(body);
  if (!parsed.success) return fail(422, "Some fields need fixing.", issuesToErrors(parsed.error));
  const req = parsed.data;
  const db = await getDb();
  const storage = getStorage();

  await removeStaleUploads(uploader.id);
  const open = await db
    .select({ id: submission.id })
    .from(submission)
    .where(and(eq(submission.userId, uploader.id), inArray(submission.status, ["uploading", "pending"])));
  if (open.length >= MAX_OPEN_SUBMISSIONS)
    return fail(429, `You have ${open.length} packages waiting for review. You can upload more once some of them have been reviewed.`);

  const id = randomUUID();
  const files = req.files.map((f) => {
    const kind = fileKind(f.role, f.name)!;
    return {
      id: randomUUID(),
      submissionId: id,
      role: f.role,
      filename: f.name,
      storageKey: `submissions/${id}/${storedName(f.role, kind.ext)}`,
      contentType: kind.contentType,
      size: f.size,
    };
  });

  await db.insert(submission).values({
    id,
    userId: uploader.id,
    status: "uploading",
    title: req.title,
    artist: req.artist,
    chartAuthor: req.chartAuthor,
    licenseId: req.license,
    credit: req.credit,
    sourceUrl: req.sourceUrl ? req.sourceUrl : null,
    rightsConfirmed: true,
    audioRightsConfirmed: req.audioRightsConfirmed === true,
    licenseConfirmed: true,
    infringementAcknowledged: true,
    chartOrigin: req.chartOrigin,
  });
  await db.insert(submissionFile).values(files);

  const uploads = await Promise.all(
    files.map(async (f) => {
      const signed = await storage.presignPut(f.storageKey, { size: f.size, contentType: f.contentType });
      return { role: f.role as FileRole, url: signed.url, method: "PUT" as const, headers: signed.headers };
    }),
  );
  return { ok: true, value: { id, uploads } };
}

export type FinalizedUpload = { id: string; status: "pending"; files: { role: FileRole; size: number; sha256: string; summary: string }[] };

/** A stored file's extension, which is its protocol format (mid, chart, ini, sng, zip, ogg, png, jpg, txt). */
export const formatOfKey = (key: string) => {
  const name = key.slice(key.lastIndexOf("/") + 1);
  const dot = name.lastIndexOf(".");
  return dot > 0 ? name.slice(dot + 1).toLowerCase() : "";
};

/**
 * Step 2, once the browser has put every file: read each file back from storage, check its size, type and
 * contents, and record its sha256. Any failure deletes the whole upload, so nothing half-checked lingers.
 */
export async function finalizeUpload(uploader: CurrentUser, id: string): Promise<Result<FinalizedUpload>> {
  const db = await getDb();
  const storage = getStorage();
  const [sub] = await db.select().from(submission).where(eq(submission.id, id)).limit(1);
  if (!sub || sub.userId !== uploader.id) return fail(404, "That upload doesn't exist.");
  if (sub.status !== "uploading") return fail(409, "That upload has already been submitted.");
  const files = await db.select().from(submissionFile).where(eq(submissionFile.submissionId, id));

  const errors: Record<string, string[]> = {};
  const checked: FinalizedUpload["files"] = [];
  let durationSec: number | null = null;
  let iniLength: number | null = null;
  let packageAudio = false;
  let packageLicense = false;
  for (const f of files) {
    const role = f.role as FileRole;
    const label = fileRoles[role].label;
    const head = await storage.head(f.storageKey);
    if (!head) {
      errors[`files.${role}`] = [`${label} never finished uploading.`];
      continue;
    }
    if (head.size !== f.size) {
      errors[`files.${role}`] = [`${label} arrived at a different size than announced.`];
      continue;
    }
    const bytes = await storage.get(f.storageKey);
    if (!bytes || bytes.length !== f.size) {
      errors[`files.${role}`] = [`${label} couldn't be read back.`];
      continue;
    }
    const result = await checkFile(role, formatOfKey(f.storageKey), bytes);
    if (!result.ok) {
      errors[`files.${role}`] = [result.error];
      continue;
    }
    if (role === "song" || (role === "guitar" && durationSec === null)) durationSec = result.durationSec ?? durationSec;
    if (role === "package") {
      packageAudio = !!result.hasAudio;
      packageLicense = !!result.hasLicenseFile;
      durationSec = result.durationSec ?? durationSec;
    }
    if (role === "ini") iniLength = result.durationSec ?? null;
    checked.push({ role, size: bytes.length, sha256: sha256Hex(bytes), summary: result.summary });
  }

  // A package with audio in it is an upload with audio: the same rules as loose stems, now that the server has seen inside.
  if (packageAudio && !Object.keys(errors).length) {
    for (const issue of audioIssues(sub.licenseId, sub.audioRightsConfirmed, packageLicense || files.some((f) => f.role === "license"))) {
      (errors[issue.path.join(".")] ??= []).push(issue.message);
    }
  }

  if (Object.keys(errors).length > 0) {
    await deleteSubmission(id, files.map((f) => f.storageKey));
    return fail(422, "Some files didn't pass the checks. Fix them and upload the package again.", errors);
  }

  for (const c of checked) {
    await db
      .update(submissionFile)
      .set({ sha256: c.sha256 })
      .where(and(eq(submissionFile.submissionId, id), eq(submissionFile.role, c.role)));
  }
  const now = new Date();
  // Chart only: the length song.ini gives, if any.
  durationSec ??= iniLength;
  await db.update(submission).set({ status: "pending", durationSec, submittedAt: now, updatedAt: now }).where(eq(submission.id, id));
  return { ok: true, value: { id, status: "pending", files: checked } };
}

async function deleteSubmission(id: string, keys: string[]) {
  const db = await getDb();
  const storage = getStorage();
  await Promise.all(keys.map((k) => storage.delete(k).catch(() => undefined)));
  await db.delete(submission).where(eq(submission.id, id));
}

/** Uploads someone started more than an hour ago and never finished. */
async function removeStaleUploads(userId: string) {
  const db = await getDb();
  const stale = await db
    .select({ id: submission.id })
    .from(submission)
    .where(and(eq(submission.userId, userId), eq(submission.status, "uploading"), lt(submission.createdAt, new Date(Date.now() - STALE_UPLOAD_MS))));
  for (const s of stale) {
    const files = await db.select({ key: submissionFile.storageKey }).from(submissionFile).where(eq(submissionFile.submissionId, s.id));
    await deleteSubmission(
      s.id,
      files.map((f) => f.key),
    );
  }
}

/* ---------- Reading ---------- */

export type Listing = {
  id: string;
  status: "uploading" | "pending" | "approved" | "rejected";
  title: string;
  artist: string;
  chartAuthor: string;
  license: { id: string; name: string; url: string | null };
  credit: string;
  sourceUrl: string | null;
  durationSec: number | null;
  uploader: string;
  submittedAt: Date | null;
  reviewedAt: Date | null;
  rejectReason: string | null;
  audioRightsConfirmed: boolean;
  /** "generated": the chart came from Riffover's LEARN; "authored": made by hand. */
  chartOrigin: "authored" | "generated";
  /** Published from the game's STUDIO: the song's track key, the publisher's version number and how it was made ("take", "edit", "hand-made"). Null for website uploads. */
  trackKey: string | null;
  chartVersion: number | null;
  chartHow: string | null;
  /** 1, then one more each time the publisher updated the chart. */
  revision: number;
  updatedAt: Date;
  /** format: the stored file's extension, which is the source protocol's format (mid, chart, ini, sng, zip, ogg…). */
  files: { role: FileRole; filename: string; size: number; sha256: string | null; contentType: string; format: string }[];
};

async function loadListings(where: SQL | undefined, order: "newest" | "oldest", limit = 200): Promise<Listing[]> {
  const db = await getDb();
  const rows = await db
    .select({ s: submission, uploader: user.displayUsername, uploaderName: user.username })
    .from(submission)
    .innerJoin(user, eq(user.id, submission.userId))
    .where(where)
    .orderBy(order === "newest" ? desc(submission.submittedAt) : asc(submission.submittedAt))
    .limit(limit);
  if (rows.length === 0) return [];
  const files = await db
    .select()
    .from(submissionFile)
    .where(
      inArray(
        submissionFile.submissionId,
        rows.map((r) => r.s.id),
      ),
    );
  const order_ = Object.keys(fileRoles);
  return rows.map(({ s, uploader, uploaderName }) => {
    const license = licenseById(s.licenseId);
    return {
      id: s.id,
      status: s.status,
      title: s.title,
      artist: s.artist,
      chartAuthor: s.chartAuthor,
      license: { id: s.licenseId, name: license?.name ?? s.licenseId, url: license?.url ?? null },
      credit: s.credit,
      sourceUrl: s.sourceUrl,
      durationSec: s.durationSec,
      uploader: uploader ?? uploaderName ?? "unknown",
      submittedAt: s.submittedAt,
      reviewedAt: s.reviewedAt,
      rejectReason: s.rejectReason,
      audioRightsConfirmed: s.audioRightsConfirmed,
      chartOrigin: s.chartOrigin,
      trackKey: s.trackKey,
      chartVersion: s.chartVersion,
      chartHow: s.chartHow,
      revision: s.revision,
      updatedAt: s.updatedAt,
      files: files
        .filter((f) => f.submissionId === s.id)
        .sort((a, b) => order_.indexOf(a.role) - order_.indexOf(b.role))
        .map((f) => ({ role: f.role as FileRole, filename: f.filename, size: f.size, sha256: f.sha256, contentType: f.contentType, format: formatOfKey(f.storageKey) })),
    };
  });
}

export const listApproved = () => loadListings(eq(submission.status, "approved"), "newest");
export const listPending = () => loadListings(eq(submission.status, "pending"), "oldest");

export async function listForUser(userId: string) {
  const all = await loadListings(eq(submission.userId, userId), "newest");
  return all.filter((l) => l.status !== "uploading");
}

export async function getListing(id: string): Promise<Listing | null> {
  const [l] = await loadListings(eq(submission.id, id), "newest", 1);
  return l ?? null;
}

/** Who may see a submission and its files: everyone once approved; before that, its uploader and admins. */
export function canView(listing: Listing, ownerId: string | null, viewer: CurrentUser | null, isAdmin: boolean) {
  if (listing.status === "approved") return true;
  if (!viewer) return false;
  return isAdmin || viewer.id === ownerId;
}

export async function ownerOf(id: string) {
  const db = await getDb();
  const [row] = await db.select({ userId: submission.userId }).from(submission).where(eq(submission.id, id)).limit(1);
  return row?.userId ?? null;
}

/** A short-lived download URL for one file, or the public URL once PUBLIC_CONTENT_BASE_URL serves approved files. */
export async function downloadUrl(id: string, role: FileRole, approved: boolean) {
  const db = await getDb();
  const [f] = await db
    .select()
    .from(submissionFile)
    .where(and(eq(submissionFile.submissionId, id), eq(submissionFile.role, role)))
    .limit(1);
  if (!f) return null;
  const publicBase = env.publicContentBaseUrl();
  if (approved && publicBase) return `${publicBase}/${f.storageKey}`;
  // Downloads keep their community names: notes.mid, song.ini, song.sng…
  return getStorage().presignGet(f.storageKey, f.storageKey.slice(f.storageKey.lastIndexOf("/") + 1));
}

/* ---------- Review ---------- */

export async function review(admin: CurrentUser, id: string, action: "approve" | "reject", reason?: string): Promise<Result<{ id: string; status: "approved" | "rejected" }>> {
  const db = await getDb();
  const [sub] = await db.select().from(submission).where(eq(submission.id, id)).limit(1);
  if (!sub) return fail(404, "That submission doesn't exist.");
  if (sub.status === "uploading") return fail(409, "That upload hasn't been submitted yet.");
  const trimmed = reason?.trim() ?? "";
  if (action === "reject" && !trimmed) return fail(422, "Give a reason, so the uploader knows what to fix.", { reason: ["Give a reason for rejecting."] });
  if (trimmed.length > 1000) return fail(422, "The reason is at most 1000 characters.", { reason: ["At most 1000 characters."] });
  const status = action === "approve" ? "approved" : "rejected";
  const now = new Date();
  await db
    .update(submission)
    .set({ status, rejectReason: action === "reject" ? trimmed : null, reviewedBy: admin.id, reviewedAt: now, updatedAt: now })
    .where(eq(submission.id, id));
  // A first approved listing makes its uploader a PUBLISHER (it stays if a listing is later taken down).
  if (status === "approved") await awardBadge(sub.userId, "publisher", "explore", id, now);
  return { ok: true, value: { id, status } };
}

/**
 * The bytes of an approved upload's chart and song.ini, or of its package, for its listing's summary
 * (parts, difficulties, what's inside). Null for anything not approved.
 */
export async function approvedSongFiles(id: string): Promise<{ role: "chart" | "ini" | "package"; format: string; bytes: Uint8Array }[] | null> {
  const db = await getDb();
  const rows = await db
    .select({ key: submissionFile.storageKey, role: submissionFile.role, status: submission.status })
    .from(submissionFile)
    .innerJoin(submission, eq(submission.id, submissionFile.submissionId))
    .where(and(eq(submissionFile.submissionId, id), inArray(submissionFile.role, ["chart", "ini", "package"])));
  if (!rows.length || rows[0].status !== "approved") return null;
  const out: { role: "chart" | "ini" | "package"; format: string; bytes: Uint8Array }[] = [];
  for (const r of rows) {
    const bytes = await getStorage().get(r.key);
    if (bytes) out.push({ role: r.role as "chart" | "ini" | "package", format: formatOfKey(r.key), bytes });
  }
  return out;
}
