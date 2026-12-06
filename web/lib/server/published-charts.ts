import { randomUUID } from "node:crypto";
import { and, desc, eq, inArray, isNotNull } from "drizzle-orm";
import { parseSongIni } from "@/lib/explore/formats/ini";
import { MAX_OPEN_SUBMISSIONS } from "./submissions";
import { checkChart, checkSongIni, sha256Hex } from "@/lib/explore/validate";
import { getDb } from "./db";
import { submission, submissionFile } from "./db/schema";
import { getStorage } from "./storage";

/*
 * PUBLISH from the game's STUDIO (docs/api.md#publishing-charts): a player, signed in, puts one version of their
 * chart for a song on Explore. It's an Explore upload like any other (a `submission` with its files, reviewed
 * before anyone else sees it), with three differences:
 * - chart only: notes.mid or notes.chart and the song.ini. No audio, ever; the listing is "chart-only".
 * - one listing per player and song (by the game's track key). Publishing again *updates* that listing: its files
 *   are replaced and its revision goes up, so players who got it can be told a newer version is out.
 * - an update of an approved listing stays on Explore (the first publish is what's reviewed); a rejected one goes
 *   back to review with the new chart.
 * AUTO CHART versions are refused: Explore lists charts people made (a recorded take, an edit, a hand-made chart).
 * Anyone can auto chart a song in their own game, and the charter isn't good enough yet to showcase.
 */

/** How a version was made, as the game's VERSIONS say it. */
export const HOWS = ["take", "edit", "hand-made", "auto"] as const;
export type How = (typeof HOWS)[number];

/** What can be published: everything a person made. */
export const PUBLISHABLE: readonly How[] = ["take", "edit", "hand-made"];

export const howLabel: Record<string, string> = {
    take: "Recorded take",
    edit: "Edited in Riffover",
    "hand-made": "Hand-made",
    auto: "Auto chart",
};

export const MAX_CHART_BYTES = 2 * 1024 * 1024;
export const MAX_INI_BYTES = 256 * 1024;
/** Base64 of the largest chart plus the song.ini and the rest of the request. */
export const MAX_BODY_BYTES = 4 * 1024 * 1024;

export const AUTO_REFUSED = "AUTO CHART versions stay private: Explore lists charts people made. RECORD OVER IT or EDIT IT, then publish that version.";

export type PublishInput = {
    trackKey: string;
    title: string;
    artist: string;
    durationSec: number;
    version: number;
    versionSha256: string;
    how: How;
    chart: { format: "mid" | "chart"; bytes: Uint8Array };
    ini: Uint8Array | null;
};

type Parsed =
    | { ok: true; value: PublishInput }
    | {
          ok: false;
          status: 422;
          message: string;
          errors: Record<string, string[]>;
      };

const controls = /[\u0000-\u001f\u007f]/;
const BASE64 = /^[A-Za-z0-9+/]*={0,2}$/;

function decode(v: unknown, max: number): Uint8Array | "bad" | "big" {
    if (typeof v !== "string" || v.length % 4 !== 0 || !BASE64.test(v)) return "bad";
    if ((v.length / 4) * 3 > max + 2) return "big";
    const bytes = new Uint8Array(Buffer.from(v, "base64"));
    return bytes.length > max ? "big" : bytes;
}

/** Checks a publish request's JSON (snake_case, docs/api.md). Field errors are keyed by name ("chart.data"). */
export function parsePublish(body: unknown): Parsed {
    const errors: Record<string, string[]> = {};
    const fail = (path: string, message: string) => (errors[path] ??= []).push(message);
    if (!body || typeof body !== "object" || Array.isArray(body))
        return {
            ok: false,
            status: 422,
            message: "The given data was invalid.",
            errors: { body: ["must be an object"] },
        };
    const b = body as Record<string, unknown>;

    const str = (k: string, max: number) => {
        const v = typeof b[k] === "string" ? (b[k] as string).trim() : "";
        if (!v) fail(k, "is required");
        else if (v.length > max) fail(k, `is at most ${max} characters`);
        else if (controls.test(v)) fail(k, "can't contain control characters");
        return v;
    };
    const trackKey = str("track_key", 300);
    if (trackKey && trackKey.split("|").length !== 3) fail("track_key", "must be the game's track key (artist|title|seconds)");
    const title = str("title", 120);
    const artist = str("artist", 120);
    const durationSec = typeof b.duration_sec === "number" && Number.isFinite(b.duration_sec) ? b.duration_sec : NaN;
    if (!(durationSec >= 0 && durationSec <= 3600)) fail("duration_sec", "must be a number of seconds from 0 to 3600");
    const version = b.version;
    if (typeof version !== "number" || !Number.isInteger(version) || version < 1 || version > 1_000_000) fail("version", "must be a whole number, 1 or more");
    const versionSha256 = typeof b.version_sha256 === "string" ? b.version_sha256.toLowerCase() : "";
    if (!/^[0-9a-f]{64}$/.test(versionSha256)) fail("version_sha256", "must be 64 hex characters");
    const how = b.how as How;
    if (!HOWS.includes(how)) fail("how", `must be one of ${HOWS.join(", ")}`);
    else if (!PUBLISHABLE.includes(how)) fail("how", AUTO_REFUSED);
    if (b.rights_confirmed !== true) fail("rights_confirmed", "Confirm that this chart is your own work (a chart on its own, no audio).");

    let chart: PublishInput["chart"] | null = null;
    const c = b.chart as Record<string, unknown> | undefined;
    if (!c || typeof c !== "object") fail("chart", "is required: { format, data }");
    else {
        const format = c.format;
        if (format !== "mid" && format !== "chart") fail("chart.format", "must be mid or chart");
        const bytes = decode(c.data, MAX_CHART_BYTES);
        if (bytes === "bad") fail("chart.data", "must be the chart file in base64");
        else if (bytes === "big") fail("chart.data", "The chart is over the 2 MB limit.");
        else if (bytes.length === 0) fail("chart.data", "is empty");
        else if (format === "mid" || format === "chart") chart = { format, bytes };
    }

    let ini: Uint8Array | null = null;
    if (b.ini !== undefined && b.ini !== null) {
        const i = b.ini as Record<string, unknown>;
        const bytes = typeof i === "object" ? decode(i.data, MAX_INI_BYTES) : "bad";
        if (bytes === "bad") fail("ini.data", "must be the song.ini in base64");
        else if (bytes === "big") fail("ini.data", "song.ini is over the 256 KB limit.");
        else ini = bytes;
    }

    // Audio never comes this way: there's no field for it, and anything else in the body is refused rather than ignored.
    for (const k of ["audio", "song", "guitar", "files", "package"])
        if (b[k] !== undefined) fail(k, "Publishing from the game is the chart only: audio is never uploaded.");

    if (Object.keys(errors).length || !chart)
        return {
            ok: false,
            status: 422,
            message: errors.how?.includes(AUTO_REFUSED) ? AUTO_REFUSED : "The given data was invalid.",
            errors,
        };
    return {
        ok: true,
        value: {
            trackKey,
            title,
            artist,
            durationSec,
            version: version as number,
            versionSha256,
            how,
            chart,
            ini,
        },
    };
}

export type PublishedChart = {
    id: string;
    trackKey: string;
    title: string;
    artist: string;
    status: "pending" | "approved" | "rejected";
    rejectReason: string | null;
    version: number;
    versionSha256: string;
    how: string;
    revision: number;
    publishedAt: Date | null;
    updatedAt: Date;
};

export type PublishResult =
    | {
          ok: true;
          created: boolean;
          changed: boolean;
          previousVersion: number | null;
          chart: PublishedChart;
      }
    | {
          ok: false;
          status: number;
          message: string;
          errors?: Record<string, string[]>;
      };

type Row = typeof submission.$inferSelect;

const view = (r: Row): PublishedChart => ({
    id: r.id,
    trackKey: r.trackKey ?? "",
    title: r.title,
    artist: r.artist,
    status: r.status === "uploading" ? "pending" : r.status,
    rejectReason: r.rejectReason,
    version: r.chartVersion ?? 0,
    versionSha256: r.chartSha256 ?? "",
    how: r.chartHow ?? "",
    revision: r.revision,
    publishedAt: r.submittedAt,
    updatedAt: r.updatedAt,
});

/** The chart's files as the listing stores them: notes.mid or notes.chart, and song.ini, under a folder per revision. */
const keyOf = (id: string, revision: number, name: string) => `submissions/${id}/r${revision}/${name}`;

/**
 * The song.ini as published: the game's own, with the keys that say which music app it was charted along to and
 * which listing it came from left out (they mean nothing to anyone else), and checked like an upload's.
 */
export function publishedIni(bytes: Uint8Array | null, input: Pick<PublishInput, "title" | "artist" | "durationSec">, charter: string): Uint8Array {
    const keep: string[] = [];
    if (bytes) {
        for (const raw of new TextDecoder().decode(bytes).replace(/^﻿/, "").split(/\r?\n/)) {
            const key = raw.split("=")[0]?.trim().toLowerCase() ?? "";
            if (["riffover_source_app", "riffover_listing", "name", "artist", "charter", "frets"].includes(key)) continue;
            if (/^\s*\[/.test(raw) || !raw.trim()) continue;
            keep.push(raw.trim());
        }
    }
    const one = (s: string) => s.replace(/[\r\n=]/g, " ").trim();
    const lines = ["[song]", `name = ${one(input.title)}`, `artist = ${one(input.artist)}`, `charter = ${one(charter)}`];
    if (input.durationSec > 0 && !keep.some((l) => /^song_length\s*=/i.test(l))) lines.push(`song_length = ${Math.round(input.durationSec * 1000)}`);
    return new TextEncoder().encode([...lines, ...keep].join("\n") + "\n");
}

/** Publish a version of the player's chart for a song, or update the listing they already have for it. */
export async function publishChart(caller: { userId: string; username: string; displayUsername: string }, input: PublishInput): Promise<PublishResult> {
    const chartCheck = checkChart(input.chart.bytes, input.chart.format);
    if (!chartCheck.ok)
        return {
            ok: false,
            status: 422,
            message: chartCheck.error,
            errors: { "chart.data": [chartCheck.error] },
        };
    if (input.ini) {
        const iniCheck = checkSongIni(input.ini);
        if (!iniCheck.ok)
            return {
                ok: false,
                status: 422,
                message: iniCheck.error,
                errors: { "ini.data": [iniCheck.error] },
            };
        // The game writes how the chart was made into song.ini: a chart Riffover's charter made is refused whatever `how` says.
        const origin = parseSongIni(input.ini).get("riffover_origin")?.trim().toLowerCase();
        if (origin === "generated")
            return {
                ok: false,
                status: 422,
                message: AUTO_REFUSED,
                errors: { how: [AUTO_REFUSED] },
            };
    }

    const db = await getDb();
    const storage = getStorage();
    const author = caller.displayUsername || caller.username;
    const ini = publishedIni(input.ini, input, author);
    const chartName = input.chart.format === "mid" ? "notes.mid" : "notes.chart";
    const [existing] = await db
        .select()
        .from(submission)
        .where(and(eq(submission.userId, caller.userId), eq(submission.trackKey, input.trackKey)))
        .limit(1);

    const now = new Date();
    if (existing && existing.chartSha256 === input.versionSha256 && existing.status !== "rejected") {
        // Already what's published (e.g. PUBLISH pressed twice): nothing to store.
        return {
            ok: true,
            created: false,
            changed: false,
            previousVersion: existing.chartVersion,
            chart: view(existing),
        };
    }

    if (!existing) {
        const open = await db
            .select({ id: submission.id })
            .from(submission)
            .where(and(eq(submission.userId, caller.userId), inArray(submission.status, ["uploading", "pending"])));
        if (open.length >= MAX_OPEN_SUBMISSIONS)
            return {
                ok: false,
                status: 429,
                message: `You have ${open.length} uploads waiting for review. You can publish more once some of them have been reviewed.`,
            };
    }

    const id = existing?.id ?? randomUUID();
    const revision = existing ? existing.revision + 1 : 1;
    const files = [
        {
            role: "chart",
            filename: chartName,
            bytes: input.chart.bytes,
            contentType: input.chart.format === "mid" ? "audio/midi" : "text/plain; charset=utf-8",
        },
        {
            role: "ini",
            filename: "song.ini",
            bytes: ini,
            contentType: "text/plain; charset=utf-8",
        },
    ].map((f) => ({
        ...f,
        storageKey: keyOf(id, revision, f.filename),
        sha256: sha256Hex(f.bytes),
    }));
    for (const f of files) await storage.put(f.storageKey, f.bytes, f.contentType);

    const fields = {
        title: input.title,
        artist: input.artist,
        chartAuthor: author,
        credit: `“${input.title}” by ${input.artist}. Chart by ${author}, made in Riffover's STUDIO.`,
        durationSec: input.durationSec > 0 ? input.durationSec : null,
        chartVersion: input.version,
        chartSha256: input.versionSha256,
        chartHow: input.how,
        revision,
        updatedAt: now,
    };
    const fileRows = files.map((f) => ({
        id: randomUUID(),
        submissionId: id,
        role: f.role,
        filename: f.filename,
        storageKey: f.storageKey,
        contentType: f.contentType,
        size: f.bytes.length,
        sha256: f.sha256,
    }));
    let oldKeys: string[] = [];
    await db.transaction(async (tx) => {
        if (existing) {
            oldKeys = (await tx.select({ key: submissionFile.storageKey }).from(submissionFile).where(eq(submissionFile.submissionId, id))).map((r) => r.key);
            await tx.delete(submissionFile).where(eq(submissionFile.submissionId, id));
            // Approved stays approved (the update is live on Explore); rejected goes back to review with the new chart.
            const back =
                existing.status === "rejected"
                    ? {
                          status: "pending" as const,
                          rejectReason: null,
                          reviewedBy: null,
                          reviewedAt: null,
                          submittedAt: now,
                      }
                    : {};
            await tx
                .update(submission)
                .set({ ...fields, ...back })
                .where(eq(submission.id, id));
        } else {
            await tx.insert(submission).values({
                id,
                userId: caller.userId,
                status: "pending",
                licenseId: "chart-only",
                sourceUrl: null,
                rightsConfirmed: true,
                audioRightsConfirmed: false,
                licenseConfirmed: true,
                infringementAcknowledged: true,
                chartOrigin: "authored",
                trackKey: input.trackKey,
                submittedAt: now,
                ...fields,
            });
        }
        await tx.insert(submissionFile).values(fileRows);
    });
    const current = new Set(files.map((f) => f.storageKey));
    await Promise.all(oldKeys.filter((k) => !current.has(k)).map((k) => storage.delete(k).catch(() => undefined)));

    const [row] = await db.select().from(submission).where(eq(submission.id, id)).limit(1);
    return {
        ok: true,
        created: !existing,
        changed: true,
        previousVersion: existing?.chartVersion ?? null,
        chart: view(row),
    };
}

/** Everything the player published from the game, newest change first. */
export async function listPublished(userId: string): Promise<PublishedChart[]> {
    const db = await getDb();
    const rows = await db
        .select()
        .from(submission)
        .where(and(eq(submission.userId, userId), isNotNull(submission.trackKey)))
        .orderBy(desc(submission.updatedAt));
    return rows.filter((r) => r.status !== "uploading").map(view);
}

/** Takes a published chart off Explore for good: the listing and its files. Only its publisher can. */
export async function unpublish(userId: string, id: string): Promise<boolean> {
    const db = await getDb();
    const [row] = await db
        .select({ id: submission.id })
        .from(submission)
        .where(and(eq(submission.id, id), eq(submission.userId, userId), isNotNull(submission.trackKey)))
        .limit(1);
    if (!row) return false;
    const keys = (await db.select({ key: submissionFile.storageKey }).from(submissionFile).where(eq(submissionFile.submissionId, id))).map((r) => r.key);
    await db.delete(submission).where(eq(submission.id, id));
    await Promise.all(
        keys.map((k) =>
            getStorage()
                .delete(k)
                .catch(() => undefined),
        ),
    );
    return true;
}

/** A published chart as the API answers it (snake_case, the listing's page as an absolute URL). */
export const publishedJson = (c: PublishedChart, site: string) => ({
    id: c.id,
    track_key: c.trackKey,
    title: c.title,
    artist: c.artist,
    status: c.status,
    reject_reason: c.rejectReason,
    version: c.version,
    version_sha256: c.versionSha256,
    how: c.how,
    revision: c.revision,
    published_at: c.publishedAt ? c.publishedAt.toISOString() : null,
    updated_at: c.updatedAt.toISOString(),
    url: `${site}/explore/${c.id}`,
});
